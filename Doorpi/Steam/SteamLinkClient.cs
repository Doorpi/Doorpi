using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Doorpi.Steam;

internal sealed class SteamLinkException(string code, string message) : InvalidOperationException(message)
{
    public string Code { get; } = code;
}

internal sealed class SteamSession(string steamId, string token)
{
    public string SteamId { get; } = steamId;
    public string Token { get; } = token;
    // Null is an installation that predates the mode selector.
    public bool? Personal { get; set; }
}

internal sealed class SteamLinkClient(HttpClient http)
{
    internal const string Origin = "https://doorpi-steam.dev-vicentini.workers.dev";
    private sealed record StartResult(string Id, string Url);
    internal sealed class Attempt(string id, string verifier, Uri url)
    {
        internal string Id { get; } = id;
        internal string Verifier { get; } = verifier;
        internal Uri Url { get; } = url;
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal static bool ValidToken(string? token) =>
        token is { Length: 43 } && Regex.IsMatch(token, @"\A[A-Za-z0-9_-]{43}\z");

    internal static bool ValidSteamId(string? id) => id?.Length == 17 && id.All(char.IsAsciiDigit) &&
        ulong.TryParse(id, out ulong n) && n is > 76561197960265728 and <= 76561202255233023;

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.Gone)
            throw new SteamLinkException("expired", "O prazo para entrar expirou. Inicie a conexão novamente.");
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new SteamLinkException("login", "A Steam não confirmou o acesso. Entre novamente.");
        if (response.StatusCode != HttpStatusCode.OK)
            throw new SteamLinkException("unavailable", "O serviço Steam está indisponível. Tente novamente mais tarde.");
    }

    public async Task<Attempt> StartAsync(CancellationToken token)
    {
        string verifier = Base64Url(RandomNumberGenerator.GetBytes(32));
        string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        using var response = await http.PostAsJsonAsync(Origin + "/v1/link/start", new { challenge }, token).ConfigureAwait(false);
        EnsureSuccess(response);
        var start = await response.Content.ReadFromJsonAsync<StartResult>(token).ConfigureAwait(false);
        if (start == null || !ValidToken(start.Id) || start.Url != Origin + "/v1/link/open?id=" + start.Id)
            throw new InvalidDataException("Endereço de autorização Steam inválido.");
        return new Attempt(start.Id, verifier, new Uri(start.Url));
    }

    public async Task<SteamSession?> PollAsync(Attempt attempt, CancellationToken token)
    {
        using var response = await http.PostAsJsonAsync(Origin + "/v1/link/poll",
            new { id = attempt.Id, verifier = attempt.Verifier }, token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.Accepted) return null;
        EnsureSuccess(response);
        var result = await response.Content.ReadFromJsonAsync<SteamSession>(token).ConfigureAwait(false);
        if (result == null || !ValidSteamId(result.SteamId) || !ValidToken(result.Token))
            throw new InvalidDataException("Resposta de autorização Steam inválida.");
        return result;
    }

    public async Task DisconnectAsync(SteamSession session, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Origin + "/v1/disconnect");
        request.Headers.Authorization = new("Bearer", session.Token);
        using var response = await http.SendAsync(request, token).ConfigureAwait(false);
        if (response.StatusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.Gone))
            response.EnsureSuccessStatusCode();
    }
}
