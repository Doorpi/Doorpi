using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Doorpi.Social;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private string RetroPath(string owner) => Path.Combine(dataFolder,"users",owner,"retro-achievements.json");
    private (string Owner, long Generation, long Rev, RetroCache Data)? _retroCache;
    private CancellationTokenSource? _retroRequest;
    private string? _retroRequestId;
    private long _retroSchedule;

    private RetroCache? ReadRetroCache(string owner, long generation, Uri api, SocialState state)
    {
        var path = RetroPath(owner);
        if (!StateStorage.Exists(path)) return null;
        var revision = StateStorage.GetRevision(path);
        if (_retroCache is { } hit && hit.Owner == owner && hit.Generation == generation && hit.Rev == revision
            && hit.Data.Api == api.AbsoluteUri && hit.Data.SocialId == state.ConnectionId) return hit.Data;
        var data = JsonSerializer.Deserialize<RetroCache>(StateStorage.ReadAllText(path))
            ?? throw new InvalidDataException("Cache RetroAchievements inválido.");
        if (data.SocialId != state.ConnectionId || data.Api != api.AbsoluteUri) return null;
        data.Collection.Validate();
        _retroCache = (owner,generation,revision,data);
        return data;
    }

    private IReadOnlyList<RetroGame> RetroGames()
    {
        var owner = currentUserId;
        if (string.IsNullOrEmpty(owner)) return [];
        try
        {
            var localPath = RetroLocalPath(owner);
            if (StateStorage.Exists(localPath))
                return ReadLocalLink(owner, _themeProfileGeneration, StateStorage.GetRevision(localPath))?.Collection.Games ?? [];
            if (ResolveSocialApiBase() is not { } api) return [];
            if (!StateStorage.Exists(RetroPath(owner)) || ReadSocialState(SocialStatePath(owner),api) is not { } state) return [];
            return ReadRetroCache(owner,_themeProfileGeneration,api,state)?.Collection.Games ?? [];
        }
        catch (Exception e)
        {
            Debug.WriteLine("[RetroAchievements] Cache indisponível: " + e.GetType().Name);
            return [];
        }
    }

    private void ScheduleRetroRefresh(string owner, long generation, bool sync, int poll = 0)
    {
        if (poll > 32) return;
        _ = Dispatcher.InvokeAsync(async () =>
        {
            if (!IsCurrentSession(owner,generation)) return;
            if (StateStorage.Exists(RetroLocalPath(owner)) ? !sync : !SocialEnabled) return;
            var ticket = ++_retroSchedule;
            await Task.Delay(poll > 0 ? Math.Min(10000, 2000 + poll * 500) : 3500);
            if (ticket != _retroSchedule || !IsCurrentSession(owner,generation)) return;
            if (_retroRequest != null || _socialSignIn != null)
            {
                ScheduleRetroRefresh(owner,generation,sync,poll + 1);
                return;
            }
            await RunRetroAsync(owner,generation,"",sync ? "auto" : "status","","",poll);
        });
    }

    private async Task HandleRetroAccountAsync(JsonElement message)
    {
        string owner = currentUserId;
        long generation = _themeProfileGeneration;
        if (!IsCurrentSession(owner,generation) || GetStr(message,"profileId") != owner) return;
        string request = GetStr(message,"request"), op = GetStr(message,"op"), code = GetStr(message,"code");
        if (string.IsNullOrEmpty(request)) return;
        if (op == "cancel")
        {
            if (_retroRequestId == request) _retroRequest?.Cancel();
            _pendingRetro = null;
            return;
        }
        if (op is "copy" or "browser")
        {
            try
            {
                if (op == "browser")
                    Process.Start(new ProcessStartInfo("https://retroachievements.org/controlpanel.php") { UseShellExecute = true });
                else if (RetroClient.ValidCode(code)) System.Windows.Clipboard.SetText(code);
                else return;
                PostSocialUi(new { type = "retroAction", profileId = owner, request, op, ok = true });
            }
            catch (Exception) { PostSocialUi(new { type = "retroAction", profileId = owner, request, op, ok = false }); }
            return;
        }
        if (op is "status" or "paste" or "start" or "complete" or "sync" or "unlink")
            await RunRetroAsync(owner,generation,request,op,GetStr(message,"username").Trim(),code,0);
    }

    private async Task RunRetroAsync(string owner, long generation, string request, string op, string username, string code, int poll)
    {
        bool interactive = request.Length > 0;
        RetroCollection? collection = null;
        RetroChallenge? challenge = null;
        string error = "";
        bool committed = false, local = false;
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = cts.Token;
        try
        {
            var localPath = RetroLocalPath(owner);
            var localRevision = StateStorage.GetRevision(localPath);
            local = StateStorage.Exists(localPath) || op == "paste" || (op is "start" or "complete" && _pendingRetro != null);
            RetroLocalLink? link = null;
            if (local)
            {
                link = ReadLocalLink(owner, generation, localRevision);
                collection = link?.Collection;
                if (op == "status") return;
            }
            if (_retroRequest != null || (!local && _socialSignIn != null)) throw new RetroException("busy");
            _retroRequest = cts;
            _retroRequestId = request;
            if (local)
            {
                (collection, challenge) = await LocalRetroAsync(owner, generation, localRevision, link, op, username, code, token);
                committed = op is "sync" or "auto" or "complete" or "unlink";
                if (collection?.Syncing == true) ScheduleRetroRefresh(owner, generation, true);
                return;
            }
            var api = ResolveSocialApiBase() ?? throw new RetroException("unconfigured");
            var path = SocialStatePath(owner);
            var state = ReadSocialState(path,api) ?? throw new RetroException("login");
            string cachePath = RetroPath(owner);
            long revision = StateStorage.GetRevision(cachePath);
            try { collection = ReadRetroCache(owner,generation,api,state)?.Collection; }
            catch (Exception e) when (e is InvalidDataException or JsonException)
            {
                // Preserve unreadable data until a valid, authoritative response replaces it.
                Debug.WriteLine("[RetroAchievements] Cache incompatível.");
            }
            if (op == "auto" && collection == null) return;

            _socialSignIn = cts;
            try { state = await RenewSocialState(api,path,state,owner,generation,token); }
            finally { _socialSignIn = null; }
            long sessionRevision = StateStorage.GetRevision(path);
            void CheckSession()
            {
                token.ThrowIfCancellationRequested();
                if (!IsCurrentSession(owner,generation) || StateStorage.GetRevision(path) != sessionRevision ||
                    StateStorage.GetRevision(cachePath) != revision) throw new OperationCanceledException();
            }
            CheckSession();
            if (await SocialSignIn.ConnectionIdAsync(SocialClient,api,state.Session.Access,token) != state.ConnectionId)
            {
                CheckSession();
                CommitSocialState(path,sessionRevision,null,owner,generation);
                collection = null;
                throw new RetroException("login");
            }
            CheckSession();
            var client = new RetroClient(SocialClient,api,state.Session.Access);
            if (op == "start")
            {
                if (username.Length is 0 or > 64) throw new RetroException("retro_invalid_username");
                challenge = await client.Start(username,token);
                CheckSession();
                return;
            }
            if (op == "complete") await client.Complete(code,token);
            else if (op == "unlink") await client.Disconnect(token);
            else if (op is "sync" or "auto")
            {
                try { await client.Sync(token); }
                catch (RetroException e) when (e.Code == "connection_not_found") { }
            }
            CheckSession();
            var remote = op == "unlink" ? null : await client.Games(token);
            CheckSession();
            if (remote != null || StateStorage.Exists(cachePath))
            {
                var cache = remote == null ? null : new RetroCache(state.ConnectionId,api.AbsoluteUri,remote);
                var encoded = cache == null ? null : await Task.Run(() => JsonSerializer.Serialize(cache),token);
                CheckSession();
                StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [cachePath]=encoded, [cachePath+".bak"]=null },
                    new Dictionary<string,long> { [path]=sessionRevision, [cachePath]=revision });
                _retroCache = cache == null ? null : (owner,generation,StateStorage.GetRevision(cachePath),cache);
                PublishTrophyChange(owner);
            }
            collection = remote;
            committed = true;
            if (remote?.Syncing == true) ScheduleRetroRefresh(owner,generation,false,poll + 1);
        }
        catch (RetroException ex) { error = ex.Code; }
        catch (System.Security.Cryptography.CryptographicException) when (local) { error = "retro_invalid_key"; }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized) { error = "login"; }
        catch (OperationCanceledException) { error = "interrupted"; }
        catch (Exception e)
        {
            Debug.WriteLine("[RetroAchievements] " + e.GetType().Name);
            error = "retro_unavailable";
        }
        finally
        {
            if (ReferenceEquals(_retroRequest,cts)) { _retroRequest = null; _retroRequestId = null; }
            if (IsCurrentSession(owner,generation) && (interactive || committed || local && error.Length > 0))
            {
                var account = collection?.Connection;
                PostSocialUi(new {
                    type = "retroResult", profileId = owner, request, op, error, local,
                    username = challenge?.Username ?? account?.DisplayName ?? "", code = challenge?.Code,
                    expires = challenge?.ExpiresAt.ToUnixTimeMilliseconds(), linked = account != null,
                    syncing = collection?.Syncing == true && (!local || error == "" && (committed || _retroRequest != null)),
                    lastSync = account?.LastSyncedAt, issue = account?.LastSyncError,
                    games = collection?.Games.Length ?? 0, unlocked = collection?.Games.Sum(g => g.Unlocked) ?? 0,
                    platinum = collection?.Games.Count(g => g.Total > 0 && g.Unlocked == g.Total) ?? 0
                });
            }
        }
    }
}
