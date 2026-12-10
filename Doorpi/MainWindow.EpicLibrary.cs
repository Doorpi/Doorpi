using System.Diagnostics;
using System.IO;
using System.Windows.Threading;

namespace Doorpi;

public partial class MainWindow
{
    private void StartEpicLibraryMonitor()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        HashSet<string>? applied = null;
        long appliedGeneration = -1;
        bool busy = false;
        timer.Tick += async (_, _) =>
        {
            string owner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            if (busy || !IsCurrentSession(owner, generation) || !File.Exists(EpicInstallations.Inventory)) return;
            // The foreground store monitor handles the active session and its notifications.
            if (_isStoreLauncherSession && IsEpicStoreId(_activeStoreId)) return;
            busy = true;
            try
            {
                var fingerprint = GetEpicFingerprint();
                if (appliedGeneration == generation && fingerprint.SetEquals(applied ?? [])) return;
                var apps = await Task.Run(() => GetEpicGames(includeIcons: false));
                await _cacheLock.WaitAsync();
                bool changed;
                bool catalogChanged;
                try
                {
                    if (!IsCurrentSession(owner, generation) || !File.Exists(EpicInstallations.Inventory) ||
                        !fingerprint.SetEquals(GetEpicFingerprint())) return;
                    var cache = LoadAppCache()!;
                    catalogChanged = ReplaceCachedStoreApps(cache, "Epic", apps);
                    catalogChanged |= RefreshAutoAddSuppressions(cache);
                    if (catalogChanged) SaveAppCache(cache);
                    bool allowAdd = !IsStoreBlockedForCurrentUser("Epic") &&
                        IsStoreAutoAddEnabled(GetStoreAutoAddSettings(), "Epic");
                    changed = ReconcileEpicLibrary(apps, cache, allowAdd);
                }
                finally { _cacheLock.Release(); }
                if (changed)
                {
                    LoadGamesIntoUI();
                    StartStoreArtworkRefresh();
                }
                if (changed || catalogChanged) SendInstalledAppsToUI();
                applied = fingerprint;
                appliedGeneration = generation;
            }
            catch (Exception ex) { Debug.WriteLine("[Epic] Falha na sincronização da biblioteca: " + ex.Message); }
            finally { busy = false; }
        };
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private bool ReconcileEpicLibrary(List<InstalledApp> apps, AppCacheModel cache, bool allowAdd)
    {
        var games = LoadGames();
        var installed = apps.SelectMany(AutoAddKeysForApp).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var removed = games.Where(game =>
            game.LaunchUrl.StartsWith("com.epicgames.launcher://apps/", StringComparison.OrdinalIgnoreCase) &&
            !AutoAddKeysForGame(game).Any(installed.Contains)).ToList();
        foreach (var game in removed) games.Remove(game);
        bool added = allowAdd && AddInstalledPlatformGames(games, apps.Where(app => !IsAutoAddSuppressed(app, cache)));
        if (!added && removed.Count == 0) return false;
        SaveGames(games);
        foreach (var game in removed) DeleteGameImages(game);
        return true;
    }
}
