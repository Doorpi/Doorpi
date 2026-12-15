using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Doorpi.Social;

namespace Doorpi;

public partial class MainWindow
{
    private readonly SemaphoreSlim _importArtworkGate = new(1, 1);

    // Coalesce requests for the same pending ROMs. A background check of the old library
    // must never hold up a new import or a manual confirmation.
    private async Task ProcessImportArtworkAsync(string owner, long generation, bool backfill = false,
        string? confirmedKey = null, IgdbGame? selected = null)
    {
        bool Current() => IsCurrentSession(owner, generation);
        bool pendingScan = !backfill && selected == null;
        if (pendingScan) await _importArtworkGate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!Current()) return;
            var games = LoadGames();
            bool NeedsWork(GameModel game)
            {
                if (selected != null) return game.Id == confirmedKey && game.IgdbId == selected.Id;
                if (pendingScan) return game.EmulatorId.Length > 0 && game.IsPendingArtwork;
                if (!game.IsPendingArtwork) return LegacyCatalog.NeedsImportCheck(game);
                // Interrupted manual additions resume here. Store and emulator scans resume their own jobs.
                return !game.AutoAddedByBootstrap && game.EmulatorId.Length == 0;
            }
            var pending = games.Where(NeedsWork).ToList();
            if (pending.Count == 0) return;
            var configs = pending.Any(g => g.EmulatorId.Length > 0) ? LoadEmulatorConfigs() : [];
            var unresolved = new List<GameModel>();
            bool useSteamGrid = LoadUserProfile().PreferredArtworkProvider == "steamgrid";
            int completed = 0;
            foreach (var game in pending)
            {
                if (backfill) await WaitForGameSessionIdleAsync().ConfigureAwait(false);
                if (!Current()) return;
                try
                {
                    var catalog = configs.Find(c => c.Id == game.EmulatorId)?.CatalogId ?? "";
                    var match = selected ?? await IdentifyImportedGameAsync(game, catalog, owner, generation).ConfigureAwait(false);
                    if (!Current()) return;
                    if (pendingScan && selected == null && match != null && !string.IsNullOrWhiteSpace(match.Name) &&
                        !string.Equals(game.Name, match.Name.Trim(), StringComparison.Ordinal))
                    {
                        var latestSnapshot = LoadGames();
                        var target = latestSnapshot.Find(g => g.Id == game.Id && g.IgdbId == game.IgdbId);
                        if (target != null)
                        {
                            if (string.IsNullOrWhiteSpace(target.OriginalCatalogTitle))
                                target.OriginalCatalogTitle = target.Name;
                            target.Name = match.Name.Trim();
                            SaveGames(latestSnapshot);
                            game.OriginalCatalogTitle = target.OriginalCatalogTitle;
                            game.Name = target.Name;
                        }
                    }
                    // A revisão de identidade também vale para a biblioteca existente.
                    // Antes ela só era enfileirada ao adicionar um jogo; jogos antigos
                    // sem IGDB/Steam ficavam criando duplicatas de histórico no sync.
                    if (LegacyCatalog.NeedsImportCheck(game) &&
                        (pendingScan || game.TotalPlaytimeMinutes > 0 || game.LastPlayed > DateTime.MinValue))
                        unresolved.Add(game);
                    if (backfill && match == null && !game.IsPendingArtwork) continue;
                    if (pendingScan && match == null && LegacyCatalog.NeedsImportCheck(game)) continue;
                    int app = SocialSnapshot.SteamId(game);
                    await CompleteImportArtworkAsync(owner, generation, game, match, useSteamGrid && game.IsPendingArtwork,
                        app > 0 ? app.ToString(System.Globalization.CultureInfo.InvariantCulture) : null)
                        .ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    // A concurrent edit wins. Leave pending work for the next scan.
                    Debug.WriteLine("[Import] " + ex.GetType().Name + ": " + ex.Message);
                }
                if (pendingScan)
                {
                    int progress = ++completed;
                    await Dispatcher.InvokeAsync(() =>
                    {
                        if (Current()) webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "emulatorArtworkDownloadProgress", completed = progress, total = pending.Count
                        }));
                    });
                }
            }
            if (pendingScan) await Dispatcher.InvokeAsync(() =>
            {
                if (Current()) ClearPreparingGameSkeletons();
            });
            if (unresolved.Count > 0) await Dispatcher.InvokeAsync(() =>
            {
                if (Current()) QueueImportReview(unresolved, adoptTitle: pendingScan, context: pendingScan ? "addition" : "");
            });
        }
        catch (Exception ex) { Debug.WriteLine("[Import] " + ex.Message); }
        finally { if (pendingScan) _importArtworkGate.Release(); }
    }

    private async Task CompleteImportArtworkAsync(string owner, long generation, GameModel game, IgdbGame? match,
        bool useSteamGrid, string? steamAppId = null, bool notify = false)
    {
        bool Current() => IsCurrentSession(owner, generation);
        if (!Current()) return;
        var background = match?.Background?.ForImport(game) ?? default;
        string primaryQuery = !string.IsNullOrWhiteSpace(match?.Name) ? match.Name.Trim() : game.Name;
        string? fallbackQuery = !string.Equals(primaryQuery, game.Name, StringComparison.OrdinalIgnoreCase) ? game.Name : null;
        var assets = await FetchMatchedArtworkAsync(primaryQuery, steamAppId, match, useSteamGrid, background.Preferred, fallbackQuery).ConfigureAwait(false);
        if (!Current()) return;
        string Source(string image, string source, string? fallback)
        {
            if (image.Length > 0 && RemoteArtworkSource("", image).Length == 0 &&
                (!image.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase) || HasUsableProfileArtwork(image))) return "";
            return RemoteArtworkSource(source, image) is { Length: > 0 } remote ? remote : fallback ?? "";
        }
        string grid = Source(game.GridImage, game.GridSourceUrl, assets.Grid);
        if (match?.Cover != null && grid == IgdbImage(match.Cover, "cover_big"))
            grid = IgdbImage(match.Cover, "cover_big_2x")!;
        string horizontal = Source(game.GridHorizontalImage, game.GridHorizontalSourceUrl, assets.Horizontal);
        string hero = string.IsNullOrWhiteSpace(game.HeroImage) && !string.IsNullOrWhiteSpace(game.HeroStaticImage)
            ? "" : Source(game.HeroImage, game.HeroSourceUrl, assets.Hero);
        string logo = Source(game.LogoImage, "", assets.Logo);
        string name = "import_" + EmulatorStableId(owner + "|" + game.Id + "|" + game.IgdbId);
        var gridTask = DownloadImportArtworkAsync(grid, gridFolder, name + "_grid", "grid");
        var horizontalTask = DownloadImportArtworkAsync(horizontal, gridHorizontalFolder, name + "_h", "grid-horizontal");
        var heroTask = IgdbBackground.DownloadAsync(hero, hero == background.Preferred ? background.Fallback : null,
            ArtworkDownloadTimeoutMs, (url, timeout) => DownloadImportArtworkAsync(url, heroFolder, name + "_hero", "hero", timeout), Current);
        var logoTask = DownloadImportArtworkAsync(logo, logoFolder, name + "_logo", "logo");
        await Task.WhenAll(gridTask, horizontalTask, heroTask, logoTask).ConfigureAwait(false);
        if (!Current()) return;

        var snapshot = LoadGames();
        var saved = snapshot.Find(g => g.Id == game.Id);
        if (saved == null || saved.IgdbId != game.IgdbId || saved.Name != game.Name ||
            saved.GridSourceUrl != game.GridSourceUrl || saved.HeroSourceUrl != game.HeroSourceUrl ||
            saved.GridHorizontalSourceUrl != game.GridHorizontalSourceUrl ||
            saved.RomPath != game.RomPath || saved.EmulatorId != game.EmulatorId ||
            saved.GridImage != game.GridImage || saved.GridHorizontalImage != game.GridHorizontalImage ||
            saved.HeroImage != game.HeroImage || saved.HeroStaticImage != game.HeroStaticImage || saved.LogoImage != game.LogoImage) return;
        if (gridTask.Result.Length > 0)
        {
            saved.GridImage = gridTask.Result;
            saved.GridStaticImage = "";
            saved.GridSourceUrl = grid;
        }
        if (horizontalTask.Result.Length > 0)
        {
            saved.GridHorizontalImage = horizontalTask.Result;
            saved.GridHorizontalStaticImage = "";
            saved.GridHorizontalSourceUrl = horizontal;
        }
        if (heroTask.Result.Local.Length > 0)
        {
            saved.HeroImage = heroTask.Result.Local;
            saved.HeroStaticImage = "";
            saved.HeroSourceUrl = heroTask.Result.Source;
        }
        if (logoTask.Result.Length > 0)
        {
            saved.LogoImage = logoTask.Result;
            saved.LogoStaticImage = "";
        }
        saved.IsPendingArtwork = false;
        if (gridTask.Result.Length > 0 || saved.ArtworkSource is "pending" or "steamgriddb" || saved.GridImage.Length == 0)
            saved.ArtworkSource = ArtworkOrigin(saved.GridImage, saved.GridSourceUrl);
        if (!Current()) return;
        SaveGameArtwork(snapshot, saved);
        await Dispatcher.InvokeAsync(() =>
        {
            if (!Current()) return;
            SendGameUpdateToUI(saved);
            if (notify && useSteamGrid) NotifySteamGridArtworkFallback(saved.Name, grid.Length > 0, saved.GridImage.Length > 0);
        });
    }

    private static string RemoteArtworkSource(string preferred, string fallback)
    {
        foreach (string value in new[] { preferred, fallback })
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
                !uri.Host.Equals("data.local", StringComparison.OrdinalIgnoreCase)) return value;
        }
        return "";
    }

    private async Task<string> DownloadImportArtworkAsync(string url, string folder, string name, string urlFolder,
        int timeoutMs = ArtworkDownloadTimeoutMs)
    {
        if (string.IsNullOrWhiteSpace(url)) return "";
        string? local = await DownloadImageAsync(url, folder, name, timeoutMs).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(local) ? "" : $"https://data.local/images/{urlFolder}/{Path.GetFileName(local)}";
    }
}
