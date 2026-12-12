using System.Buffers;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Doorpi.Social;

internal sealed record TrophyCount(int Unlocked, int Total, bool Platinum);

/// <summary>Erro devolvido pelo Social ao recusar um snapshot.</summary>
internal sealed class SocialApiException(int status, string code, string message) : InvalidOperationException(message)
{
    internal int Status { get; } = status;
    internal string Code { get; } = code;
}

internal static class SocialSnapshot
{
    private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    internal static bool ValidCode(string code) => Regex.IsMatch(code, @"\A[0-9]{8}\z");
    internal static int SteamId(GameModel g)
    {
        if (g.LocalSteamAppId > 0) return g.LocalSteamAppId;
        string target = string.IsNullOrWhiteSpace(g.LaunchCommand) ? g.LaunchUrl ?? "" : g.LaunchCommand.Trim();
        var match = Regex.Match(target, @"^steam://(?:run|rungameid)/(\d+)(?:/|$)", RegexOptions.IgnoreCase);
        if (int.TryParse(match.Groups[1].Value, out var id)) return id;
        return string.IsNullOrWhiteSpace(target) && string.Equals(g.Source,"Steam",StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(g.Path, out id) && id > 0 ? id : 0;
    }

    internal static IEnumerable<GameModel> ProfileGames(List<GameModel> library, IEnumerable<GameHistoryEntry> history)
    {
        var byKey = library.Where(g => !string.IsNullOrEmpty(g.Id)).ToDictionary(g => g.Id);
        var bySteam = library.Where(g => SteamId(g) > 0).ToLookup(SteamId);
        var byName = library.ToLookup(g => g.Name.Trim(), StringComparer.OrdinalIgnoreCase);
        foreach (var entry in history.Where(h => h.TotalPlaytimeMinutes > 0))
        {
            byKey.TryGetValue(entry.LibraryGameKey, out var game);
            if (game == null && string.IsNullOrEmpty(entry.LibraryGameKey))
            {
                var matches = entry.SteamAppId > 0 ? bySteam[entry.SteamAppId] : byName[entry.Name.Trim()]
                    .Where(g => SteamId(g) == 0 && (entry.IgdbId > 0 ? g.IgdbId == entry.IgdbId : entry.MatchesLegacySession(g)));
                var unique = matches.Take(2).ToArray();
                if (unique.Length == 1) game = unique[0];
            }
            if (game == null)
            {
                string key = string.IsNullOrEmpty(entry.LibraryGameKey) ? entry.Id : entry.LibraryGameKey;
                if (string.IsNullOrEmpty(key) || byKey.ContainsKey(key)) continue;
                game = new GameModel { Id = key, HistoryEntryId = entry.Id, Name = entry.Name, Source = entry.Source,
                    LocalSteamAppId = entry.SteamAppId, IgdbId = entry.IgdbId, CatalogLookupHandled = entry.CatalogLookupHandled,
                    CatalogReviewDeferred = entry.CatalogReviewDeferred };
                byKey.Add(key, game);
            }
            if (entry.SteamAppId > 0 && entry.SteamAppId != SteamId(game) ||
                entry.IgdbId > 0 && game.IgdbId > 0 && entry.IgdbId != game.IgdbId) continue;
            game.TotalPlaytimeMinutes = Math.Max(game.TotalPlaytimeMinutes, entry.TotalPlaytimeMinutes);
            if (entry.LastPlayed > game.LastPlayed) game.LastPlayed = entry.LastPlayed;
        }
        return byKey.Values;
    }

    internal static string Build(string code, string owner, string profileName, IEnumerable<GameModel> library,
        IReadOnlyDictionary<int,TrophyCount> trophies, DateTimeOffset now)
    {
        if (!ValidCode(code)) throw new ArgumentException("Digite o código de 8 dígitos gerado no Social.");
        if (Encoding.UTF8.GetByteCount(owner) is < 8 or > 128 || !Regex.IsMatch(owner, @"\A[\p{L}\p{Nd}_.:\-]+\z")) throw new ArgumentException("O identificador deste perfil não é aceito pelo Social.");
        var games = library.Where(g => g.TotalPlaytimeMinutes > 0 && Encoding.UTF8.GetByteCount(g.Id) <= 200 && !UnsafeName(g.Id) && !g.Id.Contains('/') && !UnsafeName(g.Name))
            .OrderBy(LegacyCatalog.Unidentified).ThenByDescending(g => g.LastPlayed).ThenBy(g => g.Id, StringComparer.Ordinal).Take(5000).Select(g =>
            {
                int app = SteamId(g);
                trophies.TryGetValue(app, out var progress);
                return new { game_key = g.Id, igdb_id = app == 0 ? g.IgdbId : 0, steam_app_id = app,
                    name = LimitUtf8(g.Name, 300),
                    total_playtime_seconds = Math.Min(long.MaxValue / 60, g.TotalPlaytimeMinutes) * 60,
                    last_played_utc = g.LastPlayed == DateTime.MinValue ? (DateTime?)null : g.LastPlayed.ToUniversalTime(),
                    achievements_unlocked = progress?.Unlocked, achievements_total = progress?.Total, platinum = progress?.Platinum };
            });
        var buffer = new ArrayBufferWriter<byte>();
        using var writer = new Utf8JsonWriter(buffer);
        writer.WriteStartObject();
        writer.WriteNumber("schema_version", 1);
        writer.WriteString("code", code);
        writer.WriteString("account_id", owner);
        writer.WriteString("profile_name", UnsafeName(profileName) ? "Doorpi" : LimitUtf8(profileName, 100));
        writer.WriteString("generated_at", now.UtcDateTime);
        var groups = games.ToLookup(g => g.igdb_id <= 0 && g.steam_app_id <= 0);
        foreach (bool pending in new[] { false, true })
        {
            writer.WriteStartArray(pending ? "pending_games" : "games");
            foreach (var game in groups[pending])
            {
                var bytes = JsonSerializer.SerializeToUtf8Bytes(game, Json);
                // Reserve space for the pending array header and closing delimiters.
                if (writer.BytesCommitted + writer.BytesPending + bytes.Length + 32 > 2 * 1024 * 1024) break;
                writer.WriteRawValue(bytes, skipInputValidation: true);
            }
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
        writer.Flush();
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static string LimitUtf8(string value, int limit)
    {
        if (Encoding.UTF8.GetByteCount(value) <= limit) return value;
        int length = 0;
        foreach (var rune in value.EnumerateRunes())
        {
            limit -= rune.Utf8SequenceLength;
            if (limit < 0) break;
            length += rune.Utf16SequenceLength;
        }
        return value[..length];
    }

    private static bool UnsafeName(string name) => string.IsNullOrWhiteSpace(name) || name.Contains('\\') ||
        name.StartsWith('/') || name.Contains(":/") || name.Any(char.IsControl);

    internal static async Task<string> Send(HttpClient http, Uri endpoint, string json, CancellationToken token) =>
        (await SendWithIdentity(http,endpoint,json,token)).Name;

    internal static async Task<(string Name,string Id)> SendWithIdentity(HttpClient http, Uri endpoint, string json, CancellationToken token)
    {
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await http.PostAsync(endpoint, body, token);
        string raw = await response.Content.ReadAsStringAsync(token);
        if (!response.IsSuccessStatusCode)
        {
            string? code = null;
            string? message = null;
            try
            {
                using var detail = JsonDocument.Parse(raw);
                if (detail.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (detail.RootElement.TryGetProperty("code", out var key)) code = key.GetString();
                    if (detail.RootElement.TryGetProperty("message", out var text)) message = text.GetString();
                }
            }
            catch (JsonException) { }

            int status = (int)response.StatusCode;
            if (status == (int)HttpStatusCode.Gone || code == "invalid_state")
                throw new SocialApiException(status, "invalid_state",
                    "Código inválido, expirado ou já utilizado. Gere outro no Social.");
            throw new SocialApiException(status,
                string.IsNullOrWhiteSpace(code) ? "http_" + status : code,
                string.IsNullOrWhiteSpace(message) ? $"O Social recusou o snapshot (HTTP {status})." : message);
        }

        try
        {
            using var result = JsonDocument.Parse(raw);
            if (!result.RootElement.TryGetProperty("connection", out var account) ||
                !account.TryGetProperty("display_name", out var name) || string.IsNullOrWhiteSpace(name.GetString()))
                throw new SocialApiException(502, "invalid_response", "O Social não confirmou o vínculo.");
            return (name.GetString()!, account.TryGetProperty("id",out var id) ? id.GetString() ?? "" : "");
        }
        catch (JsonException)
        {
            throw new SocialApiException(502, "invalid_response", "O Social não confirmou o vínculo.");
        }
    }
}
