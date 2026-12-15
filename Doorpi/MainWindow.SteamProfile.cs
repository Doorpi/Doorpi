using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Doorpi.Steam;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class SteamImportProgress(Action<SteamImportProgressUpdate> report) : IProgress<SteamImportProgressUpdate> { public void Report(SteamImportProgressUpdate value) => report(value); }
    private (string Directory, long Generation, (long, long, long) Revisions, SteamProfileData? Data)? _steamPresentationCache;
    private SteamProfileData? ReadSteamPresentation(string directory, long generation)
    {
        var revisions = (StateStorage.GetRevision(Path.Combine(directory, "steam-account.json")),
            StateStorage.GetRevision(Path.Combine(directory, "steam-games.json")),
            StateStorage.GetRevision(Path.Combine(directory, "steam-achievements.json")));
        if (_steamPresentationCache is { } cached && cached.Directory == directory &&
            cached.Generation == generation && cached.Revisions == revisions) return cached.Data;
        var data = SteamProfileStore.Read(directory);
        _steamPresentationCache = (directory, generation, revisions, data);
        return data;
    }
    private readonly SemaphoreSlim _steamImportGate = new(1, 1);
    private static readonly HttpClient SteamHttpClient = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { Timeout = TimeSpan.FromSeconds(30) };

    // Display only the selected base set. Retro IDs never participate in Steam or library lookups.
    private void PostRetroTrophyItems(JsonElement message)
    {
        string owner = currentUserId;
        if (string.IsNullOrWhiteSpace(owner) || GetStr(message, "profileId") != owner ||
            !message.TryGetProperty("gameId", out var value) || value.ValueKind != JsonValueKind.Number ||
            !value.TryGetInt32(out int id) || id <= 0) return;
        var game = RetroGames().FirstOrDefault(row => row.Id == id);
        var items = game?.Achievements.OrderByDescending(item => item.Unlocked)
            .ThenBy(item => item.GlobalUnlockPercent ?? double.MaxValue)
            .ThenBy(item => item.Title).ThenBy(item => item.Id)
            .Select(item => new {
                ApiName = item.Id, Name = item.Title, item.Description, item.Unlocked,
                UnlockTimeUnix = item.UnlockedAt, item.Hardcore, item.GlobalUnlockPercent,
                item.Points, item.RetroPoints, item.NumAwarded, item.NumDistinctPlayers
            }).ToArray();
        PostProfileSyncMessage(new { type = "retroTrophyItems", profileId = owner, gameId = id,
            requestId = GetStr(message, "requestId"), items });
    }

    private async Task<bool> TryHandleSteamProfileMessageAsync(string action, JsonElement root, Action<bool>? automaticCompletion = null, bool recentOnly = false)
    {
        if (action == "retroTrophyItems") { PostRetroTrophyItems(root); return true; }
        if (action == "steamGameHeader")
        {
            if (root.TryGetProperty("appId", out var id) && id.TryGetInt32(out int appId) && appId > 0)
                await SendSteamGameHeaderAsync(appId);
            return true;
        }
        if (action is not ("steamConnect" or "steamConnectPc" or "saveTrophyGameOrder" or "steamProfileStatus" or "steamProfileAchievements" or "homeTrophyProgress" or "steamCancelConnect" or "steamPrivacy" or "steamDisconnect" or "steamImport" or "steamModeStandard" or "steamUseSaved" or "steamUseClipboard" or "steamKeyPage")) return false;
        string owner = currentUserId;
        if (string.IsNullOrWhiteSpace(owner)) return true;
        string directory = Path.Combine(dataFolder, "users", ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
        string orderPath = Path.Combine(directory,"trophy-game-order.json");
        if (action == "saveTrophyGameOrder")
        {
            if (root.TryGetProperty("profileId",out var profile) && profile.GetString()==owner &&
                root.TryGetProperty("order",out var value) && value.GetString() is string order && order is "earned" or "hours" or "recent")
                StateStorage.WriteAllText(orderPath,JsonSerializer.Serialize(order));
            return true;
        }
        long generation = _themeProfileGeneration;
        if (action is "steamConnect" or "steamConnectPc" or "steamCancelConnect" or "steamPrivacy" or "steamDisconnect" or "steamImport" or "steamModeStandard" or "steamUseSaved" or "steamUseClipboard" or "steamKeyPage")
        {
            if (!IsCurrentSession(owner, generation) ||
                automaticCompletion == null && GetStr(root, "profileId") != owner) return true;
        }
        string sessionPath = SteamProfileStore.SessionPath(directory);
        long sessionRevision = StateStorage.GetRevision(sessionPath);
        string operationPath = Path.Combine(directory, "steam-sync-operation.json");
        bool Current() => IsCurrentSession(owner, generation) && StateStorage.GetRevision(sessionPath) == sessionRevision;
        string operationAccount = "";
        bool operationStarted = false;
        bool personalMode = false;
        bool firstSync = false;
        SteamSyncOperation? currentOperation = null;
        SteamProfileData? statusData = null;
        bool statusLoaded = false;
        bool silent = root.ValueKind==JsonValueKind.Object && root.TryGetProperty("silent",out var mode) && mode.ValueKind==JsonValueKind.True;
        int openApp = silent && root.TryGetProperty("openApp",out var opened) && opened.TryGetInt32(out int app) ? app : 0;
        void Status(string message, bool busy = false, string error = "")
        {
            if (currentUserId != owner || generation != _themeProfileGeneration) return;
            var activeSession = TryReadSteamSession(directory);
            if (!statusLoaded) { statusData = ReadSteamPresentation(directory, generation); statusLoaded = true; }
            var data = statusData;
            var trophyGames = ProfileTrophyGames(directory,data);
            var retroGames = RetroGames();
            var medals = SteamMedals.Count(trophyGames.SelectMany(game => game.Achievements));
            var retroArt = RetroArtwork(owner, generation, retroGames);
            var retroIndex = retroGames.Select(game =>
            {
                var tiers = SteamMedals.CountUnlocked(game.Achievements.Where(a => a.Unlocked).Select(a => a.GlobalUnlockPercent));
                foreach (var (tier, count) in tiers) medals[tier] += count;
                var match = retroArt.GetValueOrDefault(game.Id);
                return new {
                    id = game.Id, name = game.Title, system = game.Console, consoleId = game.ConsoleId,
                    art = match?.Image ?? "", igdbId = match?.IgdbId ?? 0,
                    unlocked = game.Unlocked, total = game.Total, hardcore = game.Hardcore, updated = game.UpdatedAt,
                    medals = tiers
                };
            }).ToArray();
            var summaries = busy ? null : trophyGames.OrderByDescending(game => game.PlaytimeMinutes).Take(20).Select(game => new { game.Name, game.PlaytimeMinutes, unlocked = game.Achievements.Count(item => item.Unlocked), total = game.Achievements.Count, achievements = game.Achievements.Where(item => item.Unlocked).OrderByDescending(item => item.UnlockTimeUnix).Take(5).Select(item => item.Name).ToArray() }).ToArray();
            PostProfileSyncMessage(new { type = "steamProfileStatus", gameOrder = StateStorage.Exists(orderPath) ? JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(orderPath)) : "earned", silent, openApp, detailItems = openApp>0 ? SteamMedals.InDisplayOrder(trophyGames.Find(g=>g.AppId==openApp)?.Achievements ?? []).Select(item=>new { item.ApiName,item.Name,item.Description,item.Unlocked,item.UnlockTimeUnix,item.IconFile,item.IconUrl,item.GlobalUnlockPercent }).ToArray() : null, profileId = owner, linked = activeSession != null, error, steamId = activeSession?.SteamId ?? data?.SteamId ?? "", displayName = data?.DisplayName ?? "", gameCount = data?.Games.Count ?? trophyGames.Count, achievementCount = trophyGames.Sum(game => game.Achievements.Count(item => item.Unlocked)),
                completedGames = trophyGames.Count(game => game.Achievements.Count > 0 && game.Achievements.All(item => item.Unlocked)),
                medals,
                achievementGames = trophyGames.Count(game => game.Achievements.Count > 0),
                retroIndex = busy ? null : retroIndex,
                achievementIndex = busy ? null : trophyGames.OrderBy(game => game.Name).Select(game => new { game.AppId, game.Name, libraryPath = CatalogOwnerMatches ? _registeredSteamGames.GetValueOrDefault(game.AppId)?.Path : null, game.PlaytimeMinutes, game.LastPlayedUnix, medals = SteamMedals.Count(game.Achievements), unlocked = game.Achievements.Count(item => item.Unlocked), total = game.Achievements.Count, previewIcons = SteamMedals.InDisplayOrder(game.Achievements).Take(6).Select(item => new { item.IconFile, item.IconUrl }), checkedUtc = game.AchievementsCheckedUtc }).ToArray(),
                games = summaries, busy, message,
                mobileQr = !silent && GetStr(root, "profileId") == owner ? _steamMobileQr : null,
                personal = activeSession?.Personal == true,
                savedPersonal = activeSession != null && SteamProfileStore.HasPersonal(directory, activeSession.SteamId),
                quotaPaused = currentOperation?.RetryAt > DateTimeOffset.UtcNow &&
                    currentOperation.Personal == (activeSession?.Personal == true),
                retryAt = currentOperation?.RetryAt,
                phase = _steamAuthorization != null ? "authorizing" : currentOperation?.Phase ?? "idle", progressCurrent = currentOperation?.Current ?? 0,
                progressTotal = currentOperation?.Total ?? 0, progressPercent = currentOperation?.Percent ?? 0,
                firstSync = currentOperation?.FirstSync ?? firstSync, pending = activeSession != null && currentOperation?.Pending == true });
        }
        try
        {
            if (action == "homeTrophyProgress")
            {
                if (!_interactiveUserSessionStarted ||
                    !string.Equals(GetStr(root, "profileId"), owner, StringComparison.OrdinalIgnoreCase) ||
                    !root.TryGetProperty("requestId", out var request) || request.ValueKind != JsonValueKind.Number ||
                    !request.TryGetInt32(out int requestId))
                    return true;

                var catalogs = ReadProfileCatalogs(directory) ?? new();
                var progress = ProfileTrophyGames(directory, ReadSteamPresentation(directory, generation), catalogs)
                    .Where(game => game.Achievements.Count > 0)
                    .Select(game => new { appId = game.AppId, earned = game.Achievements.Count(item => item.Unlocked), total = game.Achievements.Count })
                    .ToArray();
                var knownApps = progress.Select(game => game.appId).ToHashSet();
                var libraryAliases = knownApps.Count > 0 && CatalogOwnerMatches
                    ? _sessionTrophyIds.Where(item => knownApps.Contains(item.Value.App))
                        .ToDictionary(item => item.Key, item => item.Value.App)
                    : new Dictionary<string, int>();
                if (knownApps.Count > 0)
                {
                    var names = ProfileGameNames(directory, LoadGameHistoryForOwner(owner), catalogs);
                    foreach (var game in LoadGames())
                    {
                        int historyId = HistoryAppId(game, game.Name, names);
                        if (!knownApps.Contains(historyId)) continue;
                        foreach (var alias in new[] { game.Id, game.Path, game.LaunchUrl })
                            if (!string.IsNullOrEmpty(alias)) libraryAliases.TryAdd(alias, historyId);
                    }
                }
                if (owner == currentUserId && generation == _themeProfileGeneration)
                    PostProfileSyncMessage(new { type = "homeTrophyProgress", profileId = owner, requestId, progress, libraryAliases });
                return true;
            }
            if (action == "steamProfileAchievements")
            {
                int appId = root.TryGetProperty("appId", out var appValue) && appValue.TryGetInt32(out var parsedApp) ? parsedApp : 0;
                int offset = root.TryGetProperty("offset", out var offsetValue) && offsetValue.TryGetInt32(out var parsedOffset) ? Math.Max(0, parsedOffset) : 0;
                string requestId = root.TryGetProperty("requestId", out var requestValue) ? requestValue.GetString() ?? "" : "";
                var game = ProfileTrophyGames(directory,ReadSteamPresentation(directory,generation)).FirstOrDefault(g => g.AppId == appId);
                var items = SteamMedals.InDisplayOrder(game?.Achievements ?? []).Skip(offset).Take(40)
                    .Select(item => new { item.ApiName,item.Name, item.Description, item.Unlocked, item.UnlockTimeUnix, item.IconFile, item.IconUrl, item.GlobalUnlockPercent }).ToArray();
                PostProfileSyncMessage(new { type = "steamProfileAchievements", profileId = owner, requestId, appId, offset, total = game?.Achievements.Count ?? 0, items });
                return true;
            }
            if (action == "steamProfileStatus")
            {
                if (root.TryGetProperty("profileArtwork", out var artwork) && artwork.ValueKind == JsonValueKind.True &&
                    _interactiveUserSessionStarted && GetStr(root, "profileId") == owner)
                {
                    Interlocked.Exchange(ref _profileArtworkInterestGeneration, generation);
                    ResumeProfileSyncArtworkDownloads(owner, initialDelayMs: 400);
                }
                currentOperation = ReadSteamOperation(directory);
                bool authorizing = _steamAuthorization != null;
                bool running = !silent && (authorizing || _steamImportCancellation != null);
                Status(authorizing ? "Aguardando confirmação da Steam." :
                    currentOperation?.Message ?? "", running, currentOperation?.Error ?? "");
                return true;
            }
            if (action == "steamKeyPage")
            {
                OpenSteamBrowser("https://steamcommunity.com/dev/apikey");
                return true;
            }
            if (action is "steamModeStandard" or "steamUseSaved" or "steamUseClipboard")
            {
                var old = TryReadSteamSession(directory);
                bool standard = action == "steamModeStandard";
                if (_steamAuthorization != null || _steamImportGate.CurrentCount == 0)
                {
                    Status("Aguarde a sincronização atual.", true);
                    return true;
                }
                if (old == null || standard && !SteamLinkClient.ValidToken(old.Token))
                {
                    await BeginSteamConnectAsync(directory, owner, generation, Status, standard,
                        action == "steamUseClipboard" ? PersonalFromClipboard() : null);
                    return true;
                }
                var expected = SteamProfileStore.ModeRevisions(directory);
                var savedOperation = ReadSteamOperation(directory);
                if (!_steamImportGate.Wait(0)) return true;
                try
                {
                    SteamPersonalAccess? access = null;
                    if (!standard)
                    {
                        if (action == "steamUseSaved" && !SteamProfileStore.HasPersonal(directory, old.SteamId))
                            throw SteamPersonalAccess.Invalid();
                        access = action == "steamUseClipboard" ? PersonalFromClipboard() : SteamPersonalAccess.Read(directory);
                        using var check = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                        await access.VerifyAsync(SteamHttpClient, old.SteamId, check.Token);
                    }
                    if (!Current()) return true;
                    SteamProfileStore.ChangeMode(directory, old, !standard, access, expected, Current);
                }
                finally { _steamImportGate.Release(); }
                ScheduleCredentialSync(owner, delayMs: 250);
                if (!IsCurrentSession(owner,generation)) return true;
                if (savedOperation?.Pending == true || savedOperation?.Error == "personalKey")
                    return await TryHandleSteamProfileMessageAsync("steamImport", JsonSerializer.SerializeToElement(new { profileId = owner }));
                currentOperation = savedOperation;
                Status("Modo de sincronização atualizado.");
                ScheduleSteamRefresh(TimeSpan.FromSeconds(10));
                return true;
            }
            if (action is "steamConnect" or "steamConnectPc")
            {
                await BeginSteamConnectAsync(directory, owner, generation, Status, mobile: action == "steamConnect");
                return true;
            }
            if (action == "steamCancelConnect")
            {
                _steamAuthorization?.Cancel();
                ClearSteamAuthorization();
                Status("Conexão cancelada.");
                return true;
            }
            if (action == "steamPrivacy")
            {
                OpenSteamBrowser("https://steamcommunity.com/my/edit/settings");
                return true;
            }
            if (action == "steamDisconnect")
            {
                var old = TryReadSteamSession(directory);
                ResetSteamProfileSession();
                SteamProfileStore.Disconnect(directory, sessionRevision);
                PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
                ScheduleCredentialSync(owner, delayMs: 250);
                var after = StateStorage.GetRevision(sessionPath);
                bool revoked = old == null || !SteamLinkClient.ValidToken(old.Token) || await RevokeSteamAsync(old);
                if (IsCurrentSession(owner, generation) && StateStorage.GetRevision(sessionPath) == after)
                    Status(revoked ? "Conta desvinculada. O histórico e as conquistas foram mantidos."
                        : "Conta removida do console. Não foi possível encerrar a sessão no servidor.", false, revoked ? "" : "revocation");
                return true;
            }
            if (_steamAuthorization != null || !_steamImportGate.Wait(0))
            {
                if (automaticCompletion == null)
                {
                    currentOperation = ReadSteamOperation(directory);
                    Status(_steamAuthorization != null ? "Confirme a conta no navegador." : "Sincronização em andamento.", true);
                }
                return true;
            }
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(45));
            _steamImportCancellation = timeout;
            try
            {
                var session = TryReadSteamSession(directory) ?? throw new SteamLinkException("login", "Entre com a Steam para sincronizar.");
                var account = operationAccount = session.SteamId;
                currentOperation = ReadSteamOperation(directory);
                personalMode = session.Personal == true;
                if (currentOperation?.Account == account && currentOperation.Personal == personalMode &&
                    currentOperation.RetryAt is { } retryAt && retryAt > DateTimeOffset.UtcNow)
                {
                    ScheduleSteamRefresh(retryAt - DateTimeOffset.UtcNow);
                    Status(currentOperation.Message, false, currentOperation.Error);
                    return true;
                }
                bool resuming = currentOperation?.Pending == true && currentOperation.Account == account;
                var previous = ReadSteamPresentation(directory, generation);
                firstSync = previous == null || previous.Games.Count == 0;
                var token = timeout.Token;
                currentOperation = new SteamSyncOperation { Pending = true, Account = account, FirstSync = firstSync, Personal = personalMode,
                    Phase = "starting", Message = "Preparando a importação da Steam…", UpdatedUtc = DateTimeOffset.UtcNow };
                void Persist(SteamSyncOperation operation)
                {
                    if (!Current()) throw new OperationCanceledException(token);
                    StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [operationPath] = JsonSerializer.Serialize(operation) },
                        new Dictionary<string, long> { [sessionPath] = sessionRevision });
                }
                Persist(currentOperation);
                operationStarted = true;
                if (automaticCompletion == null)
                {
                    NotifySteamOperation(owner, "Importando biblioteca, horas e conquistas. Você pode continuar usando o Doorpi.", true);
                    Status(currentOperation.Message, true);
                }
                var writer = new SteamImportWriter(directory, account, sessionRevision, Current);
                var stage = await Task.Run(writer.ReadStage, token);
                if (!Current()) return true;
                if (stage != null) previous = stage;
                var lastStatus = DateTimeOffset.MinValue;
                var progress = new SteamImportProgress(update =>
                {
                    token.ThrowIfCancellationRequested();
                    var now = DateTimeOffset.UtcNow;
                    var next = new SteamSyncOperation { Pending = true, Account = account, Message = update.Message, Personal = personalMode,
                        Phase = update.Phase, Current = update.Current, Total = update.Total, Percent = update.Percent,
                        FirstSync = firstSync, UpdatedUtc = now };
                    currentOperation = next;
                    if (now - lastStatus < TimeSpan.FromSeconds(1) || update.Phase == "complete") return;
                    lastStatus = now;
                    Persist(next);
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (!Current() || _steamImportCancellation != timeout) return;
                        PostProfileSyncMessage(new { type = "steamProfileStatus", profileId = owner, linked = true, steamId = account,
                            busy = true, pending = true, phase = next.Phase, message = next.Message, error = "", personal = personalMode,
                            progressCurrent = next.Current, progressTotal = next.Total, progressPercent = next.Percent, firstSync });
                    });
                });
                var discovery = await Task.Run(() =>
                {
                    var rows = writer.ReadLocal();
                    string steam = GetSteamInstallPath();
                    IEnumerable<string> libraries;
                    try { libraries = GetSteamLibraries(steam); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { libraries = [steam]; }
                    return SteamLibraryDiscovery.Discover(steam, libraries, account, rows.History, rows.Library);
                }, token);
                if (!Current()) return true;
                int? target = root.TryGetProperty("appId", out var value) && value.TryGetInt32(out int selectedId) && selectedId > 0 ? selectedId : null;
                if (stage != null || firstSync || resuming) { target = null; recentOnly = false; }
                var client = new SteamWebApiClient(SteamHttpClient) {
                    Personal = personalMode ? SteamPersonalAccess.Read(directory) : null,
                    Automatic = automaticCompletion != null,
                    Resume = stage != null,
                    CheckpointAsync = (batch, ct) => Task.Run(() =>
                        writer.Stage(batch, JsonSerializer.Serialize(currentOperation), ct), ct)
                };
                var imported = await client.ImportAsync(account, session.Token, previous, progress, token, target, recentOnly, discovery.Candidates);
                if (!Current()) return true;
                currentOperation = new SteamSyncOperation { Pending = imported.RetryRequired, Account = account, Personal = personalMode,
                    Message = currentOperation.Message, Phase = imported.RetryRequired ? "pending-retry" : "complete",
                    Current = currentOperation.Current, Total = currentOperation.Total, Percent = imported.RetryRequired ? currentOperation.Percent : 100,
                    FirstSync = imported.RetryRequired && firstSync, UpdatedUtc = DateTimeOffset.UtcNow, RetryAt = client.RetryAt,
                    Error = imported.HiddenHours ? "private" : imported.RetryRequired ? "unavailable" : "" };
                if (imported.RetryRequired)
                {
                    await Task.Run(() => writer.Stage(imported, JsonSerializer.Serialize(currentOperation), token), token);
                    if (!Current()) return true;
                    automaticCompletion?.Invoke(false);
                    if (automaticCompletion == null || firstSync || resuming)
                    {
                        NotifySteamOperation(owner, currentOperation.Message, false);
                        ScheduleSteamRefresh(client.RetryAt - DateTimeOffset.UtcNow ?? TimeSpan.FromMinutes(10));
                    }
                    Status(currentOperation.Message, false, currentOperation.Error);
                    return true;
                }
                var completed = await Task.Run(() =>
                {
                    var observed = discovery.ReadCachedUnlocks(imported);
                    return writer.Commit(imported, JsonSerializer.Serialize(currentOperation), token, observed);
                }, token);
                if (!Current()) return true;
                automaticCompletion?.Invoke(true);
                statusData = completed;
                statusLoaded = true;
                ScheduleProfileSync(owner);
                ScheduleSocialSync(owner);
                ResumeProfileSyncArtworkDownloads(owner, initialDelayMs: 2000);
                if (automaticCompletion == null || firstSync || resuming)
                {
                    NotifySteamOperation(owner, currentOperation.Message, false);
                    ScheduleSteamRefresh(TimeSpan.FromHours(personalMode ? 2 : 6));
                }
                PublishTrophyChange(owner);
                Status(currentOperation.Message, false, currentOperation.Error);
            }
            finally
            {
                if (_steamImportCancellation == timeout) _steamImportCancellation = null;
                _steamImportGate.Release();
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or InvalidOperationException or IOException or
            HttpRequestException or JsonException or CryptographicException or OperationCanceledException or FormatException or UnauthorizedAccessException)
        {
            if (!Current()) return true;
            var error = exception is SteamLinkException failure ? failure.Code : "unavailable";
            string message = exception switch
            {
                SteamLinkException e => e.Message,
                SteamWebApiClient.RateLimitedException limited => limited.Message,
                StorageConflictException => "A biblioteca foi alterada. A sincronização será retomada.",
                OperationCanceledException => "Sincronização interrompida. O Doorpi vai retomar a importação.",
                InvalidDataException e => e.Message,
                InvalidOperationException e => e.Message,
                _ => "A consulta à Steam falhou. Os dados salvos foram mantidos. Tente novamente."
            };
            if (error == "login" && operationStarted)
            {
                SteamProfileStore.Disconnect(directory, sessionRevision, removeLegacy: false);
                _steamRefreshTimer.Stop();
                ScheduleCredentialSync(owner, delayMs: 1000, forcePull: true);
            }
            else if (operationStarted)
            {
                currentOperation = new SteamSyncOperation { Pending = error is not ("private" or "personalKey"), Account = operationAccount, Personal = personalMode,
                    Message = message, Error = error, Phase = "interrupted", Percent = Math.Min(98,currentOperation?.Percent ?? 0),
                    RetryAt = (exception as SteamWebApiClient.RateLimitedException)?.RetryAt,
                    Current = currentOperation?.Current ?? 0, Total = currentOperation?.Total ?? 0, FirstSync = firstSync,
                    UpdatedUtc = DateTimeOffset.UtcNow };
                try
                {
                    StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [operationPath] = JsonSerializer.Serialize(currentOperation) },
                        new Dictionary<string, long> { [sessionPath] = sessionRevision });
                }
                catch (StorageConflictException) { return true; }
                if (currentOperation.Pending) ScheduleSteamRefresh(currentOperation.RetryAt - DateTimeOffset.UtcNow ?? TimeSpan.FromMinutes(10));
            }
            if (automaticCompletion == null && operationStarted) NotifySteamOperation(owner, message, false);
            try { Status(message, false, error); }
            catch { PostProfileSyncMessage(new { type = "steamProfileStatus", profileId = owner, linked = SteamProfileStore.HasSession(directory),
                busy = false, error, message = "Não foi possível ler os dados Steam armazenados. Tente novamente." }); }
        }
        return true;
    }
}
