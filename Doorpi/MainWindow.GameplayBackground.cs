using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class ActiveGameplayJournal
    {
        public int Version { get; set; } = 1;
        public long Generation { get; set; }
        public string SessionId { get; set; } = "";
        public string UserId { get; set; } = "";
        public string GameId { get; set; } = "";
        public string GameName { get; set; } = "";
        public PlaytimeIdentity? Identity { get; set; }
        public DateTime ConfirmedStartedUtc { get; set; }
        public DateTime LastSnapshotUtc { get; set; }
        public long AccumulatedSeconds { get; set; }
        public long BaseTotalPlaytimeMinutes { get; set; }
    }

    private int _gameplayBackgroundMode;
    private int _gameplayBackgroundGeneration;
    private int _homeUiRefreshPendingAfterGameplay;
    private long _activeGameplayJournalGeneration;
    private TaskCompletionSource<bool>? _gameplayBackgroundResumeSignal;

    private bool IsGameplayBackgroundMode
        => Volatile.Read(ref _gameplayBackgroundMode) == 1;

    private string ActiveGameplayJournalPath
    {
        get
        {
            string directory = !string.IsNullOrWhiteSpace(gamesFile)
                ? Path.GetDirectoryName(gamesFile) ?? dataFolder
                : dataFolder;
            return Path.Combine(directory, "active-gameplay-session.json");
        }
    }

    private void ScheduleGameplayBackgroundMode(int delayMilliseconds = 350)
    {
        int generation = Volatile.Read(ref _gameplayBackgroundGeneration);
        _ = Task.Run(async () =>
        {
            try
            {
                if (delayMilliseconds > 0)
                    await Task.Delay(delayMilliseconds).ConfigureAwait(false);

                await Dispatcher.InvokeAsync(
                    () => EnterGameplayBackgroundModeAsync(generation),
                    DispatcherPriority.Background).Task.Unwrap().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[GameplayBackground] Falha ao suspender interface: " + ex.Message);
            }
        });
    }

    private async Task EnterGameplayBackgroundModeAsync(int generation)
    {
        if (generation != Volatile.Read(ref _gameplayBackgroundGeneration) ||
            !_gameSessionActive ||
            _gameIsMinimized ||
            !_gameIsRunningAndDoorpiHidden ||
            !IsForegroundOwnedByCurrentGame())
        {
            return;
        }

        if (Interlocked.Exchange(ref _gameplayBackgroundMode, 1) == 1)
            return;

        Interlocked.Exchange(
            ref _gameplayBackgroundResumeSignal,
            new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously));

        try
        {
            var core = webView?.CoreWebView2;
            if (core == null)
            {
                Interlocked.Exchange(ref _gameplayBackgroundMode, 0);
                CompleteGameplayBackgroundWaiters();
                return;
            }

            try
            {
                await core.ExecuteScriptAsync(@"
                    (() => {
                        window._doorpiGameplaySuspended = true;
                        window._stopSystemAudio?.();
                        window.stopHomeFeatureTrailer?.({ resumeAudio: false });
                        document.documentElement.classList.add('doorpi-native-gameplay-suspended');
                        let style = document.getElementById('doorpi-native-gameplay-suspend-style');
                        if (!style) {
                            style = document.createElement('style');
                            style.id = 'doorpi-native-gameplay-suspend-style';
                            style.textContent = '.doorpi-native-gameplay-suspended *, .doorpi-native-gameplay-suspended *::before, .doorpi-native-gameplay-suspended *::after { animation-play-state: paused !important; }';
                            document.head.appendChild(style);
                        }
                    })();");
            }
            catch { }

            if (generation != Volatile.Read(ref _gameplayBackgroundGeneration) ||
                !IsGameplayBackgroundMode)
            {
                return;
            }

            if (webView != null)
                webView.Visibility = Visibility.Hidden;
            try
            {
                _mousePollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
                _mouseIdleTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            }
            catch (ObjectDisposedException) { }
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);

            bool suspended = false;
            try { suspended = await core.TrySuspendAsync(); }
            catch (Exception ex) { Debug.WriteLine("[GameplayBackground] WebView suspend: " + ex.Message); }

            if (generation != Volatile.Read(ref _gameplayBackgroundGeneration) ||
                !IsGameplayBackgroundMode)
            {
                try { core.Resume(); } catch { }
                if (webView != null && !IsSteamGridBrowserVisible())
                    webView.Visibility = Visibility.Visible;
                return;
            }

            DoorpiBootDiagnostics.Log(
                "gameplay-background-entered",
                $"game={_activeSessionGameId}; webViewSuspended={suspended}");
        }
        catch
        {
            Interlocked.Exchange(ref _gameplayBackgroundMode, 0);
            CompleteGameplayBackgroundWaiters();
            try { if (webView != null && !IsSteamGridBrowserVisible()) webView.Visibility = Visibility.Visible; } catch { }
            try { _mousePollTimer?.Change(0, 100); } catch { }
            throw;
        }
    }

    private void ResumeGameplayBackgroundMode()
    {
        Interlocked.Increment(ref _gameplayBackgroundGeneration);

        if (!Dispatcher.CheckAccess())
        {
            _ = Dispatcher.BeginInvoke(ResumeGameplayBackgroundMode, DispatcherPriority.Send);
            return;
        }

        bool wasSuspended = Interlocked.Exchange(ref _gameplayBackgroundMode, 0) == 1;
        CompleteGameplayBackgroundWaiters();

        try { webView?.CoreWebView2?.Resume(); } catch { }
        try { if (webView != null && !IsSteamGridBrowserVisible()) webView.Visibility = Visibility.Visible; } catch { }
        try
        {
            GetCursorPos(out _lastKnownCursorPos);
            _mousePollTimer?.Change(0, 100);
        }
        catch (ObjectDisposedException) { }
        try
        {
            _ = webView?.CoreWebView2?.ExecuteScriptAsync(@"
                window._doorpiGameplaySuspended = false;
                document.documentElement.classList.remove('doorpi-native-gameplay-suspended');");
        }
        catch { }

        if (wasSuspended) PublishTrophyChange(currentUserId);
        if (wasSuspended)
            DoorpiBootDiagnostics.Log("gameplay-background-resumed", $"game={_activeSessionGameId}");

        if (Interlocked.Exchange(ref _homeUiRefreshPendingAfterGameplay, 0) == 1)
            SendRuntimeSessionsToUI();
    }

    private void CompleteGameplayBackgroundWaiters()
        => Interlocked.Exchange(ref _gameplayBackgroundResumeSignal, null)?.TrySetResult(true);

    private async Task WaitForGameplayBackgroundEndAsync(CancellationToken cancellationToken)
    {
        while (IsGameplayBackgroundMode)
        {
            TaskCompletionSource<bool>? signal = Volatile.Read(ref _gameplayBackgroundResumeSignal);
            if (signal == null)
            {
                await Task.Yield();
                continue;
            }
            await signal.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    private bool DeferHomeUiRefreshWhileGameplay()
    {
        if (!IsGameplayBackgroundMode) return false;
        Interlocked.Exchange(ref _homeUiRefreshPendingAfterGameplay, 1);
        return true;
    }

    private sealed record PlaytimeIdentity(string Key, string LibraryId, string Target, int AppId, long IgdbId)
    {
        public bool Matches(GameModel game) => Key == game.EvidenceKey && LibraryId == game.Id &&
            Target == game.TargetFingerprint() && (AppId == 0 || Social.SocialSnapshot.SteamId(game) == AppId) &&
            (IgdbId == 0 || IgdbId == game.IgdbId);
    }

    private static long SessionElapsed(GameWindowSession session) => Math.Max(session.LastCheckpointElapsedSeconds,
        (long)Stopwatch.GetElapsedTime(session.PlaytimeStartTicks).TotalSeconds);

    private void ConfirmActiveSessionClock()
    {
        string gameId;
        string owner = currentUserId;
        long generation = _themeProfileGeneration;
        lock (_sessionPlaytimeLock)
        {
            GameWindowSession session = EnsureGameSession();
            if (session.StartedUtc != DateTime.MinValue ||
                string.IsNullOrWhiteSpace(session.ActiveGameId))
            {
                return;
            }

            gameId = session.ActiveGameId;
        }

        GameModel? game;
        try
        {
            game = LoadGames().SingleOrDefault(g => string.Equals(g.LaunchUrl, gameId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(g.Path, gameId, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or JsonException)
        {
            Debug.WriteLine("[Playtime] Não foi possível identificar uma entrada única para a sessão.");
            return;
        }
        if (!IsCurrentSession(owner, generation)) return;
        lock (_sessionPlaytimeLock)
        {
            GameWindowSession session = EnsureGameSession();
            if (session.StartedUtc != DateTime.MinValue ||
                !string.Equals(session.ActiveGameId, gameId, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            session.StartedUtc = DateTime.UtcNow;
            session.PlaytimeStartTicks = Stopwatch.GetTimestamp();
            session.PlaytimeOwner = owner;
            session.PlaytimeGeneration = generation;
            session.InitialPlaytimeMinutes = Math.Max(0, game?.TotalPlaytimeMinutes ?? 0);
            session.PlaytimeIdentity = game == null ? null : new(game.EvidenceKey, game.Id,
                game.TargetFingerprint(), Social.SocialSnapshot.SteamId(game), game.IgdbId);
            session.LastCheckpointElapsedMinutes = 0;
            session.LastCheckpointElapsedSeconds = 0;
            session.PlaytimeSessionId = Guid.NewGuid().ToString("N");
            _trophySessionOwner=currentUserId;
            _trophySessionGeneration=_themeProfileGeneration;
            _recentTrophyUntil=default;
            _localSession = Interlocked.Exchange(ref _awaitingTrophyClock,null) is {} prepared && prepared.Owner == currentUserId &&
                prepared.Generation == _themeProfileGeneration && prepared.Identifier == gameId
                ? prepared.Session : new Doorpi.Steam.LocalTrophySession(session.StartedUtc);

            _playtimeCheckpointTimer ??= new System.Threading.Timer(
                _ => QueueActiveSessionCheckpoint(),
                null,
                Timeout.InfiniteTimeSpan,
                Timeout.InfiniteTimeSpan);
            _playtimeCheckpointTimer.Change(PlaytimeCheckpointInterval, PlaytimeCheckpointInterval);
        }

        PersistActiveSessionJournal();
    }

    private void PersistActiveSessionJournal()
    {
        ActiveGameplayJournal? journal;
        lock (_sessionPlaytimeLock)
        {
            GameWindowSession? session = _gameSession;
            if (session == null ||
                session.StartedUtc == DateTime.MinValue ||
                string.IsNullOrWhiteSpace(session.ActiveGameId) ||
                string.IsNullOrWhiteSpace(session.PlaytimeSessionId))
            {
                return;
            }

            if (session.PlaytimeOwner != currentUserId || session.PlaytimeGeneration != _themeProfileGeneration) return;
            long elapsedSeconds = SessionElapsed(session);
            session.LastCheckpointElapsedSeconds = elapsedSeconds;
            session.LastCheckpointElapsedMinutes = (int)Math.Min(int.MaxValue, elapsedSeconds / 60);

            journal = new ActiveGameplayJournal
            {
                Generation = Interlocked.Increment(ref _activeGameplayJournalGeneration),
                SessionId = session.PlaytimeSessionId,
                UserId = session.PlaytimeOwner,
                Identity = session.PlaytimeIdentity,
                GameId = session.ActiveGameId,
                GameName = session.ActiveGameName,
                ConfirmedStartedUtc = session.StartedUtc,
                LastSnapshotUtc = DateTime.UtcNow,
                AccumulatedSeconds = elapsedSeconds,
                BaseTotalPlaytimeMinutes = Math.Max(0, session.InitialPlaytimeMinutes)
            };
        }

        try
        {
            DurableFileStore.WriteAllText(
                ActiveGameplayJournalPath,
                JsonSerializer.Serialize(journal, IndentedJsonOptions),
                keepBackup: true);
        }
        catch (Exception ex)
        {
            DoorpiBootDiagnostics.Log(
                "playtime-journal-write-failed",
                $"game={journal.GameId}; elapsedSeconds={journal.AccumulatedSeconds}; error={ex.Message}");
        }
    }

    private void FinalizeActiveSessionPlaytime()
    {
        string gameId;
        string gameName;
        long initialPlaytime;
        PlaytimeIdentity? identity;
        string sessionId;
        int elapsedMinutes;
        long updatedTotalPlaytimeMinutes = 0;
        int updatedLastSessionMinutes = 0;

        lock (_sessionPlaytimeLock)
        {
            GameWindowSession? session = _gameSession;
            if (session == null ||
                session.StartedUtc == DateTime.MinValue ||
                string.IsNullOrWhiteSpace(session.ActiveGameId))
            {
                StopPlaytimeCheckpointTimer();
                return;
            }

            if (session.PlaytimeOwner != currentUserId || session.PlaytimeGeneration != _themeProfileGeneration) return;
            long elapsedSeconds = SessionElapsed(session);
            identity = session.PlaytimeIdentity;
            sessionId = session.PlaytimeSessionId;
            gameId = session.ActiveGameId;
            gameName = session.ActiveGameName;
            initialPlaytime = Math.Max(0, session.InitialPlaytimeMinutes);
            elapsedMinutes = (int)Math.Min(int.MaxValue, elapsedSeconds / 60);
        }

        // Preserve the latest durable point before touching the larger library files.
        PersistActiveSessionJournal();

        bool committed = false;
        try
        {
            committed = elapsedMinutes < 1;
            if (elapsedMinutes >= 1)
            {
                var games = LoadGames();
                var game = games.FirstOrDefault(candidate =>
                    string.Equals(candidate.LaunchUrl, gameId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.Path, gameId, StringComparison.OrdinalIgnoreCase));

                if (game != null && identity?.Matches(game) == true)
                {
                    long desiredTotal = SaturatingAddPlaytimeMinutes(initialPlaytime, elapsedMinutes);
                    game.TotalPlaytimeMinutes = Math.Max(game.TotalPlaytimeMinutes, desiredTotal);
                    game.LastSessionMinutes = elapsedMinutes;
                    game.LastPlayed = DateTime.Now;
                    SaveGames(games);
                    updatedTotalPlaytimeMinutes = game.TotalPlaytimeMinutes;
                    updatedLastSessionMinutes = game.LastSessionMinutes;
                }
                else if (!string.IsNullOrWhiteSpace(gameName))
                {
                    CommitRecoveredOrDeletedSession(
                        identity, sessionId,
                        gameName,
                        initialPlaytime,
                        elapsedMinutes,
                        DateTime.Now);
                }

                committed = true;
                Debug.WriteLine($"[Session] {gameName}: finalizado {elapsedMinutes}min");
            }
        }
        catch (Exception ex)
        {
            DoorpiBootDiagnostics.Log(
                "playtime-finalize-failed",
                $"game={gameId}; elapsedMinutes={elapsedMinutes}; error={ex.Message}");
        }

        if (!committed) return;

        // RetroAchievements é uma fonte externa. Consultar assim que a sessão
        // terminar, inclusive quando ela foi curta demais para alterar as horas.
        ScheduleRetroRefresh(currentUserId, _themeProfileGeneration, true);

        // Horas jogadas precisam chegar ao Social sem depender de outro evento
        // (trocar de perfil, abrir configurações etc.). O snapshot é debounced
        // e o digest evita reenvios quando nada mudou.
        if (updatedTotalPlaytimeMinutes > 0)
            ScheduleSocialSync(currentUserId);

        DeleteActiveGameplayJournal();
        lock (_sessionPlaytimeLock)
        {
            StopPlaytimeCheckpointTimer();
            if (_gameSession != null)
            {
                _gameSession.StartedUtc = DateTime.MinValue;
                _gameSession.ActiveGameId = "";
                _gameSession.ActiveGameName = "";
                _gameSession.InitialPlaytimeMinutes = -1;
                _gameSession.LastCheckpointElapsedMinutes = 0;
                _gameSession.LastCheckpointElapsedSeconds = 0;
                _gameSession.PlaytimeSessionId = "";
            }
        }

        if (!IsGameplayBackgroundMode)
        {
            // Fechar uma sessão atualiza apenas o card do jogo. Reenviar a biblioteca
            // inteira reordena o carrossel pelo LastPlayed e pode desfocar o card em
            // que a pessoa já está navegando após voltar do jogo.
            try
            {
                if (updatedTotalPlaytimeMinutes > 0)
                {
                    string updatedGameId = gameId;
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        if (webView?.CoreWebView2 == null) return;
                        webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "gameUpdated",
                            gameId = updatedGameId,
                            game = new
                            {
                                totalPlaytimeMinutes = updatedTotalPlaytimeMinutes,
                                lastSessionMinutes = updatedLastSessionMinutes
                            }
                        }));
                    });
                }
            }
            catch { }
        }
        else
        {
            Interlocked.Exchange(ref _homeUiRefreshPendingAfterGameplay, 1);
        }
    }

    private void RecoverInterruptedGameplaySession()
    {
        string path = ActiveGameplayJournalPath;
        ActiveGameplayJournal? journal = null;
        bool recoveredFromBackup = false;

        if (!TryDeserializeJsonFile(path, options: null, out journal))
        {
            recoveredFromBackup = TryDeserializeJsonFile(
                path + ".bak",
                options: null,
                out journal);
        }

        if (journal == null ||
            journal.Version != 1 ||
            string.IsNullOrWhiteSpace(journal.GameId) ||
            (!string.IsNullOrWhiteSpace(journal.UserId) &&
             !string.Equals(journal.UserId, currentUserId, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        int elapsedMinutes = (int)Math.Min(int.MaxValue, Math.Max(0, journal.AccumulatedSeconds) / 60);
        try
        {
            if (elapsedMinutes >= 1)
            {
                var games = LoadGames();
                var game = games.FirstOrDefault(candidate =>
                    string.Equals(candidate.LaunchUrl, journal.GameId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.Path, journal.GameId, StringComparison.OrdinalIgnoreCase));
                if (game != null && (journal.Identity?.Matches(game) ??
                    (game.Name == journal.GameName && game.TotalPlaytimeMinutes == journal.BaseTotalPlaytimeMinutes)))
                {
                    long desiredTotal = SaturatingAddPlaytimeMinutes(
                        Math.Max(0, journal.BaseTotalPlaytimeMinutes),
                        elapsedMinutes);
                    game.TotalPlaytimeMinutes = Math.Max(game.TotalPlaytimeMinutes, desiredTotal);
                    game.LastSessionMinutes = elapsedMinutes;
                    game.LastPlayed = journal.LastSnapshotUtc.ToLocalTime();
                    SaveGames(games);
                }
                else if (!string.IsNullOrWhiteSpace(journal.GameName))
                {
                    CommitRecoveredOrDeletedSession(
                        journal.Identity, journal.SessionId,
                        journal.GameName,
                        Math.Max(0, journal.BaseTotalPlaytimeMinutes),
                        elapsedMinutes,
                        journal.LastSnapshotUtc.ToLocalTime());
                }
            }

            DeleteActiveGameplayJournal();
            DoorpiBootDiagnostics.Log(
                "playtime-journal-recovered",
                $"game={journal.GameId}; elapsedMinutes={elapsedMinutes}; backup={recoveredFromBackup}");
        }
        catch (Exception ex)
        {
            DoorpiBootDiagnostics.Log(
                "playtime-journal-recovery-failed",
                $"game={journal.GameId}; error={ex.Message}");
        }
    }

    private void CommitRecoveredOrDeletedSession(
        PlaytimeIdentity? identity, string sessionId,
        string gameName,
        long initialPlaytime,
        int elapsedMinutes,
        DateTime lastPlayed)
    {
        var history = LoadGameHistory();
        string key = identity?.Key ?? "session-" + sessionId;
        var entry = history.FirstOrDefault(item =>
            (item.StatisticsKey.Length > 0 ? item.StatisticsKey : item.LibraryGameKey) == key &&
            (identity == null || item.SteamAppId == identity.AppId && item.IgdbId == identity.IgdbId));
        if (entry == null)
        {
            entry = new GameHistoryEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                StatisticsKey = key,
                SteamAppId = identity?.AppId ?? 0, IgdbId = identity?.IgdbId ?? 0,
                Name = gameName,
                FirstPlayed = lastPlayed
            };
            history.Add(entry);
        }

        long desiredTotal = SaturatingAddPlaytimeMinutes(initialPlaytime, elapsedMinutes);
        entry.TotalPlaytimeMinutes = Math.Max(entry.TotalPlaytimeMinutes, desiredTotal);
        entry.LastSessionMinutes = elapsedMinutes;
        entry.LastPlayed = lastPlayed;
        SaveGameHistory(history);
    }

    private void DeleteActiveGameplayJournal()
    {
        string path = ActiveGameplayJournalPath;
        foreach (string candidate in new[] { path, path + ".bak" })
        {
            try { if (File.Exists(candidate)) File.Delete(candidate); }
            catch { }
        }
    }
}
