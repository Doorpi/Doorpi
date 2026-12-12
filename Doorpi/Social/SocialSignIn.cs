using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace Doorpi.Social;

internal sealed record SocialSession(string Access, string Refresh, string Name, DateTimeOffset Expires, string Username = "");

internal static class SocialSignIn
{
    internal static async Task<string> RequestCodeAsync(HttpClient client, Uri api, string email, string password,
        CancellationToken cancellation)
    {
        var session = await LoginAsync(client, api, email, password, cancellation);
        return await StartAsync(client, api, session.Access, cancellation);
    }

    internal static async Task<SocialSession> LoginAsync(HttpClient client, Uri api, string email, string password, CancellationToken cancellation)
    {
        using var login = await client.PostAsJsonAsync(new Uri(api, "v1/auth/login"), new { email, password }, cancellation);
        if ((int)login.StatusCode is 400 or 401)
            throw new SocialApiException((int)login.StatusCode, "invalid_credentials", "E-mail ou senha incorretos.");
        if (!login.IsSuccessStatusCode)
            throw new SocialApiException((int)login.StatusCode, "login_failed", "Não foi possível entrar no Doorpi Social. Tente novamente.");
        return await ReadSession(login, cancellation);
    }

    internal static async Task<SocialSession> RenewAsync(HttpClient client, Uri api, string refresh, CancellationToken cancellation)
    {
        using var result = await client.PostAsJsonAsync(new Uri(api,"v1/auth/refresh"), new {refresh_token = refresh}, cancellation);
        result.EnsureSuccessStatusCode();
        return await ReadSession(result,cancellation);
    }

    private static async Task<SocialSession> ReadSession(HttpResponseMessage message, CancellationToken cancellation)
    {
        using var session = JsonDocument.Parse(await message.Content.ReadAsStringAsync(cancellation));
        string access = ReadString(session.RootElement, "access_token");
        if (string.IsNullOrWhiteSpace(access)) throw new InvalidOperationException("O Social não confirmou a sessão.");

        var root = session.RootElement;
        var name = root.TryGetProperty("user",out var user) ? ReadString(user,"display_name") : "";
        return new(access, ReadString(root,"refresh_token"), name,
            DateTimeOffset.UtcNow.AddSeconds(root.TryGetProperty("expires_in",out var seconds) ? seconds.GetInt32() : 0),
            ReadString(user,"username"));
    }

    internal static async Task<string> ConnectionIdAsync(HttpClient client, Uri api, string access, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get,new Uri(api,"v1/me/connections"));
        request.Headers.Authorization = new("Bearer",access);
        using var result = await client.SendAsync(request,cancellation);
        result.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await result.Content.ReadAsStringAsync(cancellation));
        foreach (var item in doc.RootElement.GetProperty("connections").EnumerateArray())
            if (ReadString(item,"provider") == "doorpi") return ReadString(item,"id");
        return "";
    }

    internal static async Task DisconnectAsync(HttpClient client, Uri api, string access, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete,new Uri(api,"v1/me/connections/doorpi"));
        request.Headers.Authorization = new("Bearer",access);
        using var result = await client.SendAsync(request,cancellation);
        result.EnsureSuccessStatusCode();
    }

    internal static async Task<string> StartAsync(HttpClient client, Uri api, string access, CancellationToken cancellation)
    {
        using var start = new HttpRequestMessage(HttpMethod.Post, new Uri(api, "v1/connections/doorpi/start"));
        start.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        using var response = await client.SendAsync(start, cancellation);
        if (!response.IsSuccessStatusCode)
            throw new SocialApiException((int)response.StatusCode, "link_start_failed", "Não foi possível iniciar o vínculo. Tente novamente.");
        using var link = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellation));
        string code = ReadString(link.RootElement, "code");
        if (!SocialSnapshot.ValidCode(code)) throw new InvalidOperationException("O Social não confirmou o código de vínculo.");
        return code;
    }

    private static string ReadString(JsonElement json, string key) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
}
