using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Doorpi;

internal sealed record RetroProfile(string User, string ULID, string Motto);

// Only the documented read-only Web API. The host supplies a client without
// redirects or cookies. Never expose the request URI, including in exceptions.
internal sealed class RetroLocalClient(HttpClient http, string apiKey, TimeSpan? interval = null)
{
    private const int BatchSize = 12, PageSize = 500, MaxGames = 5000, MaxBytes = 8 * 1024 * 1024;
    private static readonly Regex Name = new(@"\A[A-Za-z0-9_.-]{1,32}\z");
    private static readonly Regex Ulid = new(@"\A[0-7][0-9A-HJKMNP-TV-Z]{25}\z");
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private sealed record Entry(int GameID, int ConsoleID, string Title, int MaxPossible,
        int NumAwarded, int NumAwardedHardcore);
    private sealed record Page(int? Total, int? Count, Entry[] Results);
    private sealed record Item(int ID, string Title, string? Description, int? Points, int? TrueRatio,
        int? NumAwarded, string? DateEarned, string? DateEarnedHardcore);
    private sealed record GameData(int ID, int ConsoleID, JsonElement ParentGameID, string Title,
        string ConsoleName, int NumAchievements, int? NumDistinctPlayers, Dictionary<int, Item> Achievements);

    // Respect the limit across successive account operations on the same HTTP transport.
    private sealed class Pacing
    {
        internal readonly SemaphoreSlim Gate = new(1, 1);
        internal DateTimeOffset Next, RetryAfter;
    }
    private static readonly ConditionalWeakTable<HttpClient, Pacing> Limits = new();
    private static RetroException Unavailable() => new("retro_unavailable");

