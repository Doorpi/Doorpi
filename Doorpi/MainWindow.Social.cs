using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using Doorpi.Social;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private static readonly HttpClient SocialClient = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(20) };

    // A presença de uma URL ou de um vínculo salvo não habilita o serviço em Release.
    private static bool SocialEnabled =>
#if DEBUG
        true;
#else
        false;
#endif

    private static Uri? ResolveSocialApiBase() => !SocialEnabled ? null :
        SocialEndpoint.ResolveBase(Environment.GetEnvironmentVariable("DOORPI_SOCIAL_API_BASE"),
            typeof(MainWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "SocialApiBase")?.Value, development: true);

    private static Uri? ResolveSocialEndpoint() => ResolveSocialApiBase() is { } api
        ? new Uri(api,"v1/connections/doorpi/complete") : null;

    private static Uri? ResolveSocialLinkEndpoint() => ResolveSocialApiBase() is { } api
        ? new Uri(api,"v1/connections/doorpi/link") : null;

    private async Task<string> SendSocialSnapshotAsync(
        Uri endpoint, string owner, long generation, string directory, string profilePath,
        string profileName, string code, CancellationToken token)
    {
        if (!IsCurrentSession(owner, generation)) throw new OperationCanceledException(token);

        return await SocialSnapshot.Send(SocialClient,endpoint,BuildSocialPayload(directory,generation,owner,profileName,code,DateTimeOffset.UtcNow),token);
    }

    private string BuildSocialPayload(string directory,long generation,string owner,string profileName,string code,DateTimeOffset now)
    {
        var library = SocialSnapshot.ProfileGames(LoadGames(), LoadGameHistoryForOwner(owner)).ToList();
        var catalog = ProfileTrophyGames(directory, ReadSteamPresentation(directory, generation));
        var trophies = catalog
            .Where(g => g.Achievements.Count > 0).ToDictionary(g => g.AppId, g => new TrophyCount(
                g.Achievements.Count(a => a.Unlocked), g.Achievements.Count, g.Achievements.All(a => a.Unlocked)));
        // An earned trophy may predate the first full minute, or the shortcut
        // may have been removed. Never invent playtime to carry the unlock.
        var knownApps = library.Select(SocialSnapshot.SteamId).ToHashSet();
        foreach (var game in catalog.Where(g => !knownApps.Contains(g.AppId) &&
                     g.Achievements.Any(a => a.Unlocked)))
            library.Add(new GameModel { Id = "doorpi-app-" + game.AppId, Name = game.Name, LocalSteamAppId = game.AppId });
        return SocialSnapshot.Build(code,owner,profileName,library,trophies,now);
    }

    private void PersistSocialConnection(string profilePath, string owner, long generation, long revision, string display)
    {
        if (!IsCurrentSession(owner, generation)) throw new InvalidOperationException("A sessão mudou antes de salvar o vínculo.");
        StateStorage.ExecuteTransaction(() =>
        {
            long actual = StateStorage.GetRevision(profilePath);
            if (actual != revision) throw new StorageConflictException(profilePath, revision, actual);
            string patch = JsonSerializer.Serialize(new { SocialConnectionName = display });
            StateStorage.UpdateCollectionItem(profilePath, owner, patch, revision);
            StateStorage.UpdateCollectionItem(profilesFile, owner, patch, StateStorage.GetRevision(profilesFile));
        });
    }

    private CancellationTokenSource? _socialSignIn;

    private void PostSocialUi(object payload) =>
        webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(payload));

    private async Task HandleSocialUiAsync(string action, JsonElement message)
    {
        if (!SocialEnabled) return;
        string owner = currentUserId;
        long generation = _themeProfileGeneration;
        if (!IsCurrentSession(owner,generation) || GetStr(message,"profileId") != owner) return;
        if (action == "socialCancel")
        {
            _socialSignIn?.Cancel();
            return;
        }
        string request = GetStr(message,"request");
        var profile = LoadUserProfiles().FirstOrDefault(p => p.Id == owner);
        if (profile == null) return;
        var api = ResolveSocialApiBase();
        if (action == "doorpiSocial")
        {
            int pending = PlayedCatalog(includeImports: true).Count(LegacyCatalog.NeedsImportCheck);
            SocialState? saved = null;
            if (api != null)
            {
                try { saved = ReadSocialState(SocialStatePath(owner),api); }
                catch (Exception ex) when (ex is System.Security.Cryptography.CryptographicException or JsonException or InvalidDataException or FormatException)
                {
                    // A restored profile can belong to another Windows user. Keep the encrypted original until login succeeds.
                }
            }
            bool sessionReady = saved != null;
            PostSocialUi(new { sessionReady, type = "socialStatus", request, configured = api != null,
                name = saved?.Session.Name ?? profile.SocialConnectionName, username = saved?.Session.Username, pending });
            return;
        }
        if (action == "socialReview")
        {
            OpenIgdbReview(PlayedCatalog(includeImports: true).Where(LegacyCatalog.NeedsImportCheck));
            return;
        }
        if (api == null || _socialSignIn != null)
        {
            PostSocialUi(new { type = "socialResult", request, ok = false, error = api == null
                ? "Endereço do Doorpi Social ainda não configurado." : "Aguarde a tentativa de vínculo anterior." });
            return;
        }
        var endpoint = new Uri(api,"v1/connections/doorpi/complete");
        using var operation = new CancellationTokenSource(TimeSpan.FromSeconds(50));
        _socialSignIn = operation;
        string directory = Path.Combine(dataFolder,"users",owner);
        string path = Path.Combine(directory,"user.json");
        string display = "";
        string error = "";
        bool accepted = false;
        try
        {
            long revision = StateStorage.GetRevision(path);
            string code = GetStr(message,"code");
            string statePath = SocialStatePath(owner);
            long stateRevision = StateStorage.GetRevision(statePath);
            SocialSession? session = null;
            if (action == "socialUnlink")
            {
                var state = ReadSocialState(statePath,api);
                if (state == null) throw new InvalidOperationException("Sessão ausente.");
                state = await RenewSocialState(api,statePath,state,owner,generation,operation.Token);
                stateRevision = StateStorage.GetRevision(statePath);
                var remoteId = await SocialSignIn.ConnectionIdAsync(SocialClient,api,state.Session.Access,operation.Token);
                if (remoteId == state.ConnectionId)
                    await SocialSignIn.DisconnectAsync(SocialClient,api,state.Session.Access,operation.Token);
                CommitSocialState(statePath,stateRevision,null,owner,generation,path,revision,"");
                accepted = true;
                return;
            }
            if (action == "socialLogin")
            {
                string email = GetStr(message,"email").Trim();
                string password = GetStr(message,"password");
                if (email.Length is < 1 or > 254 || password.Length is < 1 or > 1024)
                    throw new ArgumentException("Preencha o e-mail e a senha.");
                session = await SocialSignIn.LoginAsync(SocialClient,api,email,password,operation.Token);
                if (string.IsNullOrWhiteSpace(session.Refresh)) throw new InvalidOperationException("Sessão incompleta.");
                code = await SocialSignIn.StartAsync(SocialClient,api,session.Access,operation.Token);
            }
            operation.Token.ThrowIfCancellationRequested();
            if (!IsCurrentSession(owner,generation)) throw new OperationCanceledException();
            var payload = BuildSocialPayload(directory,generation,owner,profile.Name,code,DateTimeOffset.UtcNow);
            var result = await SocialSnapshot.SendWithIdentity(SocialClient,endpoint,payload,operation.Token);
            display = string.IsNullOrWhiteSpace(session?.Name) ? result.Name : session.Name;
            if (session != null && string.IsNullOrEmpty(result.Id)) throw new InvalidDataException("Vínculo sem identidade.");

            accepted = true;
            CommitSocialState(statePath,stateRevision,session == null ? null : new(session,result.Id,SocialDigest(payload)),owner,generation,path,revision,display);
            if (session != null) ScheduleRetroRefresh(owner,generation,false);
        }
        catch (SocialApiException ex) { error = ex.Message; }
        catch (ArgumentException ex) { error = ex.Message; }
        catch (OperationCanceledException) { error = "A conexão foi interrompida. Tente novamente."; }
        catch (HttpRequestException) { error = "O Doorpi Social está indisponível. Confira a conexão e tente novamente."; }
        catch (Exception) { error = accepted ? "O Social recebeu o histórico. O vínculo local pode ser atualizado em um novo envio."
            : "Não foi possível vincular o perfil."; }
        finally
        {
            _socialSignIn = null;
            if (IsCurrentSession(owner,generation))
                PostSocialUi(new { type = "socialResult", request, ok = accepted, name = display, error });
        }
    }
}
