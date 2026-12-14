using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi;

internal sealed record RetroAchievement(int Id, string Title, string Description, bool Unlocked, bool Hardcore, long UnlockedAt,
    double? GlobalUnlockPercent = null, int? Points = null, int? RetroPoints = null,
    int? NumAwarded = null, int? NumDistinctPlayers = null)
{
    internal static double? Rarity(int? awarded, int? players) =>
        players is > 0 && awarded is >= 0 && awarded <= players ? 100d * awarded.Value / players.Value : null;
}
internal sealed record RetroGame(int Id, string Title, int ConsoleId, string Console, int Unlocked, int Total, int Hardcore,
    DateTimeOffset UpdatedAt, RetroAchievement[] Achievements);
internal sealed record RetroAccount(string Id, string DisplayName, DateTimeOffset? LastSyncedAt, string? LastSyncError);
internal sealed record RetroCollection(RetroAccount Connection, bool Syncing, RetroGame[] Games, int[]? PendingGameIds = null)
{
    public RetroCollection Validate()
    {
        if (Connection == null || string.IsNullOrWhiteSpace(Connection.Id) ||
            string.IsNullOrWhiteSpace(Connection.DisplayName) || Games == null)
            throw new InvalidDataException("Identidade RetroAchievements ausente.");

        var ids = new HashSet<int>();
        foreach (var g in Games)
        {
            if (g == null || g.Id <= 0 || !ids.Add(g.Id) || g.ConsoleId <= 0 || string.IsNullOrWhiteSpace(g.Title)
                || g.Total <= 0 || g.Achievements == null || g.Total != g.Achievements.Length)
                throw new InvalidDataException("Conjunto RetroAchievements incompleto.");
            var items = new HashSet<int>();
            foreach (var a in g.Achievements)
                if (a == null || a.Id <= 0 || !items.Add(a.Id) || string.IsNullOrWhiteSpace(a.Title)
                    || (a.Hardcore && !a.Unlocked) || a.UnlockedAt is < 0 or > 253402300799)
                    throw new InvalidDataException("Conquista RetroAchievements inválida.");
            if (g.Unlocked != g.Achievements.Count(a => a.Unlocked) || g.Hardcore != g.Achievements.Count(a => a.Hardcore))
                throw new InvalidDataException("Contagens RetroAchievements divergentes.");
        }
        return this;
    }
}

internal sealed record RetroChallenge(string Username, string Code, DateTimeOffset ExpiresAt);
internal sealed record RetroLocalLink(string ProtectedKey, RetroCollection Collection);
internal sealed record RetroCache(string SocialId, string Api, RetroCollection Collection);
internal sealed class RetroException(string code) : Exception(code)
{
    public string Code { get; } = code;
}

// No modo Social, somente o servidor conhece a chave da integração.
internal sealed class RetroClient(HttpClient client, Uri api, string access)
{
    private const string Link = "v1/connections/retroachievements";
    private const string Manage = "v1/me/connections/retroachievements";
    private static readonly JsonSerializerOptions Wire = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private async Task<T> Send<T>(HttpMethod method, string path, object? payload, CancellationToken token)
    {
        using var request = new HttpRequestMessage(method, new Uri(api, path));
        request.Headers.Authorization = new("Bearer", access);
        if (payload != null) request.Content = JsonContent.Create(payload);
        using var response = await client.SendAsync(request, token).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new RetroException("login");
            string? code = null;
            try
            {
                using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
                if (doc.RootElement.TryGetProperty("code", out var field)) code = field.GetString();
            }
            catch (JsonException) { }
            throw new RetroException(code ?? "retro_unavailable");
        }
        if (typeof(T) == typeof(bool)) return (T)(object)true;
        return await response.Content.ReadFromJsonAsync<T>(Wire, token).ConfigureAwait(false)
            ?? throw new InvalidDataException("Resposta RetroAchievements ausente.");
    }

    internal async Task<RetroChallenge> Start(string name, CancellationToken token)
    {
        var result = await Send<RetroChallenge>(HttpMethod.Post, Link + "/start", new { username = name }, token).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(result.Username) || !ValidCode(result.Code) || result.ExpiresAt <= DateTimeOffset.UtcNow)
            throw new InvalidDataException("Código RetroAchievements inválido.");
        return result;
    }

    internal static bool ValidCode(string? text) => text != null && Regex.IsMatch(text, @"\ADP-[A-Z0-9]{4}-[A-Z0-9]{4}\z");
    internal Task Complete(string code, CancellationToken token) => ValidCode(code)
        ? Send<bool>(HttpMethod.Post, Link + "/complete", new { code }, token)
        : throw new RetroException("invalid_state");
    internal Task Sync(CancellationToken token) => Send<bool>(HttpMethod.Post, Manage + "/sync", null, token);
    internal Task Disconnect(CancellationToken token) => Send<bool>(HttpMethod.Delete, Manage, null, token);
    internal async Task<RetroCollection?> Games(CancellationToken token)
    {
        try { return (await Send<RetroCollection>(HttpMethod.Get, Link + "/games", null, token).ConfigureAwait(false)).Validate(); }
        catch (RetroException e) when (e.Code == "connection_not_found") { return null; }
    }
}
