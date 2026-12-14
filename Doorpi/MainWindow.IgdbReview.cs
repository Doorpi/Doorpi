using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Text.Json;
using Doorpi.Social;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class CatalogReview(string owner, long generation, IEnumerable<GameModel> source, bool replacing)
    {
        internal string Owner { get; } = owner;
        internal long Generation { get; } = generation;
        internal string Id { get; } = Guid.NewGuid().ToString("N");
        internal GameModel[] Games { get; } = source.ToArray();
        internal TaskCompletionSource<long?>? Replacement { get; } = replacing
            ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        internal Dictionary<int,Dictionary<long,IgdbGame>> Results { get; } = [];
        internal CancellationTokenSource? Search { get; set; }
        internal bool Saving { get; set; }
        internal bool Notice { get; init; }
    }

    private CatalogReview? _catalogReview;
    private readonly Queue<(string Owner, long Generation, GameModel[] Games)> _importReviews = new();
    private readonly HashSet<string> _queuedImportReviewIds = new(StringComparer.Ordinal);

    private void QueueImportReview(List<GameModel> unresolved)
    {
        var fresh = unresolved
            .Where(game => LegacyCatalog.NeedsImportCheck(game) && _queuedImportReviewIds.Add(game.Id))
            .ToArray();
        if (fresh.Length == 0) return;
        _importReviews.Enqueue((currentUserId, _themeProfileGeneration, fresh));
        ShowNextImportReview();
    }

    private void ShowNextImportReview()
    {
        while (_catalogReview == null && _importReviews.TryDequeue(out var batch))
        {
            foreach (var game in batch.Games) _queuedImportReviewIds.Remove(game.Id);
            if (!IsCurrentSession(batch.Owner, batch.Generation)) continue;
            var saved = LoadGames().ToDictionary(g => g.Id);
            OpenIgdbReview(batch.Games.Where(g => saved.TryGetValue(g.Id, out var latest) &&
                latest.Name == g.Name && latest.EvidenceKey == g.EvidenceKey && LegacyCatalog.NeedsImportCheck(latest))
                .Select(g => saved[g.Id]));
        }
    }

    private List<GameModel> PlayedCatalog(bool includeImports = false) =>
        SocialSnapshot.ProfileGames(LoadGames(), LoadGameHistoryForOwner(currentUserId))
            .Where(game => includeImports || game.TotalPlaytimeMinutes > 0)
            .OrderByDescending(game => game.LastPlayed).ToList();

    private bool IsCatalogCurrent(CatalogReview review) =>
        ReferenceEquals(_catalogReview,review) && IsCurrentSession(review.Owner,review.Generation);

    private void ResetCatalogReview()
    {
        var previous = _catalogReview;
        _catalogReview = null;
        previous?.Search?.Cancel();
        previous?.Replacement?.TrySetResult(null);
        if (previous != null) PostSocialUi(new { type = "catalogClosed", review = previous.Id });
        if (_importReviews.Count > 0) Dispatcher.InvokeAsync(ShowNextImportReview);
    }

    private CatalogReview? OpenIgdbReview(IEnumerable<GameModel> source, bool replacing = false)
    {
        if (!IsCurrentSession(currentUserId,_themeProfileGeneration)) return null;
        var games = source.Where(game => game.Id.Length > 0 && (replacing ? game.IgdbId > 0 : LegacyCatalog.NeedsImportCheck(game))).ToArray();
        if (games.Length == 0) return null;
        ResetCatalogReview();
        var review = new CatalogReview(currentUserId,_themeProfileGeneration,games,replacing);
        _catalogReview = review;
        PostSocialUi(new { type = "catalogOpen", review = review.Id, replacing,
            games = games.Select(game => new { name = game.Name, title = game.CatalogTitle, minutes = game.TotalPlaytimeMinutes }) });
        return review;
    }

    private async Task<long?> ReviewReplacementAsync(GameModel game)
    {
        var review = OpenIgdbReview([game],replacing: true);
        return review?.Replacement is { } pending ? await pending.Task : null;
    }

    private async Task<bool> ShowCatalogNoticeAsync(string title, string detail, bool confirm = false)
    {
        ResetCatalogReview();
        var review = new CatalogReview(currentUserId,_themeProfileGeneration,[],replacing: true) { Notice = true };
        _catalogReview = review;
        PostSocialUi(new { type = "catalogNotice", review = review.Id, title, detail, confirm });
        return await review.Replacement!.Task == 1;
    }

    private async Task HandleCatalogUiAsync(string action, JsonElement message)
    {
        var review = _catalogReview;
        if (review == null || !IsCatalogCurrent(review) || GetStr(message,"review") != review.Id) return;
        if (action == "catalogClose")
        {
            if (!review.Saving) ResetCatalogReview();
            return;
        }
        if (review.Notice)
        {
            if (action == "catalogApply")
            {
                review.Replacement!.TrySetResult(1);
                ResetCatalogReview();
            }
            return;
        }
        if (review.Saving || !message.TryGetProperty("index",out var item) || !item.TryGetInt32(out int index) ||
            index < 0 || index >= review.Games.Length) return;
        var game = review.Games[index];
        string request = GetStr(message,"request");
        if (action is "catalogApply" or "catalogUnavailable")
        {
            bool unavailable = action == "catalogUnavailable";
            long id = 0;
            IgdbGame? choice = null;
            if (unavailable)
            {
                if (review.Replacement != null || !LegacyCatalog.NeedsImportCheck(game)) return;
            }
            else if (!message.TryGetProperty("id",out var value) || !value.TryGetInt64(out id) || id <= 0 ||
                !review.Results.TryGetValue(index,out var results) || !results.TryGetValue(id, out choice)) return;
            review.Search?.Cancel();
            review.Search = null;
            string error = "";
            if (review.Replacement != null)
            {
                if (game.IgdbId == id)
                {
                    review.Replacement.TrySetResult(id);
                    ResetCatalogReview();
                    return;
                }
                error = "Esse é outro jogo no IGDB. Para manter as horas separadas, adicione-o como um novo jogo.";
            }
            else
            {
                review.Saving = true;
                try
                {
                    string directory = Path.Combine(dataFolder,"users",review.Owner);
                    string stamp = GameExecutable.Stamp(game);
                    await Task.Run(() => LegacyCatalog.Confirm(directory,[(game,stamp,id)],() => IsCatalogCurrent(review)));
                    if (!unavailable && game.HistoryEntryId.Length == 0 && IsCatalogCurrent(review))
                        _ = Task.Run(() => ProcessImportArtworkAsync(review.Owner, review.Generation, confirmedKey: game.Id, selected: choice));
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or UnauthorizedAccessException or JsonException)
                {
                    error = "A biblioteca mudou. Reabra a revisão para carregar os dados atuais.";
                }
                finally { review.Saving = false; }
            }
            if (IsCatalogCurrent(review) && string.IsNullOrEmpty(error)) ScheduleSocialSync(review.Owner);
            if (IsCatalogCurrent(review)) PostSocialUi(new { type = "catalogSaved", review = review.Id, index, error });
            return;
        }

        if (action != "catalogSearch") return;
        review.Search?.Cancel();
        using var search = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        review.Search = search;
        review.Results.Remove(index);
        var catalog = LoadEmulatorConfigs().Find(config => config.Id == game.EmulatorId)?.CatalogId ?? "";
        string query = GetStr(message,"query").Trim();
        string status = "";
        List<IgdbGame> matches = [];
        try
        {
            var hints = await Task.Run(() => IgdbHints(game,catalog,review.Replacement != null),search.Token);
            var titles = query.Length > 0 ? new[] { query } : hints.Titles.Take(review.Replacement != null ? 2 : 1).ToArray();
            foreach (string title in titles)
                matches.AddRange(await IgdbGamesAsync(title,search.Token,review: true));
            List<IgdbGame> Filter(List<IgdbGame> rows) => IgdbRanking.Review(rows, titles, hints.Titles,
                game.CatalogTitle, hints.Platform, hints.Year, game.TotalPlaytimeMinutes > 0 && review.Replacement == null, game.IsEmulated);
            bool found = matches.Count > 0;
            matches = Filter(matches);
            if (matches.Count == 0 && titles.Length == 1 && IgdbRanking.AlternateNumber(titles[0]) is { } alternate)
            {
                var more = await IgdbGamesAsync(alternate, search.Token, review: true);
                found |= more.Count > 0;
                matches = Filter(more);
            }
            if (matches.Count == 0) status = found
                ? "Nenhum resultado compatível com o histórico deste jogo. Confira o título e a plataforma."
                : "Nenhum resultado. Tente outro nome.";
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[IGDB] Busca na revisão: " + ex.GetType().Name);
            status = "Não foi possível consultar o IGDB. Tente novamente.";
        }
        if (!ReferenceEquals(review.Search,search)) return;
        review.Search = null;
        if (!IsCatalogCurrent(review)) return;
        review.Results[index] = matches.ToDictionary(candidate => candidate.Id);
        PostSocialUi(new { type = "catalogMatches", review = review.Id, request, index, status,
            matches = matches.Select(candidate => new { id = candidate.Id, name = candidate.Name, year = candidate.Year,
                platforms = candidate.Platforms, cover = IgdbImage(candidate.Cover,"cover_big") }) });
    }

    private static (string[] Titles, string Platform, int Year) IgdbHints(GameModel game, string catalog, bool executableFirst)
    {
        var titles = new List<string>();
        void Add(string? title)
        {
            if (!string.IsNullOrWhiteSpace(title) && title.Length <= 160 && title.IndexOfAny(['/', '\\']) < 0)
                titles.Add(title.Trim());
        }
        if (!executableFirst) Add(game.EmulatorDetectedName);
        if (!executableFirst) Add(game.CatalogTitle);
        string executable = GameExecutable.FileForMetadata(game);
        bool rom = !string.IsNullOrWhiteSpace(game.RomPath);
        if (rom)
        {
            var metadata = ReadEmulatorMetadata(game.RomPath, executable, catalog, catalog);
            if (metadata.HasResolvedName) Add(metadata.Name);
            Add(metadata.TitleId);
            string serial = catalog is "duckstation" or "pcsx2" ? TryReadPlayStationSerial(game.RomPath) : "";
            if (catalog == "pcsx2") Add(TryReadPcsx2DatabaseTitle(executable, serial));
            Add(game.EmulatorDetectedName);
            Add(Path.GetFileNameWithoutExtension(game.RomPath));
            Add(serial);
        }
        else if (!executable.Contains("://"))
        {
            try
            {
                if (File.Exists(executable))
                {
                    var info = FileVersionInfo.GetVersionInfo(executable);
                    Add(info.ProductName);
                    Add(info.FileDescription);
                    Add(Path.GetFileNameWithoutExtension(info.OriginalFilename));
                }
                Add(Path.GetFileNameWithoutExtension(executable));
                Add(Path.GetFileName(Path.GetDirectoryName(executable)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception) { }
        }
        Add(game.CatalogTitle);
        int.TryParse(Regex.Match(string.Join(" ",titles), @"\b(?:19[7-9]\d|20[0-2]\d)\b").Value, out int year);
        return (titles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            game.HistoryEntryId.Length > 0 ? "" : IgdbPlatform(catalog, rom), year);
    }

    private static string IgdbPlatform(string catalog, bool rom) => catalog switch {
            "pcsx2" => "PlayStation 2", "duckstation" => "PlayStation", "rpcs3" => "PlayStation 3",
            "shadps4" => "PlayStation 4", "vita3k" => "PlayStation Vita", "ppsspp" => "PlayStation Portable",
            "azahar" or "citra" => "Nintendo 3DS", "project64" => "Nintendo 64", "xenia" => "Xbox 360",
            "snes9x" => "Super Nintendo Entertainment System", "cemu" => "Wii U",
            "yuzu" or "eden" or "lichii" or "ryujinx" => "Nintendo Switch",
            _ => rom ? "" : "PC (Microsoft Windows)"
        };

}
