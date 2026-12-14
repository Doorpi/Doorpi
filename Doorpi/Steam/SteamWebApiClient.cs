using System.Net;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi.Steam;

public sealed class SteamWebApiClient(HttpClient http)
{
    internal sealed class RateLimitedException(TimeSpan? delay) : InvalidOperationException("A Steam limitou as consultas. O Doorpi retomará a importação automaticamente.")
    {
        internal DateTimeOffset RetryAt { get; } = DateTimeOffset.UtcNow.AddSeconds(
            Math.Clamp(delay?.TotalSeconds ?? 600, 60, 86400) + Random.Shared.Next(5, 60));
    }
    internal DateTimeOffset? RetryAt { get; private set; }
    internal SteamPersonalAccess? Personal { get; init; }
    internal bool Automatic { get; init; }
    private int _pace = 225;
    internal Func<SteamProfileData, CancellationToken, Task>? CheckpointAsync { get; init; }
    internal bool Resume { get; init; }
    private long _nextRequest;

    public static string ParseAccount(string input)
    {
        input = input.Trim();
        if (Regex.IsMatch(input, "\\A7656119[0-9]{10}\\z")) return input;
        if (Uri.TryCreate(input, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "steamcommunity.com" && uri.Query.Length == 0 && uri.Fragment.Length == 0)
        {
            string[] parts = uri.AbsolutePath.Trim('/').Split('/');
            if (parts.Length == 2 && parts[0] is "id" or "profiles") return ParseAccount(parts[1]);
        }
        if (Regex.IsMatch(input, "\\A[a-zA-Z0-9_-]{2,64}\\z") && !input.All(char.IsDigit)) return input;
        throw new InvalidDataException("Informe o SteamID64 ou o endereço https://steamcommunity.com/id/... do perfil.");
    }

    private async Task<JsonDocument> GetAsync(string method, string arguments, string session, CancellationToken token)
    {
        // Requests are sequential. Pace every endpoint, including schema and rarity.
        long wait = _nextRequest - Environment.TickCount64;
        if (wait > 0) await Task.Delay(TimeSpan.FromMilliseconds(wait), token).ConfigureAwait(false);
        _nextRequest = Environment.TickCount64 + _pace;
        using var request = Personal?.Request(method, arguments) ??
            new HttpRequestMessage(HttpMethod.Get, SteamLinkClient.Origin + "/v1/steam/" + method + "?" + arguments);
        if (Personal == null) request.Headers.Authorization = new("Bearer", session);
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (Personal == null && response.Headers.Contains("X-Doorpi-Paced")) _pace = 750;
        if (Personal != null && (response.StatusCode == HttpStatusCode.Unauthorized ||
            response.StatusCode == HttpStatusCode.Forbidden && method == "ISteamUser/GetPlayerSummaries/v2"))
            throw SteamPersonalAccess.Invalid();
        if (response.StatusCode == HttpStatusCode.Unauthorized) throw new SteamLinkException("login", "A sessão Steam expirou. Entre novamente.");
        if (response.StatusCode == HttpStatusCode.Forbidden) throw PrivateProfile();
        if ((response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.InternalServerError) &&
            method.EndsWith("/GetPlayerAchievements/v1", StringComparison.Ordinal))
            return JsonDocument.Parse("""{"playerstats":{"success":false}}""");
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var header = response.Headers.RetryAfter;
            var failure = new RateLimitedException(header?.Delta ?? (header?.Date - DateTimeOffset.UtcNow));
            RetryAt = failure.RetryAt;
            throw failure;
        }
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("A Steam está indisponível para esta consulta. Os dados anteriores foram preservados.");
        if (response.Content.Headers.ContentLength > 16 * 1024 * 1024) throw new InvalidDataException("Resposta Steam excede o limite permitido.");
        await using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] bytes = new byte[8192];
        int read;
        while ((read = await stream.ReadAsync(bytes, token).ConfigureAwait(false)) > 0)
        {
            if (buffer.Length + read > 16 * 1024 * 1024) throw new InvalidDataException("Resposta Steam excede o limite permitido.");
            buffer.Write(bytes, 0, read);
        }
        return JsonDocument.Parse(buffer.ToArray());
    }

    private async Task LoadAchievementIconsAsync(SteamGameData game, string session, CancellationToken token)
    {
        using var schema = await GetAsync("ISteamUserStats/GetSchemaForGame/v2", "appid=" + game.AppId, session, token);
        if (!schema.RootElement.GetProperty("game").TryGetProperty("availableGameStats", out var stats) ||
            !stats.TryGetProperty("achievements", out var entries))
            throw new InvalidDataException("Catálogo de conquistas Steam incompleto.");
        var achievements = game.Achievements.ToDictionary(item => item.ApiName, StringComparer.Ordinal);
        if (!entries.EnumerateArray().Select(a => a.GetProperty("name").GetString()).ToHashSet(StringComparer.Ordinal)
                .SetEquals(achievements.Keys))
            throw new InvalidDataException("As conquistas do jogador divergem do catálogo Steam.");
        foreach (var entry in entries.EnumerateArray())
        {
            if (!entry.TryGetProperty("name", out var name) || !achievements.TryGetValue(name.GetString() ?? "", out var item) ||
                !entry.TryGetProperty("icon", out var icon) || !Uri.TryCreate(icon.GetString(), UriKind.Absolute, out var uri)) continue;
            if (uri.Scheme == "http" && uri.IsDefaultPort) uri = new UriBuilder(uri) { Scheme = "https", Port = -1 }.Uri;
            if (SteamAchievementData.IsSteamImage(uri.AbsoluteUri)) item.IconUrl = uri.AbsoluteUri;
            string file = Path.GetFileName(uri.AbsolutePath);
            if (Regex.IsMatch(file, @"\A[0-9a-fA-F]{40}\.(jpg|png)\z")) item.IconFile = file;
        }
    }

    public async Task<SteamProfileData> ImportAsync(string account, string session, SteamProfileData? previous, IProgress<SteamImportProgressUpdate>? progress, CancellationToken token, int? targetAppId = null, bool recentOnly = false, IReadOnlyDictionary<int,string>? localGames = null)
    {
        try { return await ImportCoreAsync(account, session, previous, progress, token, targetAppId, recentOnly, localGames).ConfigureAwait(false); }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or OverflowException or FormatException)
        {
            throw new InvalidDataException("A Steam retornou dados incompletos ou em formato inesperado. Os dados anteriores foram preservados.");
        }
    }

    private static SteamLinkException PrivateProfile() => new("private",
        "A Steam restringiu os dados. Torne públicos o perfil, os detalhes dos jogos e as horas jogadas e sincronize novamente.");

    private static bool Transient(Exception e, CancellationToken token) => !token.IsCancellationRequested &&
        (e is HttpRequestException or JsonException or IOException or InvalidDataException or KeyNotFoundException or
         FormatException or OverflowException or OperationCanceledException || e is InvalidOperationException and not SteamLinkException);

    private async Task<SteamProfileData> ImportCoreAsync(string account, string session, SteamProfileData? previous,
        IProgress<SteamImportProgressUpdate>? progress, CancellationToken token, int? targetAppId, bool recentOnly,
        IReadOnlyDictionary<int,string>? localGames)
    {
        if (!SteamLinkClient.ValidSteamId(account) || Personal == null && !SteamLinkClient.ValidToken(session))
            throw new SteamLinkException("login", "Entre com a Steam para sincronizar.");
        if (previous != null && previous.SteamId != account)
        {
            if (previous.Games.Count > 0) throw new SteamLinkException("account", "Os dados deste perfil pertencem a outra conta Steam.");
            previous = null;
        }
        token.ThrowIfCancellationRequested();
        bool full = !recentOnly && !targetAppId.HasValue;
        var result = new SteamProfileData { SteamId = account };
        var oldGames = previous?.Games.ToDictionary(x => x.AppId) ?? new();
        var candidates = new Dictionary<int, SteamGameData>();
        var confirmed = new HashSet<int>();
        progress?.Report(new("account", "Identificando o perfil Steam…", Percent: 0));
        if (full || previous == null)
        {
            using var summary = await GetAsync("ISteamUser/GetPlayerSummaries/v2", "steamids=" + account, session, token).ConfigureAwait(false);
            var players = summary.RootElement.GetProperty("response").GetProperty("players");
            if (players.GetArrayLength() != 1 || players[0].GetProperty("steamid").GetString() != account)
                throw new InvalidDataException("A Steam não confirmou a identidade do jogador.");
            result.DisplayName = players[0].GetProperty("personaname").GetString() ?? "";
            result.AvatarUrl = players[0].GetProperty("avatarfull").GetString() ?? "";
        }
        bool limited = false, retry = false, hiddenHours = false;
        int unavailable = 0;
        progress?.Report(new("library", "Consultando a biblioteca e as horas…", Percent: 3));

        async Task ReadLibrary(bool recent)
        {
            string method = recent ? "IPlayerService/GetRecentlyPlayedGames/v1" : "IPlayerService/GetOwnedGames/v1";
            string filter = !recent && targetAppId.HasValue ? "&appids_filter[0]=" + targetAppId.Value : "";
            string args = "steamid=" + account + (recent ? "" : "&include_appinfo=true&include_played_free_games=true" + filter);
            using var library = await GetAsync(method, args, session, token).ConfigureAwait(false);
            var body = library.RootElement.GetProperty("response");
            if (!body.TryGetProperty(recent ? "total_count" : "game_count", out var count)) throw PrivateProfile();
            int expected = count.GetInt32();
            bool hasGames = body.TryGetProperty("games", out var entries);
            int returned = hasGames ? entries.GetArrayLength() : 0;
            // Family licenses can add games beyond game_count. Only a shorter
            // list means the response is incomplete.
            if (expected < 0 || expected > 20000 || returned > 20000 || returned < expected)
                throw new InvalidDataException("Biblioteca Steam incompleta. Os dados anteriores foram mantidos.");
            if (!hasGames) return;
            foreach (var entry in entries.EnumerateArray())
            {
                int app = entry.GetProperty("appid").GetInt32();
                if (targetAppId.HasValue && app != targetAppId.Value) continue;
                if (app <= 0) throw new InvalidDataException("AppID Steam inválido.");
                long minutes = 0;
                if (entry.TryGetProperty("playtime_forever", out var time)) minutes = time.GetInt64();
                else hiddenHours = true;
                if (minutes < 0 || minutes > long.MaxValue / 60) throw new InvalidDataException("Horas Steam inválidas.");
                var title = entry.TryGetProperty("name", out var name) ? name.GetString() : null;
                if (!candidates.TryGetValue(app, out var game))
                    candidates.Add(app, game = new() { AppId = app, Id = app.ToString(),
                        Name = title ?? oldGames.GetValueOrDefault(app)?.Name ?? localGames?.GetValueOrDefault(app) ?? "Steam " + app });
                game.PlaytimeMinutes = Math.Max(minutes, game.PlaytimeMinutes);
                if (entry.TryGetProperty("rtime_last_played", out var last)) game.LastPlayedUnix = Math.Max(game.LastPlayedUnix, last.GetInt64());
                confirmed.Add(app);
            }
        }
        if (!recentOnly) await ReadLibrary(false).ConfigureAwait(false);
        try { await ReadLibrary(true).ConfigureAwait(false); }
        catch (RateLimitedException) when (!recentOnly) { limited = true; }
        catch (SteamLinkException ex) when (ex.Code == "private" && !recentOnly) { hiddenHours = true; }
        catch (Exception ex) when (!recentOnly && Transient(ex, token)) { retry = true; }

        if (targetAppId is > 0)
            candidates.TryAdd(targetAppId.Value, new() { AppId = targetAppId.Value, Id = targetAppId.Value.ToString(),
                Name = oldGames.GetValueOrDefault(targetAppId.Value)?.Name ?? "" });
        else if (!recentOnly && localGames != null)
        {
            foreach (var (id, title) in localGames)
                if (id > 0 && !string.IsNullOrEmpty(title))
                    candidates.TryAdd(id, new() { AppId = id, Id = id.ToString(), Name = oldGames.GetValueOrDefault(id)?.Name ?? title });
        }

        var forced = previous?.PendingAppIds.ToHashSet() ?? [];
        // Local candidates can disappear between boots (for example on a
        // removable drive). Still finish the requests already in the queue.
        if (Resume)
            foreach (int id in forced)
                candidates.TryAdd(id, new() { AppId = id, Id = id.ToString(), Name = oldGames.GetValueOrDefault(id)?.Name ?? "Steam " + id });
        var checkedLocal = previous?.CheckedLocalAppIds.ToHashSet() ?? [];
        var now = DateTimeOffset.UtcNow;
        var refreshBefore = now.AddDays(Personal == null ? -7 : -1);
        var reviewBefore = now.AddDays(Automatic && Personal == null ? -28 : -1);
        bool NeedsCheck(SteamGameData game) =>
            forced.Contains(game.AppId) || targetAppId.HasValue ||
            (!(Resume && !confirmed.Contains(game.AppId) && checkedLocal.Contains(game.AppId)) &&
            (!oldGames.TryGetValue(game.AppId, out var cached) ||
            !cached.AchievementsCheckedUtc.HasValue || (!Resume && cached.AchievementsCheckedUtc <= reviewBefore) ||
            game.PlaytimeMinutes > cached.PlaytimeMinutes || game.LastPlayedUnix > cached.LastPlayedUnix ||
            recentOnly && confirmed.Contains(game.AppId) &&
            (!Automatic || Personal != null || cached.AchievementsCheckedUtc <= now.AddDays(-1))));
        var pending = candidates.Values.Where(NeedsCheck)
            .OrderByDescending(g => g.PlaytimeMinutes > 0 || localGames?.ContainsKey(g.AppId) == true)
            .ThenByDescending(g => g.LastPlayedUnix).ThenByDescending(g => g.PlaytimeMinutes).ToList();
        var remaining = pending.Select(g => g.AppId).ToHashSet();
        int total = Resume ? candidates.Count : pending.Count;
        SteamProfileData Snapshot()
        {
            result.Games = candidates.Values.Where(g => confirmed.Contains(g.AppId) ||
                (g.Achievements.Any(a => a.Unlocked) && g.Name.Length > 0)).ToList();
            var merged = SteamProfileMerge.Merge(previous, result)!;
            merged.PendingAppIds = remaining.Order().ToArray();
            merged.CheckedLocalAppIds = checkedLocal.Order().ToArray();
            merged.HiddenHours = hiddenHours;
            return merged;
        }
        async Task Checkpoint()
        {
            if (CheckpointAsync == null) return;
            var snapshot = Snapshot();
            snapshot.RetryRequired = true;
            await CheckpointAsync(snapshot, token).ConfigureAwait(false);
        }
        if (full && pending.Count > 0) await Checkpoint().ConfigureAwait(false);
        int completed = 0;
        foreach (var game in pending)
        {
            if (limited) break;
            token.ThrowIfCancellationRequested();
            int checkedCount = total - remaining.Count;
            progress?.Report(new("achievements", $"Consultando {game.Name} ({checkedCount + 1} de {total})…",
                checkedCount, total, 5 + checkedCount * 93 / total));
            try
            {
                using var response = await GetAsync("ISteamUserStats/GetPlayerAchievements/v1",
                    "steamid=" + account + "&appid=" + game.AppId + "&l=portuguese", session, token).ConfigureAwait(false);
                var stats = response.RootElement.GetProperty("playerstats");
                if (stats.TryGetProperty("steamID", out var identity) && identity.GetString() != account)
                    throw new InvalidDataException("Conquistas de outro jogador.");
                if (stats.TryGetProperty("gameName", out var title) && title.GetString() is { Length: > 0 } name && !confirmed.Contains(game.AppId))
                    game.Name = name;
                bool success = stats.GetProperty("success").GetBoolean();
                if (!success && stats.TryGetProperty("error", out var reason) &&
                    reason.GetString()?.Contains("private", StringComparison.OrdinalIgnoreCase) == true)
                    throw PrivateProfile();
                if (success && stats.TryGetProperty("achievements", out var entries))
                {
                    var items = new List<SteamAchievementData>();
                    var seen = new HashSet<string>(StringComparer.Ordinal);
                    foreach (var entry in entries.EnumerateArray())
                    {
                        string id = entry.GetProperty("apiname").GetString() ?? "";
                        var earned = entry.GetProperty("achieved").GetInt32();
                        if (string.IsNullOrWhiteSpace(id) || !seen.Add(id) || earned is < 0 or > 1)
                            throw new InvalidDataException("Conquista Steam inconsistente.");
                        items.Add(new() { Id = game.AppId + "/" + id, AppId = game.AppId, ApiName = id,
                            Name = entry.TryGetProperty("name", out var label) ? label.GetString() ?? id : id,
                            Description = entry.TryGetProperty("description", out var desc) ? desc.GetString() ?? "" : "",
                            Unlocked = earned == 1, UnlockTimeUnix = entry.TryGetProperty("unlocktime", out var time)
                                ? Math.Max(0, time.GetInt64()) : 0 });
                    }
                    if (items.Count == 0 && oldGames.GetValueOrDefault(game.AppId)?.Achievements.Count > 0)
                    {
                        // Steam returned an empty list while a saved list exists.
                        // Keep the saved achievements and finish this game.
                        unavailable++;
                    }
                    else
                    {
                        if (items.Count > 0)
                        {
                            var old = oldGames.GetValueOrDefault(game.AppId);
                            var cached = old?.Achievements.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
                            if (old?.AchievementsCheckedUtc <= refreshBefore || items.Any(a => cached?.GetValueOrDefault(a.ApiName)?.GlobalUnlockPercent == null))
                            {
                                using var global = await GetAsync("ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2", "gameid=" + game.AppId, session, token).ConfigureAwait(false);
                                if (global.RootElement.TryGetProperty("achievementpercentages", out var percentages) && percentages.TryGetProperty("achievements", out var values))
                                {
                                    var byName = items.ToDictionary(item => item.ApiName, StringComparer.Ordinal);
                                    foreach (var value in values.EnumerateArray())
                                        if (value.TryGetProperty("name", out var key) && byName.TryGetValue(key.GetString() ?? "", out var item)
                                            && value.TryGetProperty("percent", out var raw)) item.GlobalUnlockPercent = SteamMedals.ParsePercent(raw);
                                }
                            }
                            if (cached?.Count != items.Count || items.Any(a => cached?.GetValueOrDefault(a.ApiName)?.IconUrl == null))
                                await LoadAchievementIconsAsync(new SteamGameData { AppId = game.AppId, Achievements = items }, session, token).ConfigureAwait(false);
                        }
                        game.Achievements = items;
                    }
                }
                else if (!success)
                {
                    // Steam reports no achievement data for this title. Saved
                    // achievements survive the merge; do not block the sync.
                    unavailable++;
                }
                // Success without an achievements list means the title exposes
                // only stats. There is nothing to import and nothing to retry.
                game.AchievementsCheckedUtc = DateTimeOffset.UtcNow;
                remaining.Remove(game.AppId);
            }
            catch (RateLimitedException) { limited = true; break; }
            catch (SteamLinkException ex) when (ex.Code == "private")
            {
                unavailable++;
                if (confirmed.Contains(game.AppId)) hiddenHours = true;
                else remaining.Remove(game.AppId);
            }
            catch (Exception ex) when (Transient(ex, token))
            {
                unavailable++;
                retry = true;
            }
            if (!confirmed.Contains(game.AppId) && !remaining.Contains(game.AppId)) checkedLocal.Add(game.AppId);
            completed++;
            if (completed % 20 == 0 && completed < pending.Count) await Checkpoint().ConfigureAwait(false);
        }
        var imported = Snapshot();
        imported.RetryRequired = limited || retry || hiddenHours || remaining.Count > 0;
        string message = limited ? "A Steam limitou as consultas. O Doorpi vai retomar a importação."
            : hiddenHours ? PrivateProfile().Message
            : retry ? "Importação parcial. O Doorpi vai tentar novamente."
            : unavailable == 0 ? "Dados da Steam atualizados." : $"Dados atualizados. Conquistas indisponíveis em {unavailable} jogos.";
        progress?.Report(new("complete", message, total - remaining.Count, total,
            total == 0 ? 98 : 5 + (total - remaining.Count) * 93 / total));
        return imported;
    }
}
