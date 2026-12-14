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
        if (!g.TargetIsCurrent || g.IsEmulated) return 0;
        string target = string.IsNullOrWhiteSpace(g.LaunchCommand) ? g.LaunchUrl ?? "" : g.LaunchCommand.Trim();
        var match = Regex.Match(target, @"^steam://(?:run|rungameid)/(\d+)(?:/|$)", RegexOptions.IgnoreCase);
        if (int.TryParse(match.Groups[1].Value, out var id))
            return g.LocalSteamAppId > 0 && id != g.LocalSteamAppId ? 0 : id;
        if (g.LocalSteamAppId > 0 && !target.Contains("://")) return g.LocalSteamAppId;
        return string.IsNullOrWhiteSpace(target) && string.Equals(g.Source,"Steam",StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(g.Path, out id) && id > 0 ? id : 0;
    }

    internal static IEnumerable<GameModel> ProfileGames(List<GameModel> library, IEnumerable<GameHistoryEntry> history)
    {
        var byKey = library.Where(g => !string.IsNullOrEmpty(g.Id)).GroupBy(g => g.Id)
            .Where(group => group.Select(g => (g.EvidenceKey, g.IgdbId, SteamId(g), g.TargetFingerprint())).Distinct().Count() == 1)
            .ToDictionary(group => group.Key, group => group.MaxBy(g => g.TotalPlaytimeMinutes)!);
        var bySteam = library.Where(g => SteamId(g) > 0).ToLookup(SteamId);
        var byIgdb = byKey.Values.Where(g => SteamId(g) == 0 && g.IgdbId > 0).ToLookup(g => g.IgdbId);
        foreach (var entry in history.Where(h => h.TotalPlaytimeMinutes > 0))
        {
            byKey.TryGetValue(entry.LibraryGameKey, out var game);
            if (game != null && entry.StatisticsKey.Length > 0 && game.EvidenceKey != entry.StatisticsKey) continue;
            if (game == null && string.IsNullOrEmpty(entry.LibraryGameKey) && entry.StatisticsKey.Length == 0)
            {
                var matches = entry.SteamAppId > 0 ? bySteam[entry.SteamAppId] : byIgdb[entry.IgdbId];
                var unique = matches.Take(2).ToArray();
                if (unique.Length == 1) game = unique[0];
            }
            if (game == null)
            {
                string key = string.IsNullOrEmpty(entry.LibraryGameKey) ? entry.Id : entry.LibraryGameKey;
                if (string.IsNullOrEmpty(key) || byKey.ContainsKey(key)) continue;
                game = new GameModel { Id = key, HistoryEntryId = entry.Id, Name = entry.Name, Source = entry.Source,
                    StatisticsKey = entry.StatisticsKey, OriginalCatalogTitle = entry.OriginalCatalogTitle,
                    LocalSteamAppId = entry.SteamAppId, IgdbId = entry.IgdbId, CatalogLookupHandled = entry.CatalogLookupHandled,
                    CatalogReviewDeferred = entry.CatalogReviewDeferred };
                byKey.Add(key, game);
            }
            // A identidade do histórico é a que vale. Nunca aplique horas de
            // um jogo a outro só porque o item local perdeu o ID ou o nome
            // coincide. Um ID ausente é restaurado; um ID diferente é recusado.
            int gameSteam = SteamId(game);
            if (!game.TargetIsCurrent || game.LocalSteamAppId > 0 && gameSteam == 0) continue;
            if (entry.SteamAppId > 0 && gameSteam > 0 && entry.SteamAppId != gameSteam) continue;
            if (entry.IgdbId > 0 && game.IgdbId > 0 && entry.IgdbId != game.IgdbId) continue;
            if (entry.SteamAppId > 0 && gameSteam == 0)
            {
                game.LocalSteamAppId = entry.SteamAppId;
                gameSteam = entry.SteamAppId;
            }
            if (entry.IgdbId > 0 && gameSteam > 0 && entry.SteamAppId == 0) continue;
            if (entry.IgdbId > 0 && game.IgdbId == 0) game.IgdbId = entry.IgdbId;
            if (entry.CatalogReviewDeferred && entry.LibraryGameKey == game.Id && LegacyCatalog.Unidentified(game))
                game.CatalogReviewDeferred = true;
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
        var games = library.Where(g => (g.TotalPlaytimeMinutes > 0 ||
                g.TotalPlaytimeMinutes == 0 && SteamId(g) > 0 && trophies.GetValueOrDefault(SteamId(g))?.Unlocked > 0) && g.TargetIsCurrent &&
                (g.LocalSteamAppId <= 0 || SteamId(g) == g.LocalSteamAppId) &&
                Encoding.UTF8.GetByteCount(g.EvidenceKey) <= 200 && !UnsafeName(g.EvidenceKey) && !g.EvidenceKey.Contains('/') && !UnsafeName(g.Name))
            .GroupBy(g => g.EvidenceKey, StringComparer.Ordinal)
            .Where(group => group.Select(g => (SteamId(g), g.IgdbId)).Distinct().Count() == 1)
            .Select(group => group.MaxBy(g => g.TotalPlaytimeMinutes)!)
            .Where(g => !g.CatalogReviewDeferred || !LegacyCatalog.Unidentified(g))
            .OrderBy(LegacyCatalog.Unidentified).ThenByDescending(g => g.LastPlayed).ThenBy(g => g.Id, StringComparer.Ordinal).Take(5000).Select(g =>
            {
                int app = SteamId(g);
                TrophyCount? progress = app > 0 ? trophies.GetValueOrDefault(app) : null;
                if (progress != null && (progress.Total <= 0 || progress.Unlocked < 0 || progress.Unlocked > progress.Total ||
                    progress.Platinum != (progress.Unlocked == progress.Total))) progress = null;
                return new { game_key = g.EvidenceKey, igdb_id = app == 0 ? g.IgdbId : 0, steam_app_id = app,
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
