using System.Diagnostics;
using System.IO;
using System.Windows;
using Doorpi.Storage;
using Doorpi.Steam;

namespace Doorpi;

public partial class MainWindow
{
    private SaveSessionJob? _saveJob;
    private string? _saveGameKey;
    private bool _finishingSaves;
    private bool _profileCloseRequested;

    private ProfileGameSaves SaveStore => new(dataFolder);
    private string SaveKey(GameModel game) => SaveStore.Resolve(ProfileGameSaves.Key(
        (!string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.LaunchUrl : game.Path).ToUpperInvariant()));
    private Task ShowSaveStatus(string key, string detail = "") => webView?.CoreWebView2?.ExecuteScriptAsync(
        "window.showProfileSaveStatus?.(..." + System.Text.Json.JsonSerializer.Serialize(new[] { key, detail }) + ")") ?? Task.CompletedTask;
    private readonly Dictionary<string,TaskCompletionSource<string>> _savePrompts = new();
    private bool _configuringGameSaves;
    private sealed record SaveChoice(string key, string? note = null, bool danger = false, string? stamp = null);

    private async Task<string> PromptForSave(string titleKey, string bodyKey, string? name, string? folder,
        string? detail, params SaveChoice[] choices)
    {
        var browser = webView?.CoreWebView2;
        if (browser == null) return "";
        string ticket = Guid.NewGuid().ToString("N");
        var result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _savePrompts.Add(ticket,result);
        try
        {
            string payload = System.Text.Json.JsonSerializer.Serialize(new { ticket, titleKey, bodyKey, name, folder, detail, choices });
            var shown = await browser.ExecuteScriptAsync("typeof window.renderProfileSavePanel === 'function' && (window.renderProfileSavePanel(" + payload + "), true)");
            return shown == "true" ? await result.Task : "";
        }
        finally { _savePrompts.Remove(ticket); }
    }
    private async Task ShowProfileGameSavePanel(string id, GameModel game, string profile)
    {
        var introPath = Path.Combine(dataFolder, "users", ProfileSync.GoogleOAuthClient.SafeProfileId(profile), "save-intro.json");
        var config = SaveStore.Get(SaveKey(game));
        var payload = new { id, profile, intro = config == null && !StateStorage.Exists(introPath),
            name = game.Name, folder = config?.Folder, owner = config?.Owner == profile };
        if (webView?.CoreWebView2 is { } browser)
            await browser.ExecuteScriptAsync("window.renderProfileSavePanel?.(" + System.Text.Json.JsonSerializer.Serialize(payload) + ")");
    }

