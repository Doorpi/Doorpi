using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi.Social;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private sealed record SocialState(SocialSession Session,string ConnectionId,string Digest);
    private sealed record SocialEnvelope(string Api,string Ciphertext);
    private CancellationTokenSource? _socialDelay;
    private string _socialScheduledOwner = "";
    private long _socialScheduledGeneration;

    private string SocialStatePath(string owner) => Path.Combine(dataFolder,"users",owner,"social-session.json");

    private static byte[] SocialEntropy(string path, Uri api) =>
        Encoding.UTF8.GetBytes("Doorpi.Social.v1|" + Path.GetFileName(Path.GetDirectoryName(path)) + "|" + api.AbsoluteUri);

    private static SocialState? ReadSocialState(string path, Uri api)
    {
        if (!StateStorage.Exists(path)) return null;
        var envelope = JsonSerializer.Deserialize<SocialEnvelope>(StateStorage.ReadAllText(path))
            ?? throw new InvalidDataException("Sessão Social ilegível.");
        if (envelope.Api != api.AbsoluteUri) return null;
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(envelope.Ciphertext),SocialEntropy(path,api),DataProtectionScope.CurrentUser);
        try { return JsonSerializer.Deserialize<SocialState>(bytes) ?? throw new InvalidDataException("Sessão Social inválida."); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void CommitSocialState(string path,long revision,SocialState? state,string owner,long generation,
        string? profilePath = null,long profileRevision = 0,string display = "")
    {
        if (!IsCurrentSession(owner,generation)) throw new OperationCanceledException();
        var api = ResolveSocialApiBase() ?? throw new InvalidOperationException();
        string? encoded = null;
        if (state != null)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(state);
            try
            {
                var encrypted = ProtectedData.Protect(bytes,SocialEntropy(path,api),DataProtectionScope.CurrentUser);
                encoded = JsonSerializer.Serialize(new SocialEnvelope(api.AbsoluteUri,Convert.ToBase64String(encrypted)));
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        StateStorage.ExecuteTransaction(() => {
            StateStorage.WriteBatchIfRevision(new Dictionary<string,string?>{[path]=encoded},new Dictionary<string,long>{[path]=revision});
            if (state == null || profilePath != null)
            {
                var retro = RetroPath(owner);
                StateStorage.WriteBatch(new Dictionary<string,string?> { [retro] = null, [retro+".bak"] = null });
                _retroCache = null;
            }
            if (profilePath != null) PersistSocialConnection(profilePath,owner,generation,profileRevision,display);
        });
        if (state == null || profilePath != null)
        {
            PublishTrophyChange(owner);
            ScheduleCredentialSync(owner, delayMs: 250);
        }
    }

    private async Task<SocialState> RenewSocialState(Uri api,string path,SocialState state,string owner,long generation,CancellationToken token)
    {
        if (state.Session.Expires > DateTimeOffset.UtcNow.AddMinutes(1)) return state;
        string attemptedRefresh = state.Session.Refresh;
        SocialSession renewed;
        try
        {
            renewed = await SocialSignIn.RenewAsync(SocialClient,api,attemptedRefresh,token);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            // Another machine may have rotated the refresh token and saved the new
            // session to the cloud vault. Pull the latest vault before expiring locally.
            await SyncCredentialVaultAsync(owner, forcePull: true, token);
            if (!IsCurrentSession(owner, generation)) throw new OperationCanceledException(token);
            SocialState? pulled = ReadSocialState(path, api);
            if (pulled == null || string.Equals(pulled.Session.Refresh, attemptedRefresh, StringComparison.Ordinal))
                throw;
            if (pulled.Session.Expires > DateTimeOffset.UtcNow.AddMinutes(1)) return pulled;
            state = pulled;
            renewed = await SocialSignIn.RenewAsync(SocialClient, api, state.Session.Refresh, token);
        }
        if (string.IsNullOrWhiteSpace(renewed.Refresh)) throw new InvalidDataException("Renovação incompleta.");
        var revision = StateStorage.GetRevision(path);
        state = state with {Session = renewed};
        CommitSocialState(path,revision,state,owner,generation);
        // A renewed refresh token rotates: publish the new session to the
        // vault so another machine does not keep a token that no longer works.
        ScheduleCredentialSync(owner, delayMs: 250);
        return state;
    }

    private static string SocialDigest(string payload)
    {
        using var doc = JsonDocument.Parse(payload);
        var root = doc.RootElement;
        var data = root.GetProperty("profile_name").GetRawText() + root.GetProperty("games").GetRawText() + root.GetProperty("pending_games").GetRawText();
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(data)));
    }

    private bool _socialVerifyConnection;

    private void ScheduleSocialSync(string owner,int delayMs = 1800,bool verifyConnection = false)
    {
        if (!SocialEnabled) return;
        long generation = Interlocked.Read(ref _themeProfileGeneration);
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (!IsCurrentSession(owner,generation)) return;
            if (_socialDelay != null && _socialScheduledOwner == owner && _socialScheduledGeneration == generation)
            {
                _socialVerifyConnection |= verifyConnection;
                return;
            }
            _socialDelay?.Cancel();
            _socialVerifyConnection = verifyConnection;
            using var delay = new CancellationTokenSource();
            _socialDelay = delay;
            _socialScheduledOwner = owner;
            _socialScheduledGeneration = generation;
            try
            {
                await Task.Delay(delayMs,delay.Token);
                if (!IsCurrentSession(owner,generation)) return;
                _socialDelay = null;
                bool verify = _socialVerifyConnection;
                if (_socialSignIn != null) { ScheduleSocialSync(owner,5000,verify); return; }
                await SyncSocialHistory(owner,generation,verify);
                if (verify && IsCurrentSession(owner,generation)) ScheduleRetroRefresh(owner,generation,false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("[Social] Sync: " + ex.GetType().Name);
                if (IsCurrentSession(owner,generation)) ScheduleSocialSync(owner,60000);
            }
            finally { if (ReferenceEquals(_socialDelay,delay)) _socialDelay = null; }
        });
    }

    private async Task SyncSocialHistory(string owner,long generation,bool verifyConnection)
    {
        var api = ResolveSocialApiBase();
        if (api == null) return;
        var path = SocialStatePath(owner);
        var revision = StateStorage.GetRevision(path);
        var state = ReadSocialState(path,api);
        if (state == null) return;
        var profile = LoadUserProfiles().FirstOrDefault(p=>p.Id == owner);
        if (profile == null) return;
        string directory = Path.GetDirectoryName(path)!;
        var payload = BuildSocialPayload(directory,generation,owner,profile.Name,"00000000",DateTimeOffset.UtcNow);
        var digest = SocialDigest(payload);
        if (digest == state.Digest && !verifyConnection) return;
        string profilePath = Path.Combine(directory,"user.json");
        long profileRevision = StateStorage.GetRevision(profilePath);
        using var op = new CancellationTokenSource(TimeSpan.FromSeconds(55));
        _socialSignIn = op;
        try
        {
            state = await RenewSocialState(api,path,state,owner,generation,op.Token);
            revision = StateStorage.GetRevision(path);
            var remote = await SocialSignIn.ConnectionIdAsync(SocialClient,api,state.Session.Access,op.Token);
            if (remote != state.ConnectionId)
            {
                CommitSocialState(path,revision,null,owner,generation,profilePath,profileRevision,"");
                return;
            }
            if (digest == state.Digest) return;
            var code = await SocialSignIn.StartAsync(SocialClient,api,state.Session.Access,op.Token);
            if (!IsCurrentSession(owner,generation)) return;
            var actual = System.Text.Json.Nodes.JsonNode.Parse(payload)!;
            actual["code"] = code;
            await SocialSnapshot.Send(SocialClient,new Uri(api,"v1/connections/doorpi/complete"),actual.ToJsonString(),op.Token);
            CommitSocialState(path,revision,state with {Digest=digest},owner,generation);
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized)
        {
            string failedAccess = state.Session.Access;
            string failedRefresh = state.Session.Refresh;
            await SyncCredentialVaultAsync(owner, forcePull: true, op.Token);
            if (!IsCurrentSession(owner, generation)) return;
            SocialState? pulled = ReadSocialState(path, api);
            if (pulled != null &&
                (!string.Equals(pulled.Session.Refresh, failedRefresh, StringComparison.Ordinal) ||
                 !string.Equals(pulled.Session.Access, failedAccess, StringComparison.Ordinal)))
            {
                ScheduleSocialSync(owner, 1200, verifyConnection);
                return;
            }
            CommitSocialState(path, StateStorage.GetRevision(path), null, owner, generation,
                profilePath, StateStorage.GetRevision(profilePath), "");
        }
        catch (OperationCanceledException) when (IsCurrentSession(owner,generation)) { ScheduleSocialSync(owner,60000); }
        finally { _socialSignIn = null; }
    }
}
