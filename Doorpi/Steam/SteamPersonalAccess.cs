using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi.Storage;

namespace Doorpi.Steam;

// A local user key is only ever sent to Valve. The shared transport has
// no reference to it, including on retries, HTTP errors or redirects.
internal sealed class SteamPersonalAccess
{
    private readonly string _key;
    internal SteamPersonalAccess(string value)
    {
        if (value.Length != 32 || !value.All(Uri.IsHexDigit)) throw Invalid();
        _key = value;
    }

    internal static SteamLinkException Invalid() => new("personalKey", "A chave pessoal não é válida. Copie a chave da Steam e tente novamente.");
    // Used only to place the key in the user's credential vault. Never log or
    // forward the returned value outside this process.
    internal string ExportSecret() => _key;
    internal HttpRequestMessage Request(string method, string arguments)
    {
        if (method is not ("ISteamUser/GetPlayerSummaries/v2" or "IPlayerService/GetOwnedGames/v1" or
            "IPlayerService/GetRecentlyPlayedGames/v1" or "ISteamUserStats/GetPlayerAchievements/v1" or
            "ISteamUserStats/GetSchemaForGame/v2" or "ISteamUserStats/GetGlobalAchievementPercentagesForApp/v2"))
            throw new InvalidDataException("Consulta Steam inválida.");
        if (method == "IPlayerService/GetOwnedGames/v1") arguments += "&include_family_licenses=1&skip_unvetted_apps=0";
        var request = new HttpRequestMessage(HttpMethod.Get, "https://api.steampowered.com/" + method + "/?" + arguments);
        request.Headers.Add("x-webapi-key", _key);
        return request;
    }

    internal async Task VerifyAsync(HttpClient http, string account, CancellationToken token)
    {
        if (!SteamLinkClient.ValidSteamId(account)) throw Invalid();
        using var request = Request("ISteamUser/GetPlayerSummaries/v2", "steamids=" + account);
        using var response = await http.SendAsync(request, token).ConfigureAwait(false);
        if ((int)response.StatusCode is 401 or 403) throw Invalid();
        response.EnsureSuccessStatusCode();
        using var data = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token).ConfigureAwait(false));
        if (!data.RootElement.TryGetProperty("response", out var body) ||
            !body.TryGetProperty("players", out var players) || players.GetArrayLength() != 1 ||
            !players[0].TryGetProperty("steamid", out var id) || id.GetString() != account)
            throw Invalid();
    }

    internal string Protect(string directory)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(_key);
        try { return JsonSerializer.Serialize(Convert.ToBase64String(ProtectedData.Protect(bytes,
            KeyEntropy(directory), DataProtectionScope.CurrentUser))); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    // Compatible with the original Windows profile envelope.
    private static byte[] KeyEntropy(string directory) => Encoding.UTF8.GetBytes(Path.GetFullPath(directory).ToUpperInvariant());

    internal static SteamPersonalAccess Read(string directory)
    {
        try
        {
            string path = SteamProfileStore.PersonalPath(directory);
            if (!StateStorage.Exists(path)) throw Invalid();
            var envelope = JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(path)) ?? throw Invalid();
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(envelope), KeyEntropy(directory), DataProtectionScope.CurrentUser);
            try { return new(Encoding.UTF8.GetString(bytes)); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch (Exception ex) when (ex is FormatException or CryptographicException or JsonException) { throw Invalid(); }
    }
}

public static partial class SteamProfileStore
{
    internal static string PersonalPath(string directory) => Path.Combine(directory, "steam-credentials.json");
    private static string ConnectedPath(string directory) => Path.Combine(directory, "steam-connection.json");
    private static string LegacyAccount(string directory)
    {
        var path = ConnectedPath(directory);
        if (!StateStorage.Exists(path)) return "";
        var value = JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(path)) ?? throw new InvalidDataException("Conta Steam inválida.");
        return SteamWebApiClient.ParseAccount(value);
    }

    private static string? ReadSessionAccount(string directory)
    {
        try { return ReadSession(directory)?.SteamId; }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or InvalidDataException) { return null; }
    }

    internal static bool HasPersonal(string directory, string account)
    {
        if (!StateStorage.Exists(PersonalPath(directory))) return false;
        string linked = LegacyAccount(directory);
        if (SteamLinkClient.ValidSteamId(linked)) return linked == account;
        return Read(directory)?.SteamId == account || linked.Length > 0;
    }

    private static SteamSession? LegacySession(string directory)
    {
        if (!StateStorage.Exists(PersonalPath(directory))) return null;
        string account = LegacyAccount(directory);
        var published = Read(directory);
        if (!SteamLinkClient.ValidSteamId(account)) account = published?.SteamId ?? "";
        if (!SteamLinkClient.ValidSteamId(account) || published != null && published.SteamId != account) return null;
        return new SteamSession(account, "") { Personal = true };
    }

    internal static IReadOnlyDictionary<string,long> ModeRevisions(string directory) =>
        StateStorage.ReadRevisions([SessionPath(directory), PersonalPath(directory), ConnectedPath(directory),
            Path.Combine(directory,DataNames[0]), Path.Combine(directory,"steam-sync-operation.json")]);

    internal static void ChangeMode(string directory, SteamSession previous, bool personal, SteamPersonalAccess? replacement,
        IReadOnlyDictionary<string,long> expected, Func<bool> current)
    {
        if (!SteamLinkClient.ValidSteamId(previous.SteamId) || !personal && !SteamLinkClient.ValidToken(previous.Token))
            throw new SteamLinkException("login","Confirme a conta Steam no navegador.");
        var next = new SteamSession(previous.SteamId, previous.Token) { Personal = personal };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(next);
        try
        {
            var writes = new Dictionary<string,string?> {
                [SessionPath(directory)] = JsonSerializer.Serialize(Convert.ToBase64String(
                    ProtectedData.Protect(bytes, Entropy(directory), DataProtectionScope.CurrentUser))),
                [SessionPath(directory) + ".bak"] = null
            };
            if (personal)
            {
                if (replacement == null) throw SteamPersonalAccess.Invalid();
                writes[PersonalPath(directory)] = replacement.Protect(directory);
                writes[PersonalPath(directory) + ".bak"] = null;
                writes[ConnectedPath(directory)] = JsonSerializer.Serialize(previous.SteamId);
            }
            StateStorage.ExecuteTransaction(() =>
            {
                if (!current()) throw new OperationCanceledException();
                var saved = ReadSession(directory);
                if (saved?.SteamId != previous.SteamId || saved.Token != previous.Token)
                    throw new OperationCanceledException();
                StateStorage.WriteBatchIfRevision(writes, expected);
            });
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }
}
