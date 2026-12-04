using System.IO;
using System.Text.Json;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private IntroPreferenceStore IntroPreferences => new(dataFolder, IntroDataFolder);
    private (string File, TaskCompletionSource<bool> Reply)? _introProbe;
    private bool _introImporting;

    private string IntroChoiceScript()
    {
        try
        {
            var choice = IntroPreferences.Read();
            return "if(location.origin==='https://app.local' && window===top) window.__doorpiIntroChoice=" +
                JsonSerializer.Serialize(new { id = choice.Id, file = choice.File }) + ";";
        }
        catch (Exception ex)
        {
            DoorpiBootDiagnostics.Log("intro-preference-unavailable", ex.GetType().Name);
            return ""; // The bundled presentation remains available without overwriting user state.
        }
    }

    private async Task<bool> TryHandleIntroSettingsAsync(string action, JsonElement root)
    {
        if (action == "introVideoProbeResult")
        {
            if (_introProbe is { } probe && probe.File == GetStr(root, "file"))
                probe.Reply.TrySetResult(root.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True);
            return true;
        }
        if (action == "previewAchievementSound") { PlayAchievementSound(false); return true; }
        if (action is not ("requestIntroSettings" or "saveIntroSettings" or "importIntroVideo" or "importAchievementSound" or "resetAchievementSound")) return false;
        string requestId = GetStr(root, "requestId");
        var store = IntroPreferences;
        object? selection = null;
        string? error = null;
        try
        {
            var choice = store.Read();
            if (action != "requestIntroSettings" && (!long.TryParse(GetStr(root, "revision"), out var revision)
                || revision != choice.Revision)) throw new InvalidDataException("A introdução mudou. Escolha novamente.");
            if (action == "saveIntroSettings") store.Save(choice with { Id = GetStr(root, "id") });
            if (action == "resetAchievementSound")
            {
                store.Save(choice with { SoundFile = null, SoundName = null });
                if (choice.SoundFile != null) DeleteUnusedMedia(Path.Combine(store.SoundFolder, choice.SoundFile));
            }
            if (action is "importIntroVideo" or "importAchievementSound")
            {
                if (_introImporting) throw new InvalidDataException("Uma importação já está em andamento.");
                _introImporting = true;
                try { await ImportPersonalizationMediaAsync(store, choice, action == "importAchievementSound"); }
                finally { _introImporting = false; }
            }
        }
        catch (InvalidDataException ex) { error = ex.Message; }
        catch (StorageConflictException) { error = "A introdução mudou durante a importação. Tente novamente."; }
        catch (Exception ex)
        {
            DoorpiBootDiagnostics.Log("intro-settings-failed", ex.GetType().Name);
            error = "Não foi possível carregar ou salvar a personalização.";
        }
        try
        {
            var saved = store.Read();
            selection = new { id = saved.Id, name = saved.Name, file = saved.File, hasVideo = saved.File != null, soundName = saved.SoundName,
                revision = saved.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        }
        catch { error ??= "Não foi possível ler a configuração de introdução."; }
        PostIntroMessage(new { type = "introSettingsState", requestId, selection, error });
        return true;
    }

    private void PostIntroMessage(object payload) =>
        webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(payload));

    private async Task ImportPersonalizationMediaAsync(IntroPreferenceStore store, IntroChoice choice, bool sound)
    {
        var source = await ShowDoorpiFileBrowserAsync(sound ? "Escolher som de conquista" : "Escolher vídeo de introdução", false,
            sound ? "Áudio|*.mp3;*.wav;*.m4a;*.aac;*.wma" : "Vídeos (*.mp4;*.webm)|*.mp4;*.webm", sound ? "achievementSound" : "introVideo");
        if (string.IsNullOrEmpty(source)) return;
        string extension = Path.GetExtension(source).ToLowerInvariant();
        string file = Guid.NewGuid().ToString("N") + extension;
        if (!(sound ? IntroPreferenceStore.IsSoundFile(file) : IntroPreferenceStore.IsVideoFile(file)))
            throw new InvalidDataException("Escolha um dos formatos exibidos no seletor de arquivos.");
        string folder = sound ? store.SoundFolder : store.VideoFolder;
        Directory.CreateDirectory(folder);
        string destination = Path.Combine(folder, file);
        bool committed = false;
        try
        {
            // A unique, unreferenced asset can be validated while the previous choice remains playable.
            using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true))
            using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
                await input.CopyToAsync(output);
            if (sound)
            {
                await VerifyAchievementAudioAsync(destination);
                store.Save(choice with { SoundFile = file, SoundName = Path.GetFileName(source) });
            }
            else
            {
                var reply = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                _introProbe = (file, reply);
                PostIntroMessage(new { type = "probeIntroVideo", file });
                if (!await reply.Task.WaitAsync(TimeSpan.FromSeconds(20)))
                    throw new InvalidDataException("O Doorpi não conseguiu reproduzir este vídeo. Verifique o arquivo e o codec.");
                store.Save(choice with { Id = "custom", File = file, Name = Path.GetFileName(source) });
            }
            committed = true;
        }
        finally
        {
            _introProbe = null;
            string? obsolete = committed ? (sound ? choice.SoundFile : choice.File) : file;
            if (obsolete != null) DeleteUnusedMedia(Path.Combine(folder, obsolete));
        }
    }
    private static void DeleteUnusedMedia(string path)
    {
        try { System.IO.File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static async Task VerifyAchievementAudioAsync(string path)
    {
        var player = new System.Windows.Media.MediaPlayer { IsMuted = true };
        var opened = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaOpened += (_, _) => opened.TrySetResult(player.HasAudio);
        player.MediaFailed += (_, _) => opened.TrySetResult(false);
        try
        {
            player.Open(new Uri(path));
            if (!await opened.Task.WaitAsync(TimeSpan.FromSeconds(15)))
                throw new InvalidDataException("O Windows não conseguiu reproduzir o áudio escolhido.");
        }
        finally { player.Close(); }
    }
}
