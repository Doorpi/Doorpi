using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Doorpi.Social;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class CatalogReview(
        string owner,
        long generation,
        IEnumerable<GameModel> source,
        bool replacing,
        bool adoptTitle = false,
        string context = "")
    {
        internal string Owner { get; } = owner;
        internal long Generation { get; } = generation;
        internal string Id { get; } = Guid.NewGuid().ToString("N");
        internal GameModel[] Games { get; } = source.ToArray();
        internal bool AdoptTitle { get; } = adoptTitle;
        internal string Context { get; } = context;
        internal TaskCompletionSource<long?>? Replacement { get; } = replacing
            ? new(TaskCreationOptions.RunContinuationsAsynchronously) : null;
        internal Dictionary<int, Dictionary<long, IgdbGame>> Results { get; } = [];
        internal CancellationTokenSource? Search { get; set; }
        internal bool Saving { get; set; }
        internal bool Notice { get; init; }
    }

    private CatalogReview? _catalogReview;
    private readonly Queue<(string Owner, long Generation, GameModel[] Games, bool AdoptTitle, string Context)> _importReviews = new();
    private readonly HashSet<string> _queuedImportReviewIds = new(StringComparer.Ordinal);

    private void QueueImportReview(List<GameModel> unresolved, bool adoptTitle = false, string context = "")
    {
        var fresh = unresolved
            .Where(game => LegacyCatalog.NeedsImportCheck(game) && _queuedImportReviewIds.Add(game.Id))
            .ToArray();
        if (fresh.Length == 0) return;
        _importReviews.Enqueue((currentUserId, _themeProfileGeneration, fresh, adoptTitle, context));
        ShowNextImportReview();
    }

    private void ShowNextImportReview()
    {
        while (_catalogReview == null && _importReviews.TryDequeue(out var batch))
        {
            foreach (var game in batch.Games) _queuedImportReviewIds.Remove(game.Id);
            if (!IsCurrentSession(batch.Owner, batch.Generation)) continue;
            var saved = LoadGames().ToDictionary(g => g.Id);
            var eligible = batch.Games
                .Where(g => saved.TryGetValue(g.Id, out var latest) &&
                            latest.Name == g.Name &&
                            latest.EvidenceKey == g.EvidenceKey &&
                            LegacyCatalog.NeedsImportCheck(latest))
                .Select(g => saved[g.Id])
                .ToArray();
            if (eligible.Length == 0) continue;
            OpenIgdbReview(eligible, replacing: false, allowDeferred: false, adoptTitle: batch.AdoptTitle, context: batch.Context);
        }
    }

    private List<GameModel> PlayedCatalog(bool includeImports = false) =>
        SocialSnapshot.ProfileGames(LoadGames(), LoadGameHistoryForOwner(currentUserId))
            .Where(game => includeImports || game.TotalPlaytimeMinutes > 0)
            .OrderByDescending(game => game.LastPlayed).ToList();

    private bool IsCatalogCurrent(CatalogReview review) =>
        ReferenceEquals(_catalogReview, review) && IsCurrentSession(review.Owner, review.Generation);

    private void ResetCatalogReview()
    {
        var previous = _catalogReview;
        _catalogReview = null;
        previous?.Search?.Cancel();
        previous?.Replacement?.TrySetResult(null);
        if (previous != null)
        {
            PostSocialUi(new { type = "catalogClosed", review = previous.Id });
            if (!previous.Notice && previous.Replacement == null)
            {
                var pendingArtworkIds = previous.Games
                    .Where(g => g.HistoryEntryId.Length == 0 && g.Id.Length > 0)
                    .Select(g => g.Id)
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();
                if (pendingArtworkIds.Length > 0)
                    _ = Task.Run(() => ResumeFallbackPendingArtworkAsync(previous.Owner, previous.Generation, pendingArtworkIds));
            }
        }
        if (_importReviews.Count > 0) Dispatcher.InvokeAsync(ShowNextImportReview);
    }

    private async Task ResumeFallbackPendingArtworkAsync(string owner, long generation, string[] candidateIds)
    {
        if (!IsCurrentSession(owner, generation) || candidateIds.Length == 0) return;
        try
        {
            var idSet = candidateIds.ToHashSet(StringComparer.Ordinal);
            var stillPending = LoadGames()
                .Where(g => idSet.Contains(g.Id) && g.IsPendingArtwork && g.IgdbId <= 0)
                .ToList();
            if (stillPending.Count == 0) return;
            bool useSteamGrid = LoadUserProfile().PreferredArtworkProvider == "steamgrid";
            foreach (var game in stillPending)
            {
                if (!IsCurrentSession(owner, generation)) return;
                int app = SocialSnapshot.SteamId(game);
                string? steamAppId = app > 0 ? app.ToString(CultureInfo.InvariantCulture) : null;
                await CompleteImportArtworkAsync(owner, generation, game, null, useSteamGrid, steamAppId, notify: true)
                    .ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[IGDB] Falha ao concluir arte pendente após fechar revisão: " + ex.Message);
        }
    }

    private CatalogReview? OpenIgdbReview(
        IEnumerable<GameModel> source,
        bool replacing = false,
        bool allowDeferred = false,
        bool adoptTitle = false,
        string context = "")
    {
        if (!IsCurrentSession(currentUserId, _themeProfileGeneration)) return null;
        var games = source
            .Where(game => game.Id.Length > 0 &&
                           (replacing
                               ? game.IgdbId > 0
                               : (allowDeferred ? LegacyCatalog.Unidentified(game) : LegacyCatalog.NeedsImportCheck(game))))
            .ToArray();
        if (games.Length == 0) return null;
        ResetCatalogReview();
        var review = new CatalogReview(currentUserId, _themeProfileGeneration, games, replacing, adoptTitle, context);
        _catalogReview = review;
        var installedSnapshot = LoadGames();
        var emulatorConfigs = LoadEmulatorConfigs();
        PostSocialUi(new
        {
            type = "catalogOpen",
            review = review.Id,
            replacing,
            context,
            games = games.Select(game =>
            {
                var hintSource = FindUniqueSameNameInstalledGame(game, installedSnapshot);
                string catalogId = emulatorConfigs.Find(c => c.Id == (hintSource ?? game).EmulatorId)?.CatalogId ?? "";
                return new
                {
                    name = game.Name,
                    title = SuggestCleanIgdbQuery(game, hintSource, catalogId),
                    minutes = game.TotalPlaytimeMinutes,
                    isHistory = game.HistoryEntryId.Length > 0
                };
            })
        });
        return review;
    }

    private async Task<long?> ReviewReplacementAsync(GameModel game)
    {
        var review = OpenIgdbReview([game], replacing: true);
        return review?.Replacement is { } pending ? await pending.Task : null;
    }

    private async Task<bool> ShowCatalogNoticeAsync(string title, string detail, bool confirm = false)
    {
        ResetCatalogReview();
        var review = new CatalogReview(currentUserId, _themeProfileGeneration, [], replacing: true) { Notice = true };
        _catalogReview = review;
        PostSocialUi(new { type = "catalogNotice", review = review.Id, title, detail, confirm });
        return await review.Replacement!.Task == 1;
    }

    private async Task HandleCatalogUiAsync(string action, JsonElement message)
    {
        var review = _catalogReview;
        if (review == null || !IsCatalogCurrent(review) || GetStr(message, "review") != review.Id) return;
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
        if (review.Saving || !message.TryGetProperty("index", out var item) || !item.TryGetInt32(out int index) ||
            index < 0 || index >= review.Games.Length) return;
        var game = review.Games[index];
        string request = GetStr(message, "request");
        if (action is "catalogApply" or "catalogUnavailable")
        {
            bool unavailable = action == "catalogUnavailable";
            long id = 0;
            IgdbGame? choice = null;
            if (unavailable)
            {
                if (review.Replacement != null || !LegacyCatalog.Unidentified(game)) return;
            }
            else if (!message.TryGetProperty("id", out var value) || !value.TryGetInt64(out id) || id <= 0 ||
                !review.Results.TryGetValue(index, out var results) || !results.TryGetValue(id, out choice)) return;
            review.Search?.Cancel();
            review.Search = null;
            string error = "";
            int? alsoResolvedIndex = null;
            string confirmedLibraryGameId = game.HistoryEntryId.Length == 0 ? game.Id : "";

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
                    string directory = Path.Combine(dataFolder, "users", review.Owner);
                    string stamp = GameExecutable.Stamp(game);
                    var choices = new List<(GameModel Game, string Stamp, long Id)> { (game, stamp, id) };

                    if (!unavailable && IsCatalogCurrent(review))
                    {
                        var counterpart = TryFindUnambiguousUnlinkedCounterpart(review.Owner, game);
                        if (counterpart != null)
                        {
                            choices.Add((counterpart, GameExecutable.Stamp(counterpart), id));
                            if (counterpart.HistoryEntryId.Length == 0)
                                confirmedLibraryGameId = counterpart.Id;
                            for (int i = 0; i < review.Games.Length; i++)
                            {
                                if (i == index) continue;
                                if (LegacyCatalog.EntityId(review.Games[i]) == LegacyCatalog.EntityId(counterpart) &&
                                    LegacyCatalog.FileName(review.Games[i]) == LegacyCatalog.FileName(counterpart))
                                {
                                    alsoResolvedIndex = i;
                                    break;
                                }
                            }
                        }
                    }

                    await Task.Run(() => LegacyCatalog.Confirm(directory, choices.ToArray(), () => IsCatalogCurrent(review)));

                    if (IsCatalogCurrent(review))
                    {
                        string? adoptedName = !unavailable && choice != null && !string.IsNullOrWhiteSpace(choice.Name)
                            ? choice.Name.Trim()
                            : null;
                        ReconcileCatalogChangeForActiveUser(
                            review.Owner,
                            review.Generation,
                            confirmedLibraryGameId,
                            adoptedName,
                            adoptOfficialTitle: review.AdoptTitle);

                        if (!unavailable && confirmedLibraryGameId.Length > 0 && choice != null && IsCatalogCurrent(review))
                        {
                            string targetId = confirmedLibraryGameId;
                            _ = Task.Run(() => ProcessImportArtworkAsync(review.Owner, review.Generation, confirmedKey: targetId, selected: choice));
                        }
                        else if (unavailable && game.HistoryEntryId.Length == 0 && game.Id.Length > 0)
                        {
                            string fallbackId = game.Id;
                            _ = Task.Run(() => ResumeFallbackPendingArtworkAsync(review.Owner, review.Generation, [fallbackId]));
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or UnauthorizedAccessException or JsonException)
                {
                    error = "A biblioteca mudou. Reabra a revisão para carregar os dados atuais.";
                }
                finally { review.Saving = false; }
            }
            if (IsCatalogCurrent(review) && string.IsNullOrEmpty(error))
            {
                ScheduleProfileSync(review.Owner);
                ScheduleSocialSync(review.Owner);
            }
            if (IsCatalogCurrent(review))
            {
                PostSocialUi(new
                {
                    type = "catalogSaved",
                    review = review.Id,
                    index,
                    alsoResolved = alsoResolvedIndex,
                    error
                });
            }
            return;
        }

        if (action != "catalogSearch") return;
        review.Search?.Cancel();
        using var search = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        review.Search = search;
        review.Results.Remove(index);
        var installedGames = LoadGames();
        var hintGame = FindUniqueSameNameInstalledGame(game, installedGames);
        var effectiveGame = hintGame ?? game;
        var catalog = LoadEmulatorConfigs().Find(config => config.Id == effectiveGame.EmulatorId)?.CatalogId ?? "";
        string query = GetStr(message, "query").Trim();
        string status = "";
        List<IgdbGame> matches = [];
        HashSet<long> weakIds = [];
        try
        {
            var hints = await Task.Run(() => IgdbHints(game, catalog, review.Replacement != null, hintGame), search.Token);
            var titles = query.Length > 0 ? new[] { query } : hints.Titles.Take(review.Replacement != null ? 2 : 2).ToArray();
            foreach (string title in titles.Distinct(StringComparer.OrdinalIgnoreCase))
                matches.AddRange(await IgdbGamesAsync(title, search.Token, review: true));
            matches = matches.GroupBy(m => m.Id).Select(g => g.First()).ToList();
            List<IgdbGame> Filter(List<IgdbGame> rows) => IgdbRanking.Review(rows, titles, hints.Titles,
                game.CatalogTitle, hints.Platform, hints.Year, game.TotalPlaytimeMinutes > 0 && review.Replacement == null, effectiveGame.IsEmulated);
            bool found = matches.Count > 0;
            var candidates = matches.ToList();
            matches = Filter(candidates);
            if (matches.Count == 0 && titles.Length >= 1 && IgdbRanking.AlternateNumber(titles[0]) is { } alternate)
            {
                var more = await IgdbGamesAsync(alternate, search.Token, review: true);
                found |= more.Count > 0;
                candidates.AddRange(more);
                matches = Filter(more);
            }
            if (candidates.Count > 0 && (query.Length > 0 || matches.Count == 0))
            {
                // O que o usuário digitou manda, e a revisão nunca termina em
                // lista vazia quando o IGDB respondeu: o nome registrado do
                // jogo (ex.: "YARC Launcher" para o YARG) não pode esconder
                // resultados. A plataforma apenas ordena, pois os metadados do
                // catálogo não são confiáveis o bastante para excluir.
                var strictIds = matches.Select(item => item.Id).ToHashSet();
                matches = IgdbRanking.ReviewFallback(candidates, titles, hints.Platform, hints.Year);
                weakIds = matches.Where(item => !strictIds.Contains(item.Id))
                    .Select(item => item.Id).ToHashSet();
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
        if (!ReferenceEquals(review.Search, search)) return;
        review.Search = null;
        if (!IsCatalogCurrent(review)) return;
        review.Results[index] = matches.ToDictionary(candidate => candidate.Id);
        PostSocialUi(new
        {
            type = "catalogMatches",
            review = review.Id,
            request,
            index,
            status,
            matches = matches.Select(candidate => new
            {
                id = candidate.Id,
                name = candidate.Name,
                year = candidate.Year,
                platforms = candidate.Platforms,
                cover = IgdbImage(candidate.Cover, "cover_big"),
                weak = weakIds.Contains(candidate.Id)
            })
        });
    }

    private GameModel? TryFindUnambiguousUnlinkedCounterpart(string owner, GameModel confirmedItem)
    {
        if (!string.Equals(owner, currentUserId, StringComparison.OrdinalIgnoreCase)) return null;
        string targetNorm = NormalizeGameName(confirmedItem.Name);
        if (string.IsNullOrWhiteSpace(targetNorm)) return null;

        var games = LoadGames();
        var history = LoadGameHistoryForOwner(owner);
        var sameNameGames = games.Where(g => NormalizeGameName(g.Name) == targetNorm).ToList();
        var sameNameHistory = history.Where(h => NormalizeGameName(h.Name) == targetNorm).ToList();
        if (sameNameGames.Count != 1 || sameNameHistory.Count != 1) return null;

        var lib = sameNameGames[0];
        var hist = sameNameHistory[0];
        if (!string.IsNullOrEmpty(hist.LibraryGameKey) || !string.IsNullOrEmpty(hist.StatisticsKey)) return null;
        if (history.Any(h => h.LibraryGameKey == lib.Id)) return null;
        if (lib.TotalPlaytimeMinutes > 0) return null;
        if (!LegacyCatalog.Unidentified(lib) || lib.CatalogReviewDeferred || !lib.TargetIsCurrent) return null;
        if (hist.IgdbId > 0 || hist.SteamAppId > 0 || hist.CatalogReviewDeferred) return null;

        if (confirmedItem.HistoryEntryId.Length > 0 && confirmedItem.HistoryEntryId == hist.Id)
            return lib;

        if (confirmedItem.HistoryEntryId.Length == 0 && confirmedItem.Id == lib.Id)
        {
            return new GameModel
            {
                Id = hist.Id,
                HistoryEntryId = hist.Id,
                Name = hist.Name,
                Source = hist.Source,
                StatisticsKey = hist.StatisticsKey,
                OriginalCatalogTitle = hist.OriginalCatalogTitle,
                IgdbId = hist.IgdbId,
                LocalSteamAppId = hist.SteamAppId,
                CatalogLookupHandled = hist.CatalogLookupHandled,
                CatalogReviewDeferred = hist.CatalogReviewDeferred
            };
        }

        return null;
    }

    private GameModel? FindUniqueSameNameInstalledGame(GameModel item, List<GameModel> installedGames)
    {
        if (item.HistoryEntryId.Length == 0) return null;
        if (!string.IsNullOrEmpty(item.Id))
        {
            var direct = installedGames.FirstOrDefault(g => g.Id == item.Id);
            if (direct != null) return direct;
        }
        string norm = NormalizeGameName(item.Name);
        if (string.IsNullOrWhiteSpace(norm)) return null;
        var matches = installedGames.Where(g => NormalizeGameName(g.Name) == norm).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private void ReconcileCatalogChangeForActiveUser(
        string owner,
        long generation,
        string confirmedLibraryGameId,
        string? officialIgdbName,
        bool adoptOfficialTitle)
    {
        if (!IsCurrentSession(owner, generation)) return;
        try
        {
            var games = LoadGames();
            if (!string.IsNullOrWhiteSpace(confirmedLibraryGameId) && !string.IsNullOrWhiteSpace(officialIgdbName))
            {
                var libGame = games.FirstOrDefault(g => g.Id == confirmedLibraryGameId);
                if (libGame != null && (adoptOfficialTitle || libGame.IsPendingArtwork))
                {
                    bool titleChanged = !string.Equals(libGame.Name, officialIgdbName, StringComparison.OrdinalIgnoreCase);
                    if (string.IsNullOrWhiteSpace(libGame.OriginalCatalogTitle))
                        libGame.OriginalCatalogTitle = libGame.Name;
                    libGame.Name = officialIgdbName;

                    // Se uma prévia provisória havia preenchido URLs remotas com o nome antigo
                    // antes da confirmação no IGDB, limpe-as para que o provedor principal da
                    // conta (ex.: SteamGridDB) busque a arte correta com o título normalizado.
                    if (libGame.IsPendingArtwork && titleChanged)
                    {
                        if (RemoteArtworkSource(libGame.GridSourceUrl, libGame.GridImage).Length > 0 &&
                            !libGame.GridImage.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase))
                        {
                            libGame.GridImage = "";
                            libGame.GridSourceUrl = "";
                        }
                        if (RemoteArtworkSource(libGame.GridHorizontalSourceUrl, libGame.GridHorizontalImage).Length > 0 &&
                            !libGame.GridHorizontalImage.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase))
                        {
                            libGame.GridHorizontalImage = "";
                            libGame.GridHorizontalSourceUrl = "";
                        }
                        if (RemoteArtworkSource(libGame.HeroSourceUrl, libGame.HeroImage).Length > 0 &&
                            !libGame.HeroImage.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase))
                        {
                            libGame.HeroImage = "";
                            libGame.HeroSourceUrl = "";
                        }
                    }
                }
            }

            SaveGames(games, recordHistoryCheckpoint: true);
            Dispatcher.Invoke(() =>
            {
                if (!IsCurrentSession(owner, generation)) return;
                LoadGamesIntoUI();
                PostProfileSyncMessage(new { type = "profileSyncDataApplied", profileId = owner });
                PostCatalogPendingSnapshot(owner);
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[IGDB] Falha ao reconciliar biblioteca e histórico: " + ex.Message);
        }
    }

    private async Task HandleCatalogManagementMessageAsync(string action, JsonElement message)
    {
        string owner = currentUserId;
        long generation = Interlocked.Read(ref _themeProfileGeneration);
        string requestedProfile = GetStr(message, "profileId");
        if (!string.IsNullOrWhiteSpace(requestedProfile) &&
            !string.Equals(requestedProfile, owner, StringComparison.OrdinalIgnoreCase))
            return;

        if (action == "catalogPendingList")
        {
            string requestId = GetStr(message, "request");
            PostCatalogPendingSnapshot(owner, requestId);
            return;
        }

        if (action == "catalogReviewOpen")
        {
            bool openAll = message.TryGetProperty("all", out var allEl) && allEl.ValueKind == JsonValueKind.True;
            string historyEntryId = GetStr(message, "historyEntryId");
            string gameId = GetStr(message, "gameId");

            if (openAll)
            {
                var pending = BuildCatalogManagementCandidates(owner)
                    .Where(item => !item.Model.CatalogReviewDeferred)
                    .Select(item => item.Model)
                    .ToList();
                OpenIgdbReview(pending, replacing: false, allowDeferred: false, adoptTitle: false, context: "profile");
                return;
            }

            var allCandidates = BuildCatalogManagementCandidates(owner);
            var match = allCandidates.FirstOrDefault(item =>
                (!string.IsNullOrWhiteSpace(historyEntryId) && item.HistoryEntryId == historyEntryId) ||
                (!string.IsNullOrWhiteSpace(gameId) && item.GameId == gameId));
            if (match.Model != null)
            {
                OpenIgdbReview([match.Model], replacing: false, allowDeferred: true, adoptTitle: false, context: "profile");
            }
            return;
        }

        if (action == "catalogReducePlaytime")
        {
            string requestId = GetStr(message, "request");
            string targetId = GetStr(message, "targetId");
            bool isHistory = message.TryGetProperty("isHistory", out var histEl) && histEl.ValueKind == JsonValueKind.True;
            if (!message.TryGetProperty("newMinutes", out var minEl) || !minEl.TryGetInt64(out long newMinutes))
            {
                PostSocialUi(new { type = "catalogPlaytimeReduced", request = requestId, ok = false, error = "Informe um tempo válido." });
                return;
            }

            try
            {
                var repaired = await Task.Run(() => PlaytimeCorruptionRepair.ReducePlaytimeManual(
                    dataFolder,
                    owner,
                    targetId,
                    isHistory,
                    newMinutes,
                    () => IsCurrentSession(owner, generation)));

                if (!IsCurrentSession(owner, generation)) return;
                SaveGames(LoadGames(), recordHistoryCheckpoint: true);
                LoadGamesIntoUI();
                PostProfileSyncMessage(new { type = "profileSyncDataApplied", profileId = owner });
                PostCatalogPendingSnapshot(owner);
                ScheduleProfileSync(owner);
                ScheduleSocialSync(owner);

                PostSocialUi(new
                {
                    type = "catalogPlaytimeReduced",
                    request = requestId,
                    ok = true,
                    name = repaired.Name,
                    beforeMinutes = repaired.BeforeMinutes,
                    afterMinutes = repaired.AfterMinutes
                });
            }
            catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException or IOException or InvalidDataException or OperationCanceledException)
            {
                if (IsCurrentSession(owner, generation))
                {
                    PostSocialUi(new
                    {
                        type = "catalogPlaytimeReduced",
                        request = requestId,
                        ok = false,
                        error = ex is OperationCanceledException
                            ? "A sessão mudou antes de concluir o ajuste."
                            : ex.Message
                    });
                }
            }
        }
    }

    private List<(GameModel Model, string GameId, string HistoryEntryId, string Origin, long MatchedLibraryIgdbId, string MatchedLibraryName, string Art)>
        BuildCatalogManagementCandidates(string owner)
    {
        var result = new List<(GameModel Model, string GameId, string HistoryEntryId, string Origin, long MatchedLibraryIgdbId, string MatchedLibraryName, string Art)>();
        if (!string.Equals(owner, currentUserId, StringComparison.OrdinalIgnoreCase)) return result;

        var games = LoadGames();
        var history = LoadGameHistoryForOwner(owner);
        var coveredLibraryIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var h in history.Where(entry => entry.TotalPlaytimeMinutes >= 1 && entry.IgdbId <= 0 && entry.SteamAppId <= 0)
                     .OrderBy(entry => entry.CatalogReviewDeferred)
                     .ThenByDescending(entry => entry.TotalPlaytimeMinutes)
                     .ThenByDescending(entry => entry.LastPlayed))
        {
            GameModel? linkedLib = !string.IsNullOrWhiteSpace(h.LibraryGameKey)
                ? games.FirstOrDefault(g => g.Id == h.LibraryGameKey)
                : null;
            string norm = NormalizeGameName(h.Name);
            var sameNameLibs = linkedLib == null && norm.Length > 0
                ? games.Where(g => NormalizeGameName(g.Name) == norm).ToList()
                : [];
            GameModel? uniqueSameNameLib = sameNameLibs.Count == 1 ? sameNameLibs[0] : null;

            string origin = "history";
            long matchedIgdbId = 0;
            string matchedLibName = "";
            string gameId = "";

            if (linkedLib != null)
            {
                coveredLibraryIds.Add(linkedLib.Id);
                gameId = linkedLib.Id;
                origin = "both";
            }
            else if (uniqueSameNameLib != null)
            {
                if (uniqueSameNameLib.IgdbId > 0)
                {
                    origin = "history-unlinked-confirmed";
                    matchedIgdbId = uniqueSameNameLib.IgdbId;
                    matchedLibName = uniqueSameNameLib.Name;
                }
                else if (LegacyCatalog.Unidentified(uniqueSameNameLib) &&
                         uniqueSameNameLib.TotalPlaytimeMinutes == 0 &&
                         !history.Any(other => other.LibraryGameKey == uniqueSameNameLib.Id))
                {
                    coveredLibraryIds.Add(uniqueSameNameLib.Id);
                    gameId = uniqueSameNameLib.Id;
                    origin = "split-pair";
                }
            }

            var model = linkedLib != null && LegacyCatalog.Unidentified(linkedLib)
                ? linkedLib
                : new GameModel
                {
                    Id = h.LibraryGameKey.Length > 0 ? h.LibraryGameKey : h.Id,
                    HistoryEntryId = h.Id,
                    Name = h.Name,
                    Source = h.Source,
                    StatisticsKey = h.StatisticsKey,
                    OriginalCatalogTitle = h.OriginalCatalogTitle,
                    LocalSteamAppId = h.SteamAppId,
                    IgdbId = h.IgdbId,
                    TotalPlaytimeMinutes = h.TotalPlaytimeMinutes,
                    LastPlayed = h.LastPlayed,
                    CatalogLookupHandled = h.CatalogLookupHandled,
                    CatalogReviewDeferred = h.CatalogReviewDeferred
                };

            string art = FirstNotBlank(new[]
            {
                h.HistoryHorizontalLocalImage,
                h.HistoryHorizontalImageUrl,
                h.ProfileBannerLocalImage,
                h.ProfileBannerImageUrl,
                h.ShowcaseVerticalLocalImage,
                h.ShowcaseVerticalImageUrl,
                linkedLib?.GridHorizontalStaticImage ?? "",
                linkedLib?.GridHorizontalImage ?? "",
                linkedLib?.GridStaticImage ?? "",
                linkedLib?.GridImage ?? "",
                uniqueSameNameLib?.GridHorizontalStaticImage ?? "",
                uniqueSameNameLib?.GridHorizontalImage ?? "",
                uniqueSameNameLib?.GridStaticImage ?? "",
                uniqueSameNameLib?.GridImage ?? ""
            });

            result.Add((model, gameId, h.Id, origin, matchedIgdbId, matchedLibName, art));
        }

        foreach (var g in games.Where(game => game.Id.Length > 0 &&
                                              !coveredLibraryIds.Contains(game.Id) &&
                                              game.TargetIsCurrent &&
                                              LegacyCatalog.Unidentified(game))
                     .OrderBy(game => game.CatalogReviewDeferred)
                     .ThenByDescending(game => game.TotalPlaytimeMinutes)
                     .ThenByDescending(game => game.DateAdded))
        {
            string art = FirstNotBlank(new[]
            {
                g.GridHorizontalStaticImage,
                g.GridHorizontalImage,
                g.HeroStaticImage,
                g.HeroImage,
                g.GridStaticImage,
                g.GridImage
            });
            result.Add((g, g.Id, "", "library", 0, "", art));
        }

        return result;
    }

    private void PostCatalogPendingSnapshot(string profileId, string? requestId = null)
    {
        if (!string.Equals(profileId, currentUserId, StringComparison.OrdinalIgnoreCase) ||
            webView?.CoreWebView2 == null)
            return;

        try
        {
            var candidates = BuildCatalogManagementCandidates(profileId);
            var games = LoadGames();
            var history = LoadGameHistoryForOwner(profileId);

            var adjustable = new List<object>();
            var seenHistoryIds = new HashSet<string>(StringComparer.Ordinal);
            var coveredAdjustableGameIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var h in history.Where(entry => entry.TotalPlaytimeMinutes >= 1 && !string.IsNullOrWhiteSpace(entry.Id))
                         .OrderByDescending(entry => entry.TotalPlaytimeMinutes)
                         .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                seenHistoryIds.Add(h.Id);
                if (!string.IsNullOrWhiteSpace(h.LibraryGameKey))
                    coveredAdjustableGameIds.Add(h.LibraryGameKey);
                adjustable.Add(new
                {
                    targetId = h.Id,
                    isHistory = true,
                    name = h.Name,
                    minutes = h.TotalPlaytimeMinutes,
                    igdbId = h.IgdbId,
                    steamAppId = h.SteamAppId
                });
            }

            foreach (var g in games.Where(game => game.TotalPlaytimeMinutes >= 1 &&
                                                  !string.IsNullOrWhiteSpace(game.Id) &&
                                                  !coveredAdjustableGameIds.Contains(game.Id))
                         .OrderByDescending(game => game.TotalPlaytimeMinutes)
                         .ThenBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (g.IgdbId > 0 && history.Any(h => h.IgdbId == g.IgdbId && seenHistoryIds.Contains(h.Id)))
                    continue;
                int steamId = SocialSnapshot.SteamId(g);
                if (steamId > 0 && history.Any(h => h.SteamAppId == steamId && seenHistoryIds.Contains(h.Id)))
                    continue;
                adjustable.Add(new
                {
                    targetId = g.Id,
                    isHistory = false,
                    name = g.Name,
                    minutes = g.TotalPlaytimeMinutes,
                    igdbId = g.IgdbId,
                    steamAppId = steamId
                });
            }

            PostSocialUi(new
            {
                type = "catalogPendingSnapshot",
                profileId,
                request = requestId ?? "",
                items = candidates.Select(c => new
                {
                    key = c.HistoryEntryId.Length > 0 ? "history:" + c.HistoryEntryId : "game:" + c.GameId,
                    gameId = c.GameId,
                    historyEntryId = c.HistoryEntryId,
                    name = c.Model.Name,
                    minutes = c.Model.TotalPlaytimeMinutes,
                    deferred = c.Model.CatalogReviewDeferred,
                    origin = c.Origin,
                    matchedLibraryIgdbId = c.MatchedLibraryIgdbId,
                    matchedLibraryName = c.MatchedLibraryName,
                    art = c.Art
                }),
                adjustableGames = adjustable
            });
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[IGDB] Falha ao publicar pendências do catálogo: " + ex.Message);
        }
    }

    private async Task<IgdbGame?> MatchIgdbForAdditionAsync(GameModel candidate, string catalog)
    {
        var (titles, platform, _) = IgdbHints(candidate, catalog, executableFirst: false);
        foreach (string title in titles.Take(2))
        {
            var match = await MatchIgdbAsync(title, platform).ConfigureAwait(false);
            if (match != null) return match;
        }
        return null;
    }

    private static (string InitialName, string OriginalCatalogTitle) ResolveInitialAdditionNames(
        InstalledApp app,
        GameModel candidate,
        string catalog,
        IgdbGame? match)
    {
        string rawName = (app.Name ?? "").Trim();
        string src = (app.Source ?? "").Trim().ToLowerInvariant();
        bool isOfficialStore = src is "steam" or "epic" or "gog" or "xbox" or "ea" or "ubisoft" or "riot" or "battlenet";
        bool rawLooksExecutable = LooksLikeRawExecutableOrStem(rawName, app.Path, app.RomPath, app.Source);
        if (match != null && !string.IsNullOrWhiteSpace(match.Name) && !isOfficialStore)
        {
            string matchedTitle = match.Name.Trim();
            string original = string.Equals(matchedTitle, rawName, StringComparison.Ordinal) ? "" : rawName;
            return (matchedTitle, original);
        }
        if (match == null && rawLooksExecutable)
        {
            string cleaned = SuggestCleanIgdbQuery(candidate, null, catalog);
            if (!string.IsNullOrWhiteSpace(cleaned) &&
                !IsGenericExecutableStem(cleaned) &&
                !string.Equals(cleaned, rawName, StringComparison.Ordinal))
            {
                return (cleaned, rawName);
            }
        }
        return (rawName, "");
    }

    private static bool LooksLikeRawExecutableOrStem(string? name, string? exePath, string? romPath, string? source)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        string trimmed = name.Trim();
        string src = (source ?? "").Trim().ToLowerInvariant();
        if (src is "steam" or "epic" or "gog" or "xbox" or "ea" or "ubisoft" or "riot" or "battlenet")
            return false;

        string exeStem = !string.IsNullOrWhiteSpace(exePath) ? Path.GetFileNameWithoutExtension(exePath) : "";
        string romStem = !string.IsNullOrWhiteSpace(romPath) ? Path.GetFileNameWithoutExtension(romPath) : "";
        if (Regex.IsMatch(trimmed, @"([-_]|Win64|Win32|Shipping|\bx64\b|\bx86\b|\.(exe|iso|chd|nsp|xci|rvz)$)", RegexOptions.IgnoreCase))
            return true;
        if (!trimmed.Contains(' ') && (trimmed.Equals(exeStem, StringComparison.OrdinalIgnoreCase) ||
                                       trimmed.Equals(romStem, StringComparison.OrdinalIgnoreCase)))
            return true;
        return false;
    }

    internal static string SuggestCleanIgdbQuery(GameModel game, GameModel? installedHint = null, string catalog = "")
    {
        var source = installedHint ?? game;
        var (titles, _, _) = IgdbHints(game, catalog, executableFirst: false, installedHint: source);
        foreach (string candidate in titles)
        {
            string cleaned = CleanExecutableSearchStem(candidate);
            if (!IsGenericExecutableStem(cleaned))
                return cleaned;
        }
        string fallback = CleanExecutableSearchStem(game.CatalogTitle);
        return string.IsNullOrWhiteSpace(fallback) ? game.Name : fallback;
    }

    internal static string CleanExecutableSearchStem(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        string value = raw.Trim();
        value = Regex.Replace(value, @"\.(exe|lnk|url|bat|cmd|iso|bin|cue|chd|rvz|nsp|xci|wua|3ds|cia|nds|gba|sfc|smc|z64|n64|v64)$", "", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"[-_\s]*(Win64|Win32|WindowsNoEditor|Linux|Mac)[-_]*Shipping\b", "", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"[-_\s]+\b(x64|x86|amd64|win64|win32|dx11|dx12|d3d11|d3d12|vk|vulkan|shipping|retail|release|launcher|bootstrap|client)\b$", "", RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"\s*[\[\(](?:USA|EUR|JPN|BRA|En|Pt|Fr|De|Es|It|Rev\s*\w+|v?\d+(?:\.\d+)+|Disc\s*\d+)[^\]\)]*[\]\)]", "", RegexOptions.IgnoreCase);
        if (!value.Contains(' ') && (value.Contains('_') || value.Contains('.')))
            value = value.Replace('_', ' ').Replace('.', ' ');
        if (!value.Contains(' '))
        {
            value = Regex.Replace(value, @"([a-z])([A-Z])", "$1 $2");
            value = Regex.Replace(value, @"([A-Z])([A-Z][a-z])", "$1 $2");
            value = Regex.Replace(value, @"([a-zA-Z])(\d+)$", "$1 $2");
        }
        value = Regex.Replace(value, @"\s{2,}", " ").Trim(' ', '-', '_', '.');
        return value;
    }

    internal static bool IsGenericExecutableStem(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length < 2) return true;
        string lower = value.Trim().ToLowerInvariant();
        if (lower.EndsWith(" application", StringComparison.Ordinal) && lower.Length <= 24) return true;
        return lower is
            "game" or "play" or "start" or "launch" or "launcher" or "client" or "shipping" or
            "unrealgame" or "ue4game" or "ue5game" or "bootstrappackagedgame" or "bootstrap packaged game" or
            "unity" or "unityplayer" or "windows application" or
            "application" or "app" or "main" or "bin" or "win64" or "win32" or "x64" or "x86" or "binaries";
    }

    private static (string[] Titles, string Platform, int Year) IgdbHints(
        GameModel game,
        string catalog,
        bool executableFirst,
        GameModel? installedHint = null)
    {
        var titles = new List<string>();
        void Add(string? title)
        {
            if (string.IsNullOrWhiteSpace(title) || title.Length > 160 || title.IndexOfAny(['/', '\\']) >= 0)
                return;
            string trimmed = title.Trim();
            if (!IsGenericExecutableStem(trimmed))
                titles.Add(trimmed);
            string cleaned = CleanExecutableSearchStem(trimmed);
            if (!string.IsNullOrWhiteSpace(cleaned) &&
                !string.Equals(cleaned, trimmed, StringComparison.OrdinalIgnoreCase) &&
                !IsGenericExecutableStem(cleaned))
            {
                titles.Add(cleaned);
            }
        }

        var metadataSource = installedHint ?? game;
        if (!executableFirst) Add(metadataSource.EmulatorDetectedName);
        if (!executableFirst) Add(game.CatalogTitle);
        if (!executableFirst && installedHint != null) Add(installedHint.CatalogTitle);

        string executable = GameExecutable.FileForMetadata(metadataSource);
        bool rom = !string.IsNullOrWhiteSpace(metadataSource.RomPath);
        if (rom)
        {
            var metadata = ReadEmulatorMetadata(metadataSource.RomPath, executable, catalog, catalog);
            if (metadata.HasResolvedName) Add(metadata.Name);
            Add(metadata.TitleId);
            string serial = catalog is "duckstation" or "pcsx2" ? TryReadPlayStationSerial(metadataSource.RomPath) : "";
            if (catalog == "pcsx2") Add(TryReadPcsx2DatabaseTitle(executable, serial));
            Add(metadataSource.EmulatorDetectedName);
            Add(Path.GetFileNameWithoutExtension(metadataSource.RomPath));
            Add(serial);
        }
        else if (!string.IsNullOrWhiteSpace(executable) && !executable.Contains("://"))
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
                string? dir = Path.GetDirectoryName(executable);
                while (!string.IsNullOrWhiteSpace(dir))
                {
                    string folderName = Path.GetFileName(dir);
                    if (!IsGenericExecutableStem(folderName) &&
                        !folderName.Equals("Games", StringComparison.OrdinalIgnoreCase) &&
                        !folderName.Equals("Program Files", StringComparison.OrdinalIgnoreCase) &&
                        !folderName.Equals("Program Files (x86)", StringComparison.OrdinalIgnoreCase))
                    {
                        Add(folderName);
                        break;
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.ComponentModel.Win32Exception) { }
        }
        Add(game.CatalogTitle);
        if (titles.Count == 0 && !string.IsNullOrWhiteSpace(game.Name))
            titles.Add(game.Name.Trim());
        int.TryParse(Regex.Match(string.Join(" ", titles), @"\b(?:19[7-9]\d|20[0-2]\d)\b").Value, out int year);
        return (titles.Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            game.HistoryEntryId.Length > 0 && installedHint == null ? "" : IgdbPlatform(catalog, rom), year);
    }

    private static string IgdbPlatform(string catalog, bool rom) => catalog switch
    {
        "pcsx2" => "PlayStation 2", "duckstation" => "PlayStation", "rpcs3" => "PlayStation 3",
        "shadps4" => "PlayStation 4", "vita3k" => "PlayStation Vita", "ppsspp" => "PlayStation Portable",
        "azahar" or "citra" => "Nintendo 3DS", "project64" => "Nintendo 64", "xenia" => "Xbox 360",
        "snes9x" => "Super Nintendo Entertainment System", "cemu" => "Wii U",
        "yuzu" or "eden" or "lichii" or "ryujinx" => "Nintendo Switch",
        _ => rom ? "" : "PC (Microsoft Windows)"
    };
}