    private async Task ConfigureGameSaves(string identifier, string requestedProfile, bool reset = false)
    {
        if (_configuringGameSaves || string.IsNullOrEmpty(requestedProfile) || currentUserId != requestedProfile) return;
        _configuringGameSaves = true;
        var owner = currentUserId;
        var generation = _themeProfileGeneration;
        GameModel? game = null;
        try
        {
            game = LoadGames().FirstOrDefault(g => g.Id == identifier || g.Path == identifier || g.LaunchUrl == identifier);
            if (game == null) return;
            string key = SaveKey(game);
            string userPath = Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(owner),"user.json");
            long revision = StateStorage.GetRevision(userPath);
            void CheckSession()
            {
                if (currentUserId != owner || generation != _themeProfileGeneration || revision != StateStorage.GetRevision(userPath)
                    || _gameSessionActive || _saveJob != null)
                    throw new IOException("Encerre a sessão e confirme o perfil antes de configurar.");
            }
            CheckSession();
            var store = SaveStore;
            var existing = store.Get(key);
            if (existing != null)
            {
                if (reset)
                {
                    if (await PromptForSave("saveReset","saveResetBody",game.Name,null,null,new("navBack"),new("saveReset", danger:true)) == "1")
                    {
                        CheckSession();
                        store.ResetProfile(key,owner);
                    }
                    return;
                }
                if (existing.Owner != owner) throw new IOException("Somente quem configurou pode desativar os saves por perfil.");
                if (await PromptForSave("profileSavesDisableTitle", "profileSavesDisableBody", game.Name, null, null,
                    new("profileSavesKeep"), new("profileSavesDisable", danger: true)) == "1")
                {
                    CheckSession();
                    store.Disable(key,owner);
                }
                return;
            }
            var folder = await ShowDoorpiFileBrowserAsync(game.Name, true,
                source:"profileSaves");
            if (string.IsNullOrEmpty(folder)) return;
            CheckSession();
            var registered = store.ByFolder(folder);
            if (registered.Value != null)
            {
                string destination = string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.Path : game.LaunchUrl;
                string detail = $"Cadastro existente: {registered.Value.Target ?? registered.Value.Name ?? registered.Key}\nEste cartão: {destination}";
                if (await PromptForSave("saveLink","saveLinkBody",game.Name,folder,detail,new("navBack"),new("saveLinkConfirm")) == "1")
                {
                    CheckSession();
                    store.Link(registered.Key,key);
                }
                return;
            }
            var import = Directory.EnumerateFileSystemEntries(folder).Any()
                ? await PromptForSave("profileSavesImportTitle", "profileSavesImportBody", game.Name, folder, null,
                    new("profileSavesUseNow", "profileSavesUseNowNote"), new("profileSavesUseLater", "profileSavesUseLaterNote"), new("navBack"))
                : "1";
            if (import != "0" && import != "1") return;
            CheckSession();
            int app = LocalSteamCatalog.Identify(game);
            if (app > 0 && LocalTrophySession.Sources(app).Any(path => Path.GetFullPath(path).StartsWith(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
                throw new IOException("Esta pasta também contém a fonte de troféus. Selecione a subpasta de progresso.");
            store.Configure(key,owner,folder,game.Path,importNow:import == "0",name:game.Name,target:string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.Path : game.LaunchUrl);
        }
        catch (Exception ex)
        {
            if (currentUserId == owner && generation == _themeProfileGeneration)
                await PromptForSave("profileSavesErrorTitle", "profileSavesErrorBody", game?.Name, null, ex.Message, new SaveChoice("navBack"));
        }
        finally
        {
            _configuringGameSaves = false;
            if (game != null && currentUserId == owner && generation == _themeProfileGeneration)
                await ShowProfileGameSavePanel(identifier, game, owner);
        }
    }

    private async Task<SaveSessionJob?> PrepareProfileSaveLaunch(GameModel game)
    {
        if (_saveJob != null) throw new IOException("A sessão anterior ainda está salvando.");
        var store = SaveStore;
        var key = SaveKey(game);
        var config = store.Get(key);
        if (config == null) return null;
        var job = new SaveSessionJob(key);
        try
        {
            if (config.Session != null && config.Session.Phase != "active") store.Finish(key);
            var profile = currentUserId;
            var generation = _themeProfileGeneration;
            var userPath = Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(profile),"user.json");
            var revision = StateStorage.GetRevision(userPath);
            try { store.Begin(key,profile); }
            catch (ProfileGameSaves.Conflict conflict)
            {
                if (profile != conflict.Profile) throw new IOException("Abra o jogo no perfil que deixou o último save nesta pasta para escolher a versão.");
                await ShowSaveStatus("");
                var choice = await PromptForSave("saveConflictTitle","saveConflictBody",game.Name,config.Folder,
                    null,
                    new("navBack"),new("saveKeepLocal"),new("saveKeepBackup", stamp: conflict.SavedAt?.ToLocalTime().ToString("g") ?? "—"));
                if (choice is not ("1" or "2") || profile != currentUserId || generation != _themeProfileGeneration ||
                    revision != StateStorage.GetRevision(userPath)) throw new OperationCanceledException();
                store.Begin(key,profile,conflict,keepLocal:choice == "1");
            }
            _saveGameKey = key;
            _saveJob = job;
            return job;
        }
        catch { job.Dispose(); throw; }
    }

    private async void RecoverProfileGameSaves()
    {
        try
        {
            var store = SaveStore;
            foreach (var key in store.Interrupted())
            {
                if (key == _saveGameKey) continue;
                using var recovery = new SaveSessionJob(key);
                if (_gameSessionActive || store.Get(key)?.Session?.Phase == "active") continue;
                store.Finish(key);
            }
        }
        catch (Exception ex) { await PromptForSave("profileSavesRecoveryTitle", "profileSavesRecoveryBody", null, null, ex.Message, new SaveChoice("profileSavesContinue")); }
    }

    private async Task FinishProfileSaveSession()
    {
        var job = _saveJob;
        var key = _saveGameKey;
        if (job == null || key == null || _finishingSaves) return;
        _finishingSaves = true;
        try
        {
            job.ObserveChildren(SnapshotParentProcessIds());
            DoorpiBootDiagnostics.Log("save-session-closing",job.DescribeSession());
            while (!job.Empty)
            {
                if (_profileCloseRequested || !job.GameplayAlive) job.Seal(true);
                if (job.Empty) break;
                await Task.Delay(100);
                job.ObserveChildren(SnapshotParentProcessIds());
            }
            var store = SaveStore;
            DoorpiBootDiagnostics.Log("save-backup-start",job.DescribeSession());
            await ShowSaveStatus("profileSavesSaving");
            await Task.Run(() => store.Finish(key));
        }
        catch (Exception ex) { await PromptForSave("profileSavesRecoveryTitle", "profileSavesRecoveryBody", null, null, ex.Message, new SaveChoice("profileSavesContinue")); }
        finally
        {
            try { await ShowSaveStatus(""); } catch { }
            if (_profileCloseRequested)
                webView?.CoreWebView2?.PostWebMessageAsString(System.Text.Json.JsonSerializer.Serialize(new { type = "gameCloseCompletedFromDoorpi" }));
            _profileCloseRequested = false;
            job.Dispose();
            _saveJob = null;
            _saveGameKey = null;
            _finishingSaves = false;
        }
    }
}
