using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private sealed record PendingRetroLink(string Owner, long Generation, long Revision, string Id,
        string ProtectedKey, RetroChallenge Challenge);
    private PendingRetroLink? _pendingRetro;
    private (string Owner, long Generation, long Revision, RetroLocalLink Link)? _retroLocal;
    private static readonly HttpClient RetroHttp = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 8 << 20 };

    private string RetroLocalPath(string owner) => Path.Combine(dataFolder, "users", owner, "retro-local.json");

    private void ResetRetroSession()
    {
        _retroRequest?.Cancel();
        _pendingRetro = null;
        _retroLocal = null;
        _retroCache = null;
        _retroSchedule++;
    }

    private RetroLocalLink? ReadLocalLink(string owner, long generation, long revision)
    {
        var path = RetroLocalPath(owner);
        if (!StateStorage.Exists(path)) return null;
        if (_retroLocal is { } hit && hit.Owner == owner && hit.Generation == generation && hit.Revision == revision)
            return hit.Link;
        var link = JsonSerializer.Deserialize<RetroLocalLink>(StateStorage.ReadAllText(path));
        if (link?.Collection == null || string.IsNullOrWhiteSpace(link.ProtectedKey))
            throw new InvalidDataException("Vínculo local ilegível.");
        link.Collection.Validate();
        _retroLocal = (owner, generation, revision, link);
        return link;
    }

    private static byte[] RetroEntropy(string owner, string id) => Encoding.UTF8.GetBytes($"Doorpi.Retro.v1|{owner}|{id}");

    private static string ProtectRetroKey(string owner, string id, string key)
    {
        var bytes = Encoding.UTF8.GetBytes(key);
        try { return Convert.ToBase64String(ProtectedData.Protect(bytes, RetroEntropy(owner, id), DataProtectionScope.CurrentUser)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static RetroLocalClient LocalClient(string owner, string id, string encrypted)
    {
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(encrypted), RetroEntropy(owner, id), DataProtectionScope.CurrentUser);
        try { return new RetroLocalClient(RetroHttp, Encoding.UTF8.GetString(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private async Task<(RetroCollection? Data, RetroChallenge? Challenge)> LocalRetroAsync(
        string owner, long generation, long revision, RetroLocalLink? link, string op, string username,
        string code, CancellationToken token)
    {
        var path = RetroLocalPath(owner);
        void Check()
        {
            token.ThrowIfCancellationRequested();
            if (!IsCurrentSession(owner, generation) || StateStorage.GetRevision(path) != revision)
                throw new OperationCanceledException();
        }

        Check();
        if (op is "paste" or "start" or "complete")
        {
            if (link != null) throw new RetroException("provider_already_connected");
            var pending = _pendingRetro;
            if (op != "paste" && (pending == null || pending.Owner != owner || pending.Generation != generation ||
                pending.Revision != revision || !RetroClient.ValidCode(code) || pending.Challenge.Code != code))
                throw new RetroException("invalid_state");

            if (op == "complete")
            {
                if (pending!.Challenge.ExpiresAt <= DateTimeOffset.UtcNow) throw new RetroException("invalid_state");
                var client = LocalClient(owner, pending.Id, pending.ProtectedKey);
                var profile = await client.Profile(pending.Id, token);
                Check();
                if (_pendingRetro != pending || profile.ULID != pending.Id || pending.Challenge.ExpiresAt <= DateTimeOffset.UtcNow)
                    throw new RetroException("invalid_state");
                if (profile.Motto?.Trim() != code) throw new RetroException("retro_motto_mismatch");
                link = new(pending.ProtectedKey, new(new(profile.ULID, profile.User, null, null), true, []));
            }
            else
            {
                string id, encrypted, name;
                if (op == "paste")
                {
                    _pendingRetro = null;
                    // Only this explicit button reads the clipboard. Never forward a key to WebView or Social.
                    string key;
                    try { key = System.Windows.Clipboard.GetText().Trim(); }
                    catch (System.Runtime.InteropServices.ExternalException) { throw new RetroException("retro_clipboard"); }
                    if (key.Length != 32 || !key.All(char.IsAsciiLetterOrDigit))
                        throw new RetroException("retro_clipboard");
                    var profile = await new RetroLocalClient(RetroHttp, key).Profile(username, token);
                    Check();
                    id = profile.ULID;
                    encrypted = ProtectRetroKey(owner, id, key);
                    name = profile.User;
                }
                else
                {
                    id = pending!.Id;
                    encrypted = pending.ProtectedKey;
                    name = pending.Challenge.Username;
                }
                var random = Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
                var challenge = new RetroChallenge(name, $"DP-{random[..4]}-{random[4..]}", DateTimeOffset.UtcNow.AddMinutes(10));
                _pendingRetro = new(owner, generation, revision, id, encrypted, challenge);
                return (null, challenge);
            }
        }
        else if (op == "unlink") link = null;
        else if (op is "sync" or "auto" && link != null)
        {
            var client = LocalClient(owner, link.Collection.Connection.Id, link.ProtectedKey);
            var updated = await client.Sync(link.Collection, token);
            Check();
            if (updated.Connection.Id != link.Collection.Connection.Id) throw new InvalidDataException();
            link = link with { Collection = updated.Validate() };
        }
        else throw new RetroException("invalid_state");

        var encoded = link == null ? null : await Task.Run(() => JsonSerializer.Serialize(link), token);
        Check();
        StateStorage.WriteBatchIfRevision(new Dictionary<string, string?> { [path] = encoded, [path + ".bak"] = null },
            new Dictionary<string, long> { [path] = revision });
        _retroLocal = link == null ? null : (owner, generation, StateStorage.GetRevision(path), link);
        if (link == null) _retroSchedule++;
        _pendingRetro = null;
        PublishTrophyChange(owner);
        if (op is "complete" or "unlink") ScheduleCredentialSync(owner, delayMs: 250);
        return (link?.Collection, null);
    }
}
