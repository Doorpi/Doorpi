using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace Doorpi;

internal sealed class AchievementSoundPlayback
{
    private MediaPlayer? _player;
    private DispatcherTimer? _openTimeout;
    private int _volume;

    internal bool IsActive => _player != null;

    internal void Play(string bundledPath, string? customPath, int volume)
    {
        Stop();
        _volume = volume;
        if (_volume <= 0) return;
        if (customPath != null && File.Exists(customPath)) Open(customPath, bundledPath);
        else Open(bundledPath, null);
    }

    internal void SetVolume(int volume)
    {
        _volume = volume;
        if (_player != null) _player.Volume = _volume / 100.0;
    }

    private void Open(string path, string? fallback)
    {
        var player = new MediaPlayer { Volume = _volume / 100.0 };
        _player = player;
        string source = fallback != null ? "custom" : Path.GetFileNameWithoutExtension(path);

        void Fail(string reason, Exception? error = null)
        {
            if (_player != player) return;
            DoorpiBootDiagnostics.Log("achievement-audio-failed", $"{source} {reason} {error?.GetType().Name}");
            Stop();
            if (fallback != null && _volume > 0) Open(fallback, null);
        }

        player.MediaOpened += (_, _) =>
        {
            if (_player != player) return;
            _openTimeout?.Stop();
            _openTimeout = null;
            if (!player.HasAudio) { Fail("no-audio"); return; }
            try { player.Play(); }
            catch (Exception ex) { Fail("play", ex); }
        };
        player.MediaEnded += (_, _) => { if (_player == player) Stop(); };
        player.MediaFailed += (_, e) => Fail("media-failed", e.ErrorException);

        if (!File.Exists(path)) { Fail("missing"); return; }
        _openTimeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _openTimeout.Tick += (_, _) => Fail("open-timeout");
        _openTimeout.Start();
        try { player.Open(new Uri(path, UriKind.Absolute)); }
        catch (Exception ex) { Fail("open", ex); }
    }

    internal void Stop()
    {
        _openTimeout?.Stop();
        _openTimeout = null;
        var player = _player;
        _player = null;
        player?.Close();
    }
}