    private async Task<T> Get<T>(string endpoint, string parameters, CancellationToken token) where T : class
    {
        if (string.IsNullOrWhiteSpace(apiKey)) throw new RetroException("retro_invalid_key");
        var pace = Limits.GetOrCreateValue(http);
        await pace.Gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (pace.RetryAfter > DateTimeOffset.UtcNow) throw new RetroException("retro_rate_limited");
            var delay = pace.Next - DateTimeOffset.UtcNow;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, token).ConfigureAwait(false);
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://retroachievements.org/API/API_{endpoint}.php?{parameters}&y={Uri.EscapeDataString(apiKey.Trim())}");
            request.Headers.UserAgent.ParseAdd("Doorpi/1.0 (Windows)");
            pace.Next = DateTimeOffset.UtcNow + (interval ?? TimeSpan.FromMilliseconds(350));
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new RetroException("retro_invalid_key");
                case HttpStatusCode.TooManyRequests:
                    var retry = response.Headers.RetryAfter;
                    pace.RetryAfter = retry?.Date ?? DateTimeOffset.UtcNow + (retry?.Delta ?? TimeSpan.FromMinutes(1));
                    throw new RetroException("retro_rate_limited");
                case HttpStatusCode.NotFound when endpoint == "GetUserProfile":
                    throw new RetroException("retro_user_not_found");
                case HttpStatusCode.OK:
                    break;
                default:
                    throw Unavailable();
            }
            if (response.Content.Headers.ContentLength > MaxBytes) throw Unavailable();
            using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
            using var body = new MemoryStream();
            var buffer = new byte[16384];
            int n;
            while ((n = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                if (body.Length + n > MaxBytes) throw Unavailable();
                body.Write(buffer, 0, n);
            }
            return JsonSerializer.Deserialize<T>(body.GetBuffer().AsSpan(0, (int)body.Length), Json) ?? throw Unavailable();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new OperationCanceledException(token);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or
            OperationCanceledException or FormatException or InvalidOperationException or ArgumentException)
        {
            throw Unavailable();
        }
        finally { pace.Gate.Release(); }
    }

    internal async Task<RetroProfile> Profile(string nameOrUlid, CancellationToken token)
    {
        if (!Name.IsMatch(nameOrUlid)) throw new RetroException("retro_invalid_username");
        var user = await Get<RetroProfile>("GetUserProfile", "u=" + nameOrUlid, token).ConfigureAwait(false);
        if (string.IsNullOrEmpty(user.ULID) && string.IsNullOrEmpty(user.User)) throw new RetroException("retro_user_not_found");
        if (!Ulid.IsMatch(user.ULID ?? "") || !Name.IsMatch(user.User ?? "") ||
            (Ulid.IsMatch(nameOrUlid) ? user.ULID != nameOrUlid :
                !string.Equals(user.User, nameOrUlid, StringComparison.OrdinalIgnoreCase))) throw Unavailable();
        return user with { Motto = user.Motto ?? "" };
    }

    private static bool Supplemental(string? title) =>
        title?.Contains("[Subset", StringComparison.OrdinalIgnoreCase) == true ||
        title?.Contains("~Subset~", StringComparison.OrdinalIgnoreCase) == true;

    private async Task<Dictionary<int, Entry>> Index(string ulid, CancellationToken token)
    {
        var index = new Dictionary<int, Entry>();
        int? total = null;
        do
        {
            var page = await Get<Page>("GetUserCompletionProgress",
                $"u={ulid}&o={index.Count}&c={PageSize}", token).ConfigureAwait(false);
            total ??= page.Total;
            if (total is null or < 0 or > MaxGames || page.Total != total ||
                page.Results == null || page.Count != page.Results.Length || page.Count > PageSize ||
                index.Count + page.Count > total || (page.Count == 0 && index.Count < total)) throw Unavailable();
            foreach (var entry in page.Results)
                if (entry == null || entry.GameID <= 0 || entry.ConsoleID <= 0 ||
                    string.IsNullOrWhiteSpace(entry.Title) || !index.TryAdd(entry.GameID, entry)) throw Unavailable();
        } while (index.Count < total);
        return index;
    }

    private static long Earned(string? value)
    {
        if (string.IsNullOrEmpty(value)) return 0;
        if (DateTimeOffset.TryParseExact(value, ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out var date) && date.ToUnixTimeSeconds() > 0) return date.ToUnixTimeSeconds();
        throw Unavailable();
    }

    private async Task<RetroGame?> ReadGame(string ulid, Entry entry, CancellationToken token)
    {
        var catalog = await Get<GameData>("GetGameExtended", $"i={entry.GameID}&f=3", token).ConfigureAwait(false);
        if (catalog.ID != entry.GameID || catalog.ConsoleID != entry.ConsoleID ||
            string.IsNullOrWhiteSpace(catalog.Title) || string.IsNullOrWhiteSpace(catalog.ConsoleName)) throw Unavailable();
        // An official subset also has f=3. Missing ParentGameID is not confirmation of a base set.
        if (Supplemental(catalog.Title) ||
            (catalog.ParentGameID.ValueKind == JsonValueKind.Number && catalog.ParentGameID.TryGetInt32(out var parent) && parent > 0))
            return null;
        if (catalog.ParentGameID.ValueKind != JsonValueKind.Null || catalog.NumAchievements <= 0 ||
            catalog.Achievements?.Count != catalog.NumAchievements) throw Unavailable();
        var progress = await Get<GameData>("GetGameInfoAndUserProgress", $"u={ulid}&g={entry.GameID}", token).ConfigureAwait(false);
        if (progress.ID != catalog.ID || progress.ConsoleID != catalog.ConsoleID ||
            progress.ParentGameID.ValueKind != JsonValueKind.Null || Supplemental(progress.Title) ||
            progress.NumAchievements != catalog.NumAchievements || progress.Achievements == null) throw Unavailable();

        var items = new List<RetroAchievement>(catalog.NumAchievements);
        foreach (var (id, item) in catalog.Achievements.OrderBy(kv => kv.Key))
        {
            if (id <= 0 || item?.ID != id || string.IsNullOrWhiteSpace(item.Title) ||
                !progress.Achievements.TryGetValue(id, out var status) || status?.ID != id) throw Unavailable();
            var normal = Earned(status.DateEarned);
            var hard = Earned(status.DateEarnedHardcore);
            var first = normal == 0 || (hard > 0 && hard < normal) ? hard : normal;
            int? awarded = item.NumAwarded, players = catalog.NumDistinctPlayers;
            double? percent = RetroAchievement.Rarity(awarded, players);
            items.Add(new RetroAchievement(id, item.Title, item.Description ?? "", first > 0, hard > 0, first,
                percent, item.Points, item.TrueRatio, awarded, players));
        }
        return new RetroGame(catalog.ID, catalog.Title, catalog.ConsoleID, catalog.ConsoleName,
            items.Count(item => item.Unlocked), items.Count, items.Count(item => item.Hardcore), DateTimeOffset.UtcNow, items.ToArray());
    }

    internal async Task<RetroCollection> Sync(RetroCollection current, CancellationToken token)
    {
        var account = current.Validate().Connection;
        if (!Ulid.IsMatch(account.Id)) throw new RetroException("retro_invalid_username");
        var index = await Index(account.Id, token).ConfigureAwait(false);
        var games = current.Games.ToDictionary(game => game.Id);
        var changedBefore = DateTimeOffset.UtcNow.AddDays(-1);
        int Priority(Entry entry)
        {
            if (!games.TryGetValue(entry.GameID, out var prior)) return 0;
            if (entry.ConsoleID != prior.ConsoleId || entry.MaxPossible != prior.Total ||
                entry.NumAwarded != prior.Unlocked || entry.NumAwardedHardcore != prior.Hardcore) return 1;
            return prior.UpdatedAt <= changedBefore ? 2 : 3;
        }

        // Re-read the index before each batch. A disappeared entry may simply be temporarily
        // unavailable. Only positive evidence of a subset is allowed to remove a cached game.
        var partial = current.Syncing && account.LastSyncError == "retro_partial";
        foreach (var id in games.Keys.ToArray())
        {
            if (!index.TryGetValue(id, out var entry) || entry.MaxPossible <= 0) partial = true;
            else if (Supplemental(entry.Title)) games.Remove(id);
        }
        var pending = current.Syncing && current.PendingGameIds != null ? current.PendingGameIds.ToHashSet() : null;
        var queue = index.Values.Where(e => e.MaxPossible > 0 && !Supplemental(e.Title) &&
            (pending?.Contains(e.GameID) ?? Priority(e) < 3)).OrderBy(Priority).ToArray();
        foreach (var entry in queue.Take(BatchSize))
        {
            try
            {
                var game = await ReadGame(account.Id, entry, token).ConfigureAwait(false);
                if (game == null) games.Remove(entry.GameID);
                else games[game.Id] = game;
            }
            catch (RetroException ex) when (ex.Code == "retro_unavailable")
            {
                // Retain the last complete snapshot. Continue to the next game even across batches.
                partial = true;
            }
        }
        token.ThrowIfCancellationRequested();
        var remaining = queue.Skip(BatchSize).Select(entry => entry.GameID).ToArray();
        var updated = account with { LastSyncedAt = DateTimeOffset.UtcNow, LastSyncError = partial ? "retro_partial" : null };
        return new RetroCollection(updated, remaining.Length > 0, games.Values.OrderBy(g => g.Id).ToArray(),
            remaining.Length > 0 ? remaining : null).Validate();
    }
}
