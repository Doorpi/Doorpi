using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Xml.Linq;

namespace Doorpi
{
    public partial class MainWindow
    {
        private string? _activeStoreId;
        private bool _isStoreLauncherSession;
        private bool _storePausedByDoorpi;
        private string? _storeLauncherExe;
        private string _storeSessionKind = "";
        private Process? _storeLauncherProcess;
        private CancellationTokenSource? _storeLauncherWatcherCts;
        private Thread? _storeControllerThread;
        private Thread? _storeShortcutThread;
        private int _storeControllerThreadSessionId;
        private int _storeShortcutThreadSessionId;
        private int _storeSessionId;
        private bool _storeGamepadDisabled;
        private bool _storeMouseModeRequested;
        private bool _storeMouseModeActive;
        private bool _storeMouseModeInitialized;
        private bool _storeMouseInputTemporarilyDisabled;
        private long _storeMouseModeShortcutSuppressUntilTicks;
        private StoreMinimizeState _storeMinimizeState = StoreMinimizeState.Opening;
        private bool _steamAccountSelectionControlsActive;
        private bool _steamAccountSelectionStoreSessionActive;
        private bool _steamAccountSelectionWindowGuardActive;
        private bool _storeLauncherWindowSeen;
        private bool _storeTrayCloseInProgress;
        private bool _storeTransitionOverlayActive;
        private long _epicTrayGraceUntilUtcTicks;
        private long _epicTrayRestoreUntilUtcTicks;
        private IntPtr _epicLastMainWindow;
        private long _storeMinimizeAllowedAfterUtcTicks;
        private long _storePendingChildClosedGraceUntilUtcTicks;
        private HashSet<string> _libraryKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _storeKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<string> _storeKeysProcessedDuringSession = new(StringComparer.OrdinalIgnoreCase);
        private HashSet<int> _storeProcessSnapshot = new();
        private HashSet<int> _storeProcessGroupIds = new();
        private HashSet<int> _storeAttachedProcessIds = new();
        private HashSet<IntPtr> _storeAttachedWindowHandles = new();
        private HashSet<int> _storePendingChildProcessIds = new();
        private HashSet<IntPtr> _storePendingChildWindowHandles = new();
        private HashSet<IntPtr> _storeWindowSnapshot = new();
        private string _storeProcessGroupRootDirectory = "";
        private string _storeProcessGroupExeName = "";
        private CancellationTokenSource? _storeLibraryMonitorCts;
        private CancellationTokenSource? _storeChildGameDetectorCts;
        private readonly HashSet<string> _gogDiagnosticLogSeen = new(StringComparer.OrdinalIgnoreCase);
        private bool _storeChildGameActive;
        private string _storeChildGameStoreId = "";
        private string _storeChildGameId = "";
        private bool _gogBackInputPendingOnStoreResume;
        private long _storeChildDetectionSuppressUntilUtcTicks;
        private readonly object _storeLibraryMonitorLock = new();
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, byte> _storeArtworkWorkers = new();
        private string storesFile = "";
        private IntPtr _xboxStoreWindowHandle = IntPtr.Zero;
        private int _xboxStoreWindowProcessId;
        private IntPtr _xboxPendingWindowHandle = IntPtr.Zero;
        private int _xboxPendingWindowProcessId;
        private int _xboxPendingWindowSamples;
        private long _xboxPendingWindowFirstSeenTicks;
        private long _xboxWindowResolutionStartedTicks;
        private long _xboxLastWindowCandidateSeenTicks;
        private int _xboxRestoreRequestId;
        private readonly object _xboxWindowResolutionLock = new();

        private enum StoreMinimizeState
        {
            Opening,
            StoreValid,
            StorePendingChild,
            StoreChildGameValid,
            StoreBlockedUnknown,
            StoreReturningToValid
        }

        private static readonly Dictionary<string, bool> DefaultStoreAutoAdd = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Steam"] = true,
            ["Epic"] = true,
            ["GOG"] = true,
            ["Riot"] = true,
            ["Xbox"] = true,
        };

        private static readonly Dictionary<string, string> StoreDownloadUrls = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Steam"] = "https://store.steampowered.com/about/",
            ["Epic"] = "https://store.epicgames.com/download",
            ["GOG"] = "https://www.gog.com/galaxy",
            ["Riot"] = "https://2xko.riotgames.com/pc-download",
            ["Xbox"] = "https://www.xbox.com/apps/xbox-app-for-pc"
        };

        private static readonly string[] XboxDeniedPackagePrefixes =
        {
            "Windows."
        };

        private static readonly string[] XboxDeniedPackageFragments =
        {
            "RawImage", ".File.", ".Input.", ".Widget", ".Photos", ".Store", ".Edge",
            ".WebView", ".DesktopAppInstaller", ".SecHealth", ".ScreenSketch", ".GetHelp",
            ".GamingOverlay", ".XboxIdentity", ".GamingApp", ".Zune", ".Bing", ".YourPhone",
            ".VCLibs", ".NET.", ".UI.", ".Services.", ".Language.", ".Accounts.", ".HEIF",
            ".Webp", ".MPEG", ".Paint", ".Calculator", ".Camera", ".Sound", ".Terminal",
            ".PowerAutomate", ".Teams", ".Office", ".OneDrive", ".Outlook", ".Skype",
            ".Copilot", ".CrossDevice", ".StartExperiences", ".Shell", ".LockApp",
            ".CredDialog", ".BioEnrollment", ".AsyncText", ".ECApp", ".Alarms", ".Maps",
            ".Weather", ".News", ".Solitaire", ".Clipchamp", ".ToDo", ".Whiteboard",
            "NVIDIA", "ControlPanel", "Client.CBS", "WebExperience", "HDRCalibration",
            "WindowsAppRuntime", "WinAppRuntime", "AppRuntime", "Runtime.Main",
            "StorePurchaseApp", "DesktopAppInstaller", "PeopleExperienceHost"
        };

        private static bool IsStoreMouseModeDisabledByDefault(string storeId)
            => string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase);

        private static bool IsStoreMouseModeEnabledByDefault(string storeId)
            => !IsStoreMouseModeDisabledByDefault(storeId);

        private bool IsActiveXboxStoreSession()
            => _isStoreLauncherSession &&
               string.Equals(_activeStoreId, "Xbox", StringComparison.OrdinalIgnoreCase);

        private static bool IsXboxMainUiProcessName(string processName)
            => string.Equals(processName, "xboxpcapp", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(processName, "xboxpcappft", StringComparison.OrdinalIgnoreCase);

        private static bool IsXboxRuntimeProcessName(string processName)
            => IsXboxMainUiProcessName(processName) ||
               string.Equals(processName, "xboxgamebarwidgets", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(processName, "xboxpctray", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(processName, "xboxappservices", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(processName, "gamingservicesui", StringComparison.OrdinalIgnoreCase);

        private static bool IsWindowForegroundOrContainsForeground(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            IntPtr foreground = GetForegroundWindow();
            return foreground == hwnd ||
                   (foreground != IntPtr.Zero && IsChild(hwnd, foreground));
        }

        private void FocusDoorpiForXboxStoreReturn(bool hasBlockingSession, bool shouldMuteDoorpiAudio)
        {
            try
            {
                webView?.Focus();
                System.Windows.Input.Keyboard.Focus(webView);
                webView?.CoreWebView2?.ExecuteScriptAsync(
                    "window.isDoorpiFocused = true; window.isMediaAppActive = false; window.isStoreSessionActive = false; window._doorpiGameInputSuppressedUntil = 0;");
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "windowFocused",
                    appAlive = shouldMuteDoorpiAudio,
                    hasBlockingSession,
                    hasLiveExternalSession = shouldMuteDoorpiAudio,
                    shouldMuteDoorpiAudio
                }));
            }
            catch { }
        }

        private sealed class StoreDefinition
        {
            public string Id { get; init; } = "";
            public string Name { get; init; } = "";
            public string WebUrl { get; init; } = "";
            public string SourceKey { get; init; } = "";
        }

        private static readonly StoreDefinition[] StoreCatalog =
        {
            new() { Id = "Steam", Name = "Steam", WebUrl = "https://store.steampowered.com", SourceKey = "Steam" },
            new() { Id = "Epic", Name = "Epic Games", WebUrl = "https://store.epicgames.com", SourceKey = "Epic" },
            new() { Id = "GOG", Name = "GOG", WebUrl = "https://www.gog.com", SourceKey = "GOG" },
            new() { Id = "Riot", Name = "Riot Games", WebUrl = "https://www.riotgames.com", SourceKey = "Riot" },
            new() { Id = "Xbox", Name = "Xbox", WebUrl = "https://www.xbox.com", SourceKey = "Xbox" },
        };

        private Dictionary<string, bool> GetStoreAutoAddSettings()
        {
            var merged = new Dictionary<string, bool>(DefaultStoreAutoAdd, StringComparer.OrdinalIgnoreCase);
            var profile = LoadUserProfile();
            if (profile.StoreAutoAdd == null) return merged;
            foreach (var kv in profile.StoreAutoAdd)
                merged[kv.Key] = kv.Value;
            return merged;
        }

        private void SaveStoreAutoAddSetting(string storeKey, bool enabled)
        {
            var profile = LoadUserProfile();
            profile.StoreAutoAdd ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            profile.StoreAutoAdd[storeKey] = enabled;
            SaveUserProfile(profile);
        }

        private void SendStoreAutoAddSettingsToUI()
        {
            var settings = GetStoreAutoAddSettings();

            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "storeAutoAddSettings", storeAutoAdd = settings })));
        }

        private static bool IsStoreAutoAddEnabled(Dictionary<string, bool> settings, string source)
        {
            return settings.TryGetValue(source, out bool on) && on;
        }

        private sealed class StoreRefreshResult
        {
            public List<InstalledApp> NewApps { get; init; } = new();
            public List<GameModel> RemovedGames { get; init; } = new();
        }

        private static string AppIdentityKey(InstalledApp app)
        {
            if (!string.IsNullOrEmpty(app.LaunchUrl)) return app.LaunchUrl;
            if (!string.IsNullOrEmpty(app.Path)) return NormalizeAutoAddKey(app.Path);
            return app.Name;
        }

        private HashSet<string> BuildLibraryKeySet()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in LoadGames())
            {
                foreach (var key in AutoAddKeysForGame(g))
                    keys.Add(key);
            }
            return keys;
        }

        private List<InstalledApp> CollectAllCachedPlatformApps(AppCacheModel cache)
        {
            return cache.SteamApps
                .Concat(cache.EpicApps)
                .Concat(cache.GogApps)
                .Concat(cache.RiotApps)
                .Concat(cache.XboxApps)
                .ToList();
        }

        private List<InstalledApp> FindNewAppsComparedToSnapshot(AppCacheModel cache, HashSet<string> snapshot)
        {
            if (RefreshAutoAddSuppressions(cache)) SaveAppCache(cache);

            var libraryNow = BuildLibraryKeySet();
            var found = new List<InstalledApp>();
            foreach (var app in CollectAllCachedPlatformApps(cache))
            {
                if (!IsAutoAddEligiblePlatformGame(app)) continue;

                string key = AppIdentityKey(app);
                if (string.IsNullOrWhiteSpace(key) || snapshot.Contains(key) || libraryNow.Contains(key)) continue;
                var appKeys = AutoAddKeysForApp(app).ToList();
                if (appKeys.Any(k => snapshot.Contains(k) || libraryNow.Contains(k))) continue;
                if (IsAutoAddSuppressed(app, cache)) continue;
                found.Add(app);
            }
            return found
                .GroupBy(a => AppIdentityKey(a), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        private static string StoreSourceKey(string storeId)
            => StoreCatalog.FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase))?.SourceKey ?? storeId;

        private List<InstalledApp> GetInstalledAppsForStore(string storeId, bool includeIcons = false)
        {
            List<InstalledApp> apps = storeId switch
            {
                "Steam" => GetSteamGames(includeIcons),
                "Epic" => GetEpicGames(includeIcons),
                "GOG" => GetGOGGames(includeIcons),
                "Riot" => GetRiotGames(),
                "Xbox" => GetXboxGames(includeIcons),
                _ => new List<InstalledApp>()
            };

            string source = StoreSourceKey(storeId);
            foreach (var app in apps) app.Source = source;
            return apps;
        }

        private HashSet<string> BuildStoreAppKeySet(string storeId)
            => GetInstalledAppsForStore(storeId, includeIcons: false)
                .SelectMany(AutoAddKeysForApp)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

        private HashSet<string> GetStoreFingerprintForStore(string storeId)
        {
            return storeId switch
            {
                "Steam" => GetSteamFingerprint(),
                "Epic" => GetEpicFingerprint(),
                "GOG" => GetGogFingerprint(),
                "Riot" => GetRiotFingerprint(),
                "Xbox" => GetXboxFingerprint(),
                _ => new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            };
        }

        private static List<InstalledApp> GetCachedAppsForStore(AppCacheModel cache, string storeId)
        {
            return storeId switch
            {
                "Steam" => cache.SteamApps,
                "Epic" => cache.EpicApps,
                "GOG" => cache.GogApps,
                "Riot" => cache.RiotApps,
                "Xbox" => cache.XboxApps,
                _ => new List<InstalledApp>()
            };
        }

        private List<GameModel> RemoveDoorpiGamesMissingFromStore(
            string storeId,
            List<InstalledApp> previousApps,
            List<InstalledApp> currentApps)
        {
            var previousKeys = previousApps
                .SelectMany(AutoAddKeysForApp)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var currentKeys = currentApps
                .SelectMany(AutoAddKeysForApp)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var missingKeys = previousKeys
                .Where(k => !currentKeys.Contains(k))
                .ToList();

            missingKeys = missingKeys
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (missingKeys.Count == 0) return new List<GameModel>();
            var missingSet = missingKeys.ToHashSet(StringComparer.OrdinalIgnoreCase);

            var games = LoadGames();
            var removed = games
                .Where(g => AutoAddKeysForGame(g).Any(missingSet.Contains))
                .ToList();

            if (removed.Count == 0) return removed;

            foreach (var game in removed)
            {
                DeleteGameImages(game);
                games.Remove(game);
            }

            SaveGames(games);

            lock (_storeLibraryMonitorLock)
            {
                foreach (var game in removed)
                {
                    var key = AutoAddKeyForGame(game);
                    _storeKeysProcessedDuringSession.Remove(key);
                }
            }

            Debug.WriteLine($"[Store] {storeId}: {removed.Count} jogo(s) removido(s) do Doorpi porque sumiram da loja.");
            return removed;
        }

        private static bool InstalledAppListChanged(List<InstalledApp> current, List<InstalledApp> next)
        {
            var currentKeys = current
                .Select(a => $"{AppIdentityKey(a)}|{a.Name}")
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToList();
            var nextKeys = next
                .Select(a => $"{AppIdentityKey(a)}|{a.Name}")
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return currentKeys.Count != nextKeys.Count || !currentKeys.SequenceEqual(nextKeys, StringComparer.OrdinalIgnoreCase);
        }

        private bool ReplaceCachedStoreApps(AppCacheModel cache, string storeId, List<InstalledApp> apps)
        {
            var fingerprint = GetStoreFingerprintForStore(storeId);
            bool changed = false;

            void ReplaceIfChanged(List<InstalledApp> target, HashSet<string> targetFingerprint, Action<List<InstalledApp>> setApps, Action<HashSet<string>> setFingerprint)
            {
                if (InstalledAppListChanged(target, apps))
                {
                    setApps(apps);
                    changed = true;
                }
                if (!fingerprint.SetEquals(targetFingerprint))
                {
                    setFingerprint(fingerprint);
                    changed = true;
                }
            }

            switch (storeId)
            {
                case "Steam": ReplaceIfChanged(cache.SteamApps, cache.SteamFingerprint, v => cache.SteamApps = v, v => cache.SteamFingerprint = v); break;
                case "Epic": ReplaceIfChanged(cache.EpicApps, cache.EpicFingerprint, v => cache.EpicApps = v, v => cache.EpicFingerprint = v); break;
                case "GOG": ReplaceIfChanged(cache.GogApps, cache.GogFingerprint, v => cache.GogApps = v, v => cache.GogFingerprint = v); break;
                case "Riot": ReplaceIfChanged(cache.RiotApps, cache.RiotFingerprint, v => cache.RiotApps = v, v => cache.RiotFingerprint = v); break;
                case "Xbox":
                    ReplaceIfChanged(cache.XboxApps, cache.XboxFingerprint, v => cache.XboxApps = v, v => cache.XboxFingerprint = v);
                    if (cache.XboxFilterVersion < 2)
                    {
                        cache.XboxFilterVersion = 2;
                        changed = true;
                    }
                    break;
            }

            return changed;
        }

        private async Task<StoreRefreshResult> RefreshStoreAppsAndFindChangesAsync(
            string storeId,
            HashSet<string> storeSnapshot,
            CancellationToken cancellationToken)
        {
            string owner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            await _cacheLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var apps = GetInstalledAppsForStore(storeId, includeIcons: false);
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsCurrentSession(owner, generation)) throw new OperationCanceledException();

                if (IsEpicStoreId(storeId))
                {
                    // A game removed and reinstalled during this session is a new install again.
                    var installed = apps.SelectMany(AutoAddKeysForApp).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    storeSnapshot.IntersectWith(installed);
                    lock (_storeLibraryMonitorLock)
                        _storeKeysProcessedDuringSession.IntersectWith(installed);
                }
                var cache = LoadAppCache() ?? new AppCacheModel();
                var previousApps = GetCachedAppsForStore(cache, storeId).ToList();
                bool cacheChanged = ReplaceCachedStoreApps(cache, storeId, apps);
                bool suppressionsChanged = RefreshAutoAddSuppressions(cache);
                if (cacheChanged || suppressionsChanged)
                {
                    SaveAppCache(cache);
                    _lastCacheBuilt = DateTime.Now;
                }

                var removedGames = RemoveDoorpiGamesMissingFromStore(storeId, previousApps, apps);
                var libraryNow = BuildLibraryKeySet();
                var found = new List<InstalledApp>();
                foreach (var app in apps)
                {
                    if (!IsAutoAddEligiblePlatformGame(app)) continue;

                    string key = AppIdentityKey(app);
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    var appKeys = AutoAddKeysForApp(app).ToList();
                    if (appKeys.Any(k => storeSnapshot.Contains(k) || libraryNow.Contains(k))) continue;
                    if (IsAutoAddSuppressed(app, cache)) continue;

                    lock (_storeLibraryMonitorLock)
                    {
                        if (_storeKeysProcessedDuringSession.Contains(key)) continue;
                        _storeKeysProcessedDuringSession.Add(key);
                    }

                    found.Add(app);
                }

                return new StoreRefreshResult
                {
                    NewApps = found
                        .GroupBy(a => AppIdentityKey(a), StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.First())
                        .ToList(),
                    RemovedGames = removedGames
                };
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private async Task ProcessNewStoreAppsAsync(string storeId, HashSet<string> storeSnapshot, CancellationToken cancellationToken)
        {
            string owner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            var result = await RefreshStoreAppsAndFindChangesAsync(
                storeId,
                storeSnapshot,
                cancellationToken).ConfigureAwait(false);

            if (!IsCurrentSession(owner, generation) || cancellationToken.IsCancellationRequested) return;
            var newApps = result.NewApps;
            newApps = newApps
                .Where(IsAutoAddEligiblePlatformGame)
                .Where(a => !IsStoreBlockedForCurrentUser(a.Source))
                .ToList();
            if (newApps.Count == 0 && result.RemovedGames.Count == 0) return;

            var settings = GetStoreAutoAddSettings();
            var toAutoAdd = newApps.Where(a => IsStoreAutoAddEnabled(settings, a.Source)).ToList();
            if (toAutoAdd.Count > 0) ShowPreparingGameSkeletons(toAutoAdd.Count);
            bool autoAdded = toAutoAdd.Count > 0 && UpsertAutoAddedPlatformGames(toAutoAdd);
            if (toAutoAdd.Count > 0) StartStoreArtworkRefresh();
            if (autoAdded) Dispatcher.Invoke(() => LoadGamesIntoUI());

            var payloadGames = newApps.Select(a => new
            {
                a.Name,
                a.LaunchUrl,
                a.Path,
                a.Source,
                a.IconBase64,
                autoAdded = IsStoreAutoAddEnabled(settings, a.Source)
            }).ToList();

            if (result.RemovedGames.Count > 0) Dispatcher.Invoke(() => LoadGamesIntoUI());
            SendInstalledAppsToUI();
            if (newApps.Count > 0)
            {
                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "newGamesDetected",
                        games = payloadGames
                    })));
            }

            if (result.RemovedGames.Count > 0)
            {
                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "gamesRemoved",
                        games = result.RemovedGames.Select(g => new
                        {
                            g.Name,
                            g.LaunchUrl,
                            g.Path
                        }).ToList()
                    })));
            }
        }

        private void StartStoreArtworkRefresh()
        {
            string owner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            if (!_storeArtworkWorkers.TryAdd(generation, 0)) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    await CacheSteamCdnImagesForExistingGamesAsync(owner, generation).ConfigureAwait(false);
                    await EnrichPendingPlatformArtworkAsync(owner, generation).ConfigureAwait(false);
                    if (IsCurrentSession(owner, generation)) SendInstalledAppsToUI();
                }
                catch (Exception ex) { Debug.WriteLine("[Store] Artwork em segundo plano: " + ex.Message); }
                finally { _storeArtworkWorkers.TryRemove(generation, out _); }
            });
        }

        private void ShowPreparingGameSkeletons(int count)
        {
            if (count <= 0) return;
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "bootstrapStarted", count })));
        }

        private void ClearPreparingGameSkeletons()
        {
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "clearLoadingCards", tab = "games" })));
        }

        private void StartStoreLibraryMonitor(string storeId)
        {
            StopStoreLibraryMonitor();
            var cts = new CancellationTokenSource();
            _storeLibraryMonitorCts = cts;
            var snapshot = new HashSet<string>(_storeKeysBeforeStore, StringComparer.OrdinalIgnoreCase);

            _ = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(12), cts.Token).ConfigureAwait(false);
                        try
                        {
                            await ProcessNewStoreAppsAsync(storeId, snapshot, cts.Token).ConfigureAwait(false);
                        }
                        catch (Exception ex) when (IsEpicStoreId(storeId) &&
                            ex is IOException or InvalidDataException or JsonException)
                        {
                            Debug.WriteLine("[Epic] Nova tentativa de leitura do inventário no próximo ciclo: " + ex.Message);
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Debug.WriteLine("[Store] Monitor leve: " + ex.Message); }
            });
        }

        private void StartStoreChildGameDetector(string storeId)
        {
            StopStoreChildGameDetector();
            var cts = new CancellationTokenSource();
            _storeChildGameDetectorCts = cts;

            _ = Task.Run(async () =>
            {
                try
                {
                    while (!cts.IsCancellationRequested)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1), cts.Token).ConfigureAwait(false);

                        if (!_isStoreLauncherSession ||
                            !string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase) ||
                            _storePausedByDoorpi ||
                            string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase) ||
                            (_gameSessionActive && !_storeChildGameActive) ||
                            (_storeChildGameActive && !string.IsNullOrWhiteSpace(_lockedGameProcessName)))
                        {
                            continue;
                        }

                        if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _storeChildDetectionSuppressUntilUtcTicks))
                            continue;

                        if (!string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase))
                            CaptureStoreAttachedSessionArtifacts();

                        var candidate = FindStoreChildGameCandidate(storeId);
                        if (candidate != null)
                        {
                            Dispatcher.Invoke(() => BeginStoreChildGameSession(storeId, candidate));
                            continue;
                        }

                        if (!_storeChildGameActive && !_gameSessionActive)
                        {
                            var launcher = FindStoreChildLauncherCandidate(storeId);
                            if (launcher != null)
                                Dispatcher.Invoke(() => BeginStoreChildLauncherSession(storeId, launcher));
                        }
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Debug.WriteLine("[Store] Detector de jogo filho: " + ex.Message); }
            });
        }

        private void StopStoreChildGameDetector()
        {
            var cts = _storeChildGameDetectorCts;
            _storeChildGameDetectorCts = null;
            try { cts?.Cancel(); } catch { }
            cts?.Dispose();
        }

        private void StopStoreLibraryMonitor()
        {
            var cts = _storeLibraryMonitorCts;
            _storeLibraryMonitorCts = null;
            try { cts?.Cancel(); } catch { }
            cts?.Dispose();
        }

        private sealed class StoreChildGameCandidate
        {
            public InstalledApp App { get; init; } = new();
            public GameModel Game { get; init; } = new();
            public IntPtr Hwnd { get; init; }
            public int ProcessId { get; init; }
            public string ProcessName { get; init; } = "";
            public int Score { get; init; }
        }

        private List<(InstalledApp App, GameModel Game)> GetStoreChildGamePairs(string storeId)
        {
            List<InstalledApp> storeApps;
            try
            {
                var cache = LoadAppCache() ?? new AppCacheModel();
                storeApps = CollectAllCachedPlatformApps(cache);
                // Enumerar pacotes AppX a cada segundo e caro. Para Xbox, o detector
                // de janela usa o cache; o monitor de biblioteca faz refresh a cada 12s.
                var freshApps = string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase)
                    ? new List<InstalledApp>()
                    : GetInstalledAppsForStore(storeId, includeIcons: false);
                storeApps = storeApps
                    .Concat(freshApps)
                    .GroupBy(AppIdentityKey, StringComparer.OrdinalIgnoreCase)
                    .Select(group =>
                        group.OrderByDescending(a => File.Exists(a.Path) ? 1 : 0)
                             .ThenByDescending(a => a.Path?.Length ?? 0)
                             .First())
                    .ToList();
            }
            catch
            {
                return new();
            }

            var games = LoadGames();
            var pairs = storeApps
                .Select(app => new
                {
                    App = app,
                    Game = games.FirstOrDefault(g => InstalledAppMatchesGame(app, g))
                })
                .Where(x => x.Game != null)
                .Select(x => (App: x.App, Game: x.Game!))
                .ToList();

            var pairedGameKeys = pairs
                .SelectMany(pair => AutoAddKeysForGame(pair.Game))
                .Where(key => !string.IsNullOrWhiteSpace(key))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var game in games)
            {
                var keys = AutoAddKeysForGame(game).Where(key => !string.IsNullOrWhiteSpace(key)).ToList();
                if (keys.Count > 0 && keys.Any(pairedGameKeys.Contains))
                    continue;

                pairs.Add((new InstalledApp
                {
                    Name = game.Name,
                    Path = game.Path,
                    LaunchUrl = game.LaunchUrl,
                    Source = ""
                }, game));
            }

            return pairs
                .GroupBy(pair => !string.IsNullOrWhiteSpace(pair.Game.LaunchUrl) ? pair.Game.LaunchUrl : pair.Game.Path,
                    StringComparer.OrdinalIgnoreCase)
                .Select(group => group.First())
                .ToList();
        }

        private StoreChildGameCandidate? FindStoreChildGameCandidate(string storeId)
        {
            var candidates = GetStoreChildGamePairs(storeId);

            if (candidates.Count == 0) return null;

            StoreChildGameCandidate? best = null;
            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                if (!IsPotentialGameWindow(hWnd)) continue;

                GetWindowProcessId(hWnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process process;
                try { process = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                var processName = SafeProcessName(process);
                if (string.IsNullOrWhiteSpace(processName)) continue;
                if (string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase) &&
                    IsXboxRuntimeProcessName(processName))
                {
                    process.Dispose();
                    continue;
                }
                if (ShouldAlwaysIgnoreGameWindowProcess(process)) continue;
                if (ShouldIgnoreSteamAccountSelectionWindow(process)) continue;

                var processPath = SafeProcessPath(process);
                if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                    !string.IsNullOrWhiteSpace(processPath) &&
                    PathsEqual(_storeLauncherExe, processPath))
                {
                    continue;
                }

                foreach (var pair in candidates)
                {
                    var context = BuildStoreChildGameMonitorContext(pair.Game, pair.App, process);
                    if (context.BaselineProcessIds.Contains((int)pidRaw) && _storeWindowSnapshot.Contains(hWnd))
                        continue;

                    int score = ScoreGameWindowCandidate(context, process, hWnd);
                    if (score < 80) continue;

                    if (best == null || score > best.Score)
                    {
                        best = new StoreChildGameCandidate
                        {
                            App = pair.App,
                            Game = pair.Game,
                            Hwnd = hWnd,
                            ProcessId = (int)pidRaw,
                            ProcessName = processName,
                            Score = score
                        };
                    }
                }
            }

            return best;
        }

        private StoreChildGameCandidate? FindStoreChildLauncherCandidate(string storeId)
        {
            var candidates = GetStoreChildGamePairs(storeId);
            if (candidates.Count == 0) return null;

            StoreChildGameCandidate? best = null;
            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                if (hWnd == _mainWindowHandle || hWnd == GetShellWindow()) continue;
                if (_storeWindowSnapshot.Contains(hWnd)) continue;
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) continue;
                if (!GetWindowRect(hWnd, out RECT rect) || rect.Width < 300 || rect.Height < 240) continue;

                GetWindowProcessId(hWnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process process;
                try { process = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                var processName = SafeProcessName(process);
                if (string.IsNullOrWhiteSpace(processName)) continue;
                if (string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase) &&
                    IsXboxRuntimeProcessName(processName))
                {
                    process.Dispose();
                    continue;
                }
                if (ShouldAlwaysIgnoreGameWindowProcess(process)) continue;
                if (ShouldIgnoreSteamAccountSelectionWindow(process)) continue;

                var processPath = SafeProcessPath(process);
                if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                    !string.IsNullOrWhiteSpace(processPath) &&
                    PathsEqual(_storeLauncherExe, processPath))
                {
                    continue;
                }

                foreach (var pair in candidates)
                {
                    var context = BuildStoreChildGameMonitorContext(pair.Game, pair.App, process);
                    if (context.BaselineProcessIds.Contains((int)pidRaw) && _storeWindowSnapshot.Contains(hWnd))
                        continue;

                    int score = Math.Max(
                        ScoreStoreChildGameProcessCandidate(pair.Game, pair.App, process),
                        ScoreStoreChildGameCandidate(pair.Game, pair.App, process, hWnd, rect));

                    if (score < 90) continue;

                    if (best == null || score > best.Score)
                    {
                        best = new StoreChildGameCandidate
                        {
                            App = pair.App,
                            Game = pair.Game,
                            Hwnd = hWnd,
                            ProcessId = (int)pidRaw,
                            ProcessName = processName,
                            Score = score
                        };
                    }
                }
            }

            return best;
        }

        private GameLaunchMonitorContext BuildStoreChildGameMonitorContext(GameModel game, InstalledApp app, Process process)
        {
            string directPath = "";
            if (!string.IsNullOrWhiteSpace(app.Path) && File.Exists(app.Path))
                directPath = app.Path;
            else if (!string.IsNullOrWhiteSpace(game.Path) && File.Exists(game.Path))
                directPath = game.Path;

            var tokens = BuildGameNameTokens(game);
            if (tokens.Length == 0)
                tokens = BuildGameNameTokens(new GameModel { Name = app.Name, Path = app.Path });

            return new GameLaunchMonitorContext
            {
                Game = game,
                BaselineProcessIds = _storeProcessSnapshot,
                LaunchedProcess = process,
                LaunchedProcessId = SafeProcessId(process),
                DirectExePath = directPath,
                NameTokens = tokens,
                StartedUtc = DateTime.UtcNow
            };
        }

        private int ScoreStoreChildGameProcessCandidate(GameModel game, InstalledApp app, Process process)
        {
            var processName = SafeProcessName(process);
            var processPath = SafeProcessPath(process);
            if (string.IsNullOrWhiteSpace(processName)) return 0;
            if (ShouldAlwaysIgnoreGameWindowProcess(process)) return 0;

            var exeName = Path.GetFileNameWithoutExtension(processPath);
            var haystack = $"{processName} {exeName} {processPath}".ToLowerInvariant();
            var score = 0;

            void ScorePath(string? path)
            {
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(processPath)) return;

                try
                {
                    if (File.Exists(path) && PathsEqual(path, processPath))
                    {
                        score += 180;
                        return;
                    }

                    var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
                    if (!string.IsNullOrWhiteSpace(dir) &&
                        Path.IsPathRooted(dir) &&
                        processPath.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                    {
                        score += 95;
                    }
                }
                catch { }
            }

            ScorePath(app.Path);
            ScorePath(game.Path);

            var tokens = BuildGameNameTokens(game);
            if (tokens.Length == 0)
                tokens = BuildGameNameTokens(new GameModel { Name = app.Name, Path = app.Path });

            string firstToken = tokens.FirstOrDefault() ?? "";
            if (!string.IsNullOrWhiteSpace(firstToken))
            {
                if (exeName.StartsWith(firstToken, StringComparison.OrdinalIgnoreCase)) score += 55;
                if (processName.StartsWith(firstToken, StringComparison.OrdinalIgnoreCase)) score += 45;
            }

            int tokenMatches = tokens.Count(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));
            score += tokenMatches * 20;
            if (tokenMatches >= Math.Min(2, Math.Max(1, tokens.Length))) score += 35;

            try
            {
                var mb = process.WorkingSet64 / 1024 / 1024;
                if (mb > 180) score += 15;
                if (mb > 700) score += 20;
            }
            catch { }

            return Math.Max(0, score);
        }

        private int ScoreStoreChildGameCandidate(GameModel game, InstalledApp app, Process process, IntPtr hWnd, RECT rect)
        {
            var processName = SafeProcessName(process);
            if (ShouldAlwaysIgnoreGameWindowProcess(process)) return 0;

            var processPath = SafeProcessPath(process);
            var exeName = Path.GetFileNameWithoutExtension(processPath);
            var title = GetWindowTitle(hWnd);
            var haystack = $"{processName} {exeName} {title} {processPath}".ToLowerInvariant();
            if (HasIgnoredGameWindowNameFragment(haystack)) return 0;
            var score = 0;
            bool foregroundOwned = GetForegroundWindow() == hWnd;
            bool cursorHidden = foregroundOwned && IsSystemCursorHidden();
            bool smallWindow = false;
            long workingSetMb = 0;
            bool strongNameSignal = false;

            void ScorePath(string? path)
            {
                if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(processPath)) return;

                try
                {
                    if (File.Exists(path) && PathsEqual(path, processPath))
                    {
                        score += 160;
                        return;
                    }

                    var dir = File.Exists(path) ? Path.GetDirectoryName(path) : path;
                    if (!string.IsNullOrWhiteSpace(dir) &&
                        processPath.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                    {
                        score += 85;
                    }
                }
                catch { }
            }

            ScorePath(app.Path);
            ScorePath(game.Path);

            var tokens = BuildGameNameTokens(game);
            if (tokens.Length == 0)
            {
                var temp = new GameModel { Name = app.Name, Path = app.Path };
                tokens = BuildGameNameTokens(temp);
            }

            string firstToken = tokens.FirstOrDefault() ?? "";
            if (!string.IsNullOrWhiteSpace(firstToken))
            {
                if (exeName.StartsWith(firstToken, StringComparison.OrdinalIgnoreCase))
                {
                    score += 60;
                    strongNameSignal = true;
                }
                if (processName.StartsWith(firstToken, StringComparison.OrdinalIgnoreCase))
                {
                    score += 45;
                    strongNameSignal = true;
                }
                if (title.Contains(firstToken, StringComparison.OrdinalIgnoreCase))
                {
                    score += 35;
                    strongNameSignal = true;
                }
            }

            if (!string.IsNullOrWhiteSpace(title) &&
                (string.Equals(title, game.Name, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(title, app.Name, StringComparison.OrdinalIgnoreCase)))
            {
                score += 85;
                strongNameSignal = true;
            }

            int tokenMatches = tokens.Count(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));
            score += tokenMatches * 18;
            if (tokenMatches >= Math.Min(2, Math.Max(1, tokens.Length)))
            {
                score += 40;
                strongNameSignal = true;
            }

            int screenW = (int)SystemParameters.PrimaryScreenWidth;
            int screenH = (int)SystemParameters.PrimaryScreenHeight;
            double coverage = screenW > 0 && screenH > 0
                ? (double)(rect.Width * rect.Height) / (double)(screenW * screenH)
                : 0;
            smallWindow = coverage < 0.18 || rect.Width < 520 || rect.Height < 320;
            if (IsZoomed(hWnd)) score += 100;
            if (coverage >= 0.80) score += 120;
            else if (coverage >= 0.45) score += 35;
            else if (coverage >= 0.18) score += 15;
            if (foregroundOwned) score += 25;
            if (cursorHidden) score += 35;

            try
            {
                workingSetMb = process.WorkingSet64 / 1024 / 1024;
                if (workingSetMb > 180) score += 15;
                if (workingSetMb > 400) score += 25;
                if (workingSetMb > 800) score += 35;
            }
            catch { }

            bool directPathMatch =
                (!string.IsNullOrWhiteSpace(game.Path) &&
                 !string.IsNullOrWhiteSpace(processPath) &&
                 File.Exists(game.Path) &&
                 PathsEqual(game.Path, processPath)) ||
                (!string.IsNullOrWhiteSpace(app.Path) &&
                 !string.IsNullOrWhiteSpace(processPath) &&
                 File.Exists(app.Path) &&
                 PathsEqual(app.Path, processPath));
            bool trustedSmallWindow =
                strongNameSignal &&
                (workingSetMb >= 180 ||
                 foregroundOwned ||
                 cursorHidden ||
                 directPathMatch);

            if (smallWindow && !trustedSmallWindow)
                return 0;

            if (smallWindow && score < 95)
                return 0;

            return Math.Max(0, score);
        }

        private void BeginStoreChildGameSession(string storeId, StoreChildGameCandidate candidate)
        {
            string gameId = !string.IsNullOrWhiteSpace(candidate.Game.LaunchUrl)
                ? candidate.Game.LaunchUrl
                : candidate.Game.Path;
            if (string.IsNullOrWhiteSpace(gameId)) return;

            // Nunca reclassificar sessão já assumida pelo Doorpi.
            if (string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
                return;

            // Se a loja está pausada pelo Doorpi, ela não pode "capturar" contexto.
            if (_storePausedByDoorpi)
                return;

            // Só permitimos takeover da loja quando não existe jogo ativo
            // ou quando já estamos promovendo uma cadeia que era da própria loja.
            bool hasNonStoreOwnedActiveGame =
                _gameSessionActive &&
                !string.IsNullOrWhiteSpace(_activeSessionGameId) &&
                !string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase);
            if (hasNonStoreOwnedActiveGame)
                return;

            bool promotingLauncherForSameGame =
                _storeChildGameActive &&
                _gameSessionActive &&
                string.IsNullOrWhiteSpace(_lockedGameProcessName) &&
                string.Equals(_storeChildGameId, gameId, StringComparison.OrdinalIgnoreCase);

            if (!_isStoreLauncherSession ||
                !string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase) ||
                ((_gameSessionActive || _storeChildGameActive) && !promotingLauncherForSameGame))
            {
                return;
            }

            MarkStoreChildGameAsPlayed(candidate.Game, gameId);

            if (string.Equals(storeId, "Steam", StringComparison.OrdinalIgnoreCase))
                CloseVisibleSteamWindowsAfterGameLaunch(candidate.Hwnd);
            StopSteamAccountSelectionControlsForGame();
            ClearStorePendingChildWindows();
            _storeMinimizeState = StoreMinimizeState.StoreChildGameValid;
            _storeMouseModeActive = false;
            _storeMouseInputTemporarilyDisabled = false;

            CancellationTokenSource cts;
            lock (_gameLaunchMonitorLock)
            {
                _gameLaunchMonitorCts?.Cancel();
                _gameLaunchMonitorCts?.Dispose();
                _gameLaunchMonitorCts = new CancellationTokenSource();
                cts = _gameLaunchMonitorCts;
            }

            _storeChildGameActive = true;
            _storeChildGameStoreId = storeId;
            _storeChildGameId = gameId;
            _storeAttachedProcessIds.Add(candidate.ProcessId);
            _storeAttachedWindowHandles.Add(candidate.Hwnd);
            CaptureStoreAttachedSessionArtifacts();
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
            _storePausedByDoorpi = false;

            _gameSessionActive = true;
            _gameIsMinimized = false;
            _gameIsRunningAndDoorpiHidden = true;
            _currentGameHwnd = candidate.Hwnd;
            _currentLauncherHwnd = IntPtr.Zero;
            _pendingLaunchProcess = null;
            _lastVisibleWindowBeforeMinimize = IntPtr.Zero;
            _lockedGameProcessName = candidate.ProcessName;
            _activeSessionGameId = gameId;
            _activeSessionGameName = candidate.Game.Name;
            _gameSessionParentKind = "store";
            _forceDoorpiReturnOnGameClose = false;
            StartActiveSessionClock(confirmed: true);
            DelayGameMinimizeAvailability();

            DiscordRpcManager.Instance.UpdateState("game", candidate.Game.Name);
            SendGameLaunchStatus("gameLaunchDone");
            if (IsForegroundDoorpi())
                ShowExecutionLockForGame();
            SendRuntimeSessionsToUI();
            if (IsForegroundOwnedByCurrentGame())
                ScheduleGameplayBackgroundMode();
            _ = Task.Run(() => MonitorStoreChildGameAsync(candidate.Game, candidate.ProcessName, cts.Token));
        }

        private void BeginStoreChildLauncherSession(string storeId, StoreChildGameCandidate candidate)
        {
            if (!_isStoreLauncherSession ||
                !string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase) ||
                _gameSessionActive ||
                _storeChildGameActive)
            {
                return;
            }

            string gameId = !string.IsNullOrWhiteSpace(candidate.Game.LaunchUrl)
                ? candidate.Game.LaunchUrl
                : candidate.Game.Path;
            if (string.IsNullOrWhiteSpace(gameId)) return;

            // Nunca reclassificar sessão já assumida pelo Doorpi.
            if (string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
                return;

            // Se a loja está pausada pelo Doorpi, ela não pode "capturar" contexto.
            if (_storePausedByDoorpi)
                return;

            Process? launcherProcess = null;
            try { launcherProcess = Process.GetProcessById(candidate.ProcessId); } catch { }

            CancellationTokenSource cts;
            lock (_gameLaunchMonitorLock)
            {
                _gameLaunchMonitorCts?.Cancel();
                _gameLaunchMonitorCts?.Dispose();
                _gameLaunchMonitorCts = new CancellationTokenSource();
                cts = _gameLaunchMonitorCts;
            }

            MarkStoreChildGameAsPlayed(candidate.Game, gameId);

            StopSteamAccountSelectionControlsForGame();
            _storeMinimizeState = StoreMinimizeState.StorePendingChild;
            _storeChildGameActive = true;
            _storeChildGameStoreId = storeId;
            _storeChildGameId = gameId;
            _storeAttachedProcessIds.Add(candidate.ProcessId);
            _storeAttachedWindowHandles.Add(candidate.Hwnd);
            CaptureStoreAttachedSessionArtifacts();
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
            _storePausedByDoorpi = false;

            _gameSessionActive = true;
            _gameIsMinimized = false;
            _gameIsRunningAndDoorpiHidden = true;
            _currentGameHwnd = IntPtr.Zero;
            _currentLauncherHwnd = candidate.Hwnd;
            _lastVisibleWindowBeforeMinimize = candidate.Hwnd;
            _pendingLaunchProcess = launcherProcess;
            _lockedGameProcessName = "";
            _activeSessionGameId = gameId;
            _activeSessionGameName = candidate.Game.Name;
            _gameSessionParentKind = "store";
            _forceDoorpiReturnOnGameClose = false;
            StartActiveSessionClock();

            DiscordRpcManager.Instance.UpdateState("game", candidate.Game.Name);
            SendGameLaunchStatus("gameLaunchDone");
            if (IsForegroundDoorpi())
                ShowExecutionLockForGame();
            SendRuntimeSessionsToUI();
            _ = Task.Run(() => MonitorStoreChildLauncherResolutionAsync(
                candidate.Game,
                gameId,
                candidate.ProcessId,
                candidate.Hwnd,
                cts.Token));
        }

        private async Task MonitorStoreChildLauncherResolutionAsync(
            GameModel game,
            string gameId,
            int launcherProcessId,
            IntPtr launcherHwnd,
            CancellationToken token)
        {
            try
            {
                bool closedGraceStarted = false;
                DateTime launcherMissingSinceUtc = DateTime.MinValue;

                while (!token.IsCancellationRequested &&
                       _storeChildGameActive &&
                       _gameSessionActive &&
                       string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(_storeChildGameId, gameId, StringComparison.OrdinalIgnoreCase) &&
                       string.IsNullOrWhiteSpace(_lockedGameProcessName))
                {
                    bool launcherStillPresent = IsStoreChildLauncherStillPresent(launcherProcessId, launcherHwnd);
                    if (launcherStillPresent)
                    {
                        closedGraceStarted = false;
                        launcherMissingSinceUtc = DateTime.MinValue;
                    }
                    else if (!closedGraceStarted)
                    {
                        closedGraceStarted = true;
                        launcherMissingSinceUtc = DateTime.UtcNow;
                        Dispatcher.Invoke(() =>
                        {
                            DelayStorePendingChildClosedGrace();
                            _storeMinimizeState = StoreMinimizeState.StorePendingChild;
                            SendRuntimeSessionsToUI();
                        });
                    }
                    else if (launcherMissingSinceUtc != DateTime.MinValue &&
                             (DateTime.UtcNow - launcherMissingSinceUtc).TotalMilliseconds >= STORE_SUSPICIOUS_WINDOW_CLOSED_GRACE_MS)
                    {
                        Dispatcher.Invoke(() => CancelUnresolvedGameLaunch(game));
                        return;
                    }

                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Debug.WriteLine("[Store] Monitor launcher filho: " + ex.Message); }
        }

        private bool IsStoreChildLauncherStillPresent(int processId, IntPtr hwnd)
        {
            try
            {
                if (processId > 0)
                {
                    using var process = Process.GetProcessById(processId);
                    if (!SafeHasExited(process))
                        return true;
                }
            }
            catch { }

            try
            {
                return hwnd != IntPtr.Zero && IsWindow(hwnd) && (IsWindowVisible(hwnd) || IsIconic(hwnd));
            }
            catch { return false; }
        }

        private bool StoreChildCandidateMatchesGame(StoreChildGameCandidate candidate, GameModel game)
        {
            string candidateId = !string.IsNullOrWhiteSpace(candidate.Game.LaunchUrl)
                ? candidate.Game.LaunchUrl
                : candidate.Game.Path;
            string activeId = !string.IsNullOrWhiteSpace(game.LaunchUrl)
                ? game.LaunchUrl
                : game.Path;

            if (!string.IsNullOrWhiteSpace(candidateId) &&
                !string.IsNullOrWhiteSpace(activeId) &&
                string.Equals(candidateId, activeId, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return InstalledAppMatchesGame(candidate.App, game) ||
                   InstalledAppMatchesGame(new InstalledApp
                   {
                       Name = candidate.Game.Name,
                       Path = candidate.Game.Path,
                       LaunchUrl = candidate.Game.LaunchUrl
                   }, game);
        }

        private bool TryPromoteStoreChildGameWindow(GameModel game, ref string processName)
        {
            if (string.IsNullOrWhiteSpace(_storeChildGameStoreId))
                return false;

            var candidate = FindStoreChildGameCandidate(_storeChildGameStoreId);
            if (candidate == null || !StoreChildCandidateMatchesGame(candidate, game))
                return false;

            var context = BuildStoreChildGameMonitorContext(candidate.Game, candidate.App, Process.GetCurrentProcess());
            var current = TryScoreGameWindowCandidate(context, _currentGameHwnd);
            var promotedCandidate = new GameWindowCandidate
            {
                Hwnd = candidate.Hwnd,
                ProcessId = candidate.ProcessId,
                ProcessName = candidate.ProcessName,
                Score = candidate.Score
            };

            if (!ShouldPromoteGameWindowCandidate(promotedCandidate, current))
                return false;

            AdoptGameWindowCandidate(promotedCandidate, candidate.Game);
            processName = candidate.ProcessName;
            return true;
        }

        private void MarkStoreChildGameAsPlayed(GameModel game, string gameId)
        {
            try
            {
                var games = LoadGames();
                var existing = games.FirstOrDefault(g =>
                    string.Equals(g.LaunchUrl, gameId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(g.Path, gameId, StringComparison.OrdinalIgnoreCase) ||
                    InstalledAppMatchesGame(new InstalledApp
                    {
                        Name = game.Name,
                        Path = game.Path,
                        LaunchUrl = game.LaunchUrl
                    }, g));

                if (existing == null) return;

                existing.LastPlayed = DateTime.Now;
                SaveGames(games);
                LoadGamesIntoUI();

                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "updateFeaturedCard",
                    tab = "games",
                    id = gameId
                }));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Store] Atualizar jogado recentemente: " + ex.Message);
            }
        }

        private async Task MonitorStoreChildGameAsync(GameModel game, string processName, CancellationToken token)
        {
            try
            {
                int missingChecks = 0;
                bool launchDoneSent = _currentGameHwnd != IntPtr.Zero;
                DateTime stableMonitorEligibleUtc = DateTime.UtcNow.AddSeconds(10);

                while (!token.IsCancellationRequested &&
                       _storeChildGameActive &&
                       string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase))
                {
                    if (_gameIsMinimized)
                    {
                        bool canTreatForegroundAsRestore =
                            DateTime.UtcNow.Ticks >= Interlocked.Read(ref _ignoreGameForegroundRestoreUntilUtcTicks) &&
                            !IsDoorpiMainWindowForeground();

                        if (canTreatForegroundAsRestore && IsForegroundOwnedByCurrentGame())
                        {
                            Dispatcher.Invoke(MarkCurrentGameForegroundRestored);
                            continue;
                        }

                        missingChecks = 0;
                        await Task.Delay(500, token).ConfigureAwait(false);
                        continue;
                    }

                    if (DateTime.UtcNow >= stableMonitorEligibleUtc &&
                        _currentGameHwnd != IntPtr.Zero &&
                        IsWindow(_currentGameHwnd))
                    {
                        GetWindowProcessId(_currentGameHwnd, out uint stablePidRaw);
                        if (stablePidRaw != 0)
                        {
                            try
                            {
                                using var stableProcess = Process.GetProcessById((int)stablePidRaw);
                                if (!SafeHasExited(stableProcess))
                                {
                                    missingChecks = 0;
                                    await Task.Delay(1000, token).ConfigureAwait(false);
                                    continue;
                                }
                            }
                            catch { }
                        }
                    }

                    CaptureStoreAttachedSessionArtifacts();
                    if (TryPromoteStoreChildGameWindow(game, ref processName))
                    {
                        missingChecks = 0;
                        if (string.Equals(_storeChildGameStoreId, "Steam", StringComparison.OrdinalIgnoreCase))
                            CloseVisibleSteamWindowsAfterGameLaunch(_currentGameHwnd);

                        Dispatcher.Invoke(() =>
                        {
                            _gameIsRunningAndDoorpiHidden = true;
                            if (!launchDoneSent)
                            {
                                SendGameLaunchStatus("gameLaunchDone");
                                launchDoneSent = true;
                            }
                            if (IsForegroundDoorpi())
                                ShowExecutionLockForGame();
                        });
                    }

                    bool alive = false;
                    try
                    {
                        alive = !string.IsNullOrWhiteSpace(processName) &&
                            Process.GetProcessesByName(processName).Length > 0;
                    }
                    catch { }

                    if (alive)
                    {
                        missingChecks = 0;
                        if (_currentGameHwnd == IntPtr.Zero || !IsWindowVisible(_currentGameHwnd) || IsIconic(_currentGameHwnd))
                        {
                            foreach (var proc in Process.GetProcessesByName(processName))
                            {
                                try
                                {
                                    var hwnd = FindAnyWindowForProcess(proc.Id);
                                    if (hwnd != IntPtr.Zero)
                                    {
                                        _currentGameHwnd = hwnd;
                                        if (string.Equals(_storeChildGameStoreId, "Steam", StringComparison.OrdinalIgnoreCase))
                                            CloseVisibleSteamWindowsAfterGameLaunch(hwnd);
                                        Dispatcher.Invoke(() =>
                                        {
                                            _gameIsRunningAndDoorpiHidden = true;
                                            if (!launchDoneSent)
                                            {
                                                SendGameLaunchStatus("gameLaunchDone");
                                                launchDoneSent = true;
                                            }
                                            if (IsForegroundDoorpi())
                                                ShowExecutionLockForGame();
                                        });
                                        break;
                                    }
                                }
                                catch { }
                            }
                        }
                        else if (!launchDoneSent)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                _gameIsRunningAndDoorpiHidden = true;
                                SendGameLaunchStatus("gameLaunchDone");
                                launchDoneSent = true;
                                if (IsForegroundDoorpi())
                                    ShowExecutionLockForGame();
                            });
                        }
                    }
                    else if (++missingChecks >= 4)
                    {
                        _gameIsRunningAndDoorpiHidden = false; 
                        Dispatcher.Invoke(() => HandleStoreChildGameClosed(game));
                        return;
                    }

                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Debug.WriteLine("[Store] Monitor jogo filho: " + ex.Message); }
        }

        private void HandleStoreChildGameClosed(GameModel game)
        {
            if (!_storeChildGameActive ||
                !string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            ResumeGameplayBackgroundMode();

            string storeId = _storeChildGameStoreId;
            if (IsGogStoreId(storeId))
                _gogBackInputPendingOnStoreResume = true;

            BeginStoreTransitionOverlay("returning");

            // NOVO: sinaliza que o jogo não está mais oculto atrás do Doorpi,
            // impedindo que o Activated dispare ShowExecutionLockForGame durante a transição
            _gameIsRunningAndDoorpiHidden = false;

            // NOVO: suprime qualquer execution lock por 5s enquanto a loja retoma
            Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks,
                DateTime.UtcNow.AddSeconds(5).Ticks);
            // Evita redetectar launcher/jogo enquanto a loja retoma e estabiliza.
            Interlocked.Exchange(ref _storeChildDetectionSuppressUntilUtcTicks,
                DateTime.UtcNow.AddSeconds(4).Ticks);

            CommitActiveSession();
            ClearGameWindowSession();
            _storeChildGameActive = false;
            _storeChildGameStoreId = "";
            _storeChildGameId = "";
            ClearStorePendingChildWindows();
            _storeMinimizeState = StoreMinimizeState.StoreReturningToValid;
            SendRuntimeSessionsToUI();

            if (_isStoreLauncherSession &&
                string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase))
            {
                _ = CloseStoreChildLayerAndResumeStoreAsync(storeId);
            }
            else
            {
                EndStoreTransitionOverlay();
                ForceFocus();
            }
        }

        private bool IsActiveGameFromStoreChild(string id)
            => _storeChildGameActive &&
               string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase) &&
               !string.IsNullOrWhiteSpace(id) &&
               string.Equals(_storeChildGameId, id, StringComparison.OrdinalIgnoreCase);

        private bool IsStoreChildGameBlockingStoreControls()
            => _storeChildGameActive &&
               string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase) &&
               _gameSessionActive &&
               !_gameIsMinimized;

        private bool IsGameOwnedByActiveStore(GameModel game)
        {
            if (!_isStoreLauncherSession ||
                string.IsNullOrWhiteSpace(_activeStoreId))
            {
                return false;
            }

            try
            {
                var pairs = GetStoreChildGamePairs(_activeStoreId);
                return pairs.Any(pair => InstalledAppMatchesGame(pair.App, game));
            }
            catch
            {
                return false;
            }
        }

        private void MarkStorePausedBecauseChildGameReturnedToDoorpi()
        {
            if (_storeChildGameActive &&
                _isStoreLauncherSession &&
                string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase))
            {
                _storePausedByDoorpi = true;
            }
        }

        private bool IsActiveStoreLauncherProcessAlive()
        {
            bool activeStoreIsRiot = IsRiotStoreId(_activeStoreId);
            bool activeStoreIsXbox = string.Equals(_activeStoreId, "Xbox", StringComparison.OrdinalIgnoreCase);

            try
            {
                if (!activeStoreIsXbox &&
                    _storeLauncherProcess != null &&
                    !SafeHasExited(_storeLauncherProcess))
                {
                    if (!activeStoreIsRiot ||
                        IsRiotRestorableClientProcessName(SafeProcessName(_storeLauncherProcess)))
                    {
                        return true;
                    }
                }
            }
            catch { }

            if (activeStoreIsRiot)
            {
                try
                {
                    if (TryFindRiotWindow(out _, out _))
                        return true;
                }
                catch { }

                bool anyRiotProcessAlive = IsRiotRelatedProcessAlive();
                if (!_storeLauncherWindowSeen)
                    return anyRiotProcessAlive;

                return false;
            }

            if (activeStoreIsXbox)
            {
                IntPtr resolvedWindow = _xboxStoreWindowHandle;
                if (resolvedWindow != IntPtr.Zero && IsWindow(resolvedWindow))
                {
                    if (IsIconic(resolvedWindow) ||
                        (IsWindowVisible(resolvedWindow) && !IsWindowCloaked(resolvedWindow)))
                    {
                        return true;
                    }

                    // Oculta/cloaked pode ser X/tray ou um handoff curto. Nao usa o
                    // processo como prova; somente a grace permite a nova janela nascer.
                }

                long nowTicks = DateTime.UtcNow.Ticks;
                long resolutionStartedTicks = Interlocked.Read(ref _xboxWindowResolutionStartedTicks);
                long lastCandidateTicks = Interlocked.Read(ref _xboxLastWindowCandidateSeenTicks);
                bool openingGrace =
                    !_storeLauncherWindowSeen &&
                    resolutionStartedTicks > 0 &&
                    nowTicks - resolutionStartedTicks < TimeSpan.FromSeconds(15).Ticks;
                bool windowHandoffGrace =
                    lastCandidateTicks > 0 &&
                    nowTicks - lastCandidateTicks < TimeSpan.FromSeconds(2).Ticks;

                return openingGrace || windowHandoffGrace;
            }

            try
            {
                if (_storeLauncherProcess != null && !SafeHasExited(_storeLauncherProcess))
                    return true;
            }
            catch { }

            if (string.IsNullOrWhiteSpace(_storeLauncherExe)) return false;

            if (IsGogStoreWindowLookup(_activeStoreId ?? "", _storeLauncherExe))
                return IsGogRelatedProcessAlive();

            try
            {
                string procName = Path.GetFileNameWithoutExtension(_storeLauncherExe);
                foreach (var process in Process.GetProcessesByName(procName))
                {
                    try
                    {
                        if (!process.HasExited && PathsEqual(SafeProcessPath(process), _storeLauncherExe))
                            return true;
                    }
                    catch { }
                }
            }
            catch { }

            return false;
        }

        private bool IsGogRelatedProcessAlive()
        {
            try
            {
                return SnapshotProcessNamesById().Values.Any(IsGogRelatedProcessName);
            }
            catch { return false; }
        }

        private bool IsRiotRelatedProcessAlive()
        {
            try
            {
                return SnapshotProcessNamesById().Values.Any(IsRiotRelatedProcessName);
            }
            catch { return false; }
        }

        private bool IsRiotRestorableClientProcessAlive()
        {
            try
            {
                return SnapshotProcessNamesById().Values.Any(IsRiotRestorableClientProcessName);
            }
            catch { return false; }
        }

        private bool ShouldCloseRiotStoreBecauseOnlyServiceRemains()
        {
            if (!_isStoreLauncherSession || !IsRiotStoreId(_activeStoreId))
                return false;

            if (_storeChildGameActive ||
                (_gameSessionActive &&
                 string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase)) ||
                IsLockedGameProcessAlive() ||
                IsPendingLaunchProcessAlive())
            {
                return false;
            }

            try
            {
                if (TryFindRiotWindow(out _, out _))
                {
                    _storeLauncherWindowSeen = true;
                    return false;
                }
            }
            catch { }

            if (!_storeLauncherWindowSeen)
                return false;

            if (IsRiotRestorableClientProcessAlive())
                return false;

            if (IsRiotRelatedProcessAlive())
                return true;

            return true;
        }

        private void InitializeStoreLauncherProcessGroup(Process? rootProcess)
        {
            _storeProcessGroupIds.Clear();
            _storeProcessGroupRootDirectory = "";
            _storeProcessGroupExeName = "";

            try
            {
                if (!string.IsNullOrWhiteSpace(_storeLauncherExe) && File.Exists(_storeLauncherExe))
                {
                    _storeProcessGroupRootDirectory = Path.GetDirectoryName(Path.GetFullPath(_storeLauncherExe)) ?? "";
                    _storeProcessGroupExeName = Path.GetFileNameWithoutExtension(_storeLauncherExe);
                }
            }
            catch { }

            try
            {
                if (rootProcess != null && !SafeHasExited(rootProcess))
                    _storeProcessGroupIds.Add(rootProcess.Id);
            }
            catch { }

            ExpandStoreLauncherProcessGroup();
        }

        private void ExpandStoreLauncherProcessGroup()
        {
            if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                return;

            if (_storeProcessGroupIds.Count == 0)
            {
                try
                {
                    if (_storeLauncherProcess != null && !SafeHasExited(_storeLauncherProcess))
                        _storeProcessGroupIds.Add(_storeLauncherProcess.Id);
                }
                catch { }
            }

            var parentIds = SnapshotParentProcessIds();
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return; }

            bool changed;
            do
            {
                changed = false;
                foreach (var process in processes)
                {
                    int pid;
                    try { pid = process.Id; } catch { continue; }
                    if (_storeProcessGroupIds.Contains(pid)) continue;

                    bool hasStoreExeName =
                        !string.IsNullOrWhiteSpace(_storeProcessGroupExeName) &&
                        string.Equals(SafeProcessName(process), _storeProcessGroupExeName, StringComparison.OrdinalIgnoreCase);
                    bool isDescendant = HasAncestorInGroup(pid, parentIds, _storeProcessGroupIds);
                    bool isNewRelatedProcess =
                        !_storeProcessSnapshot.Contains(pid) &&
                        hasStoreExeName;

                    if (isDescendant || isNewRelatedProcess)
                    {
                        _storeProcessGroupIds.Add(pid);
                        changed = true;
                    }
                }
            }
            while (changed);
        }

        private void CaptureStoreAttachedSessionArtifacts()
        {
            if (!_isStoreLauncherSession || _storePausedByDoorpi)
                return;

            try { ExpandStoreLauncherProcessGroup(); } catch { }

            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                try
                {
                    if (hWnd == IntPtr.Zero ||
                        hWnd == _mainWindowHandle ||
                        hWnd == GetShellWindow() ||
                        _storeWindowSnapshot.Contains(hWnd))
                    {
                        continue;
                    }

                    if (!GetWindowRect(hWnd, out var rect) || rect.Width < 120 || rect.Height < 80)
                        continue;

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    int pid = (int)pidRaw;
                    if (pid <= 0 || pid == Environment.ProcessId)
                        continue;

                    using var process = Process.GetProcessById(pid);
                    if (SafeHasExited(process))
                        continue;

                    string processName = SafeProcessName(process);
                    if (string.IsNullOrWhiteSpace(processName) || _shellProcessNames.Contains(processName))
                        continue;

                    if (IsProcessActiveStoreLauncher(process))
                        continue;

                    bool knownLauncher = _knownLauncherProcessNames.Contains(processName);
                    bool auxiliaryWindow = IsStoreAuxiliaryProcessName(processName);
                    bool newProcess = !_storeProcessSnapshot.Contains(pid);
                    bool attachedDescendant = IsDescendantOfAnyAttachedProcess(pid);
                    bool newSessionWindow = !_storeWindowSnapshot.Contains(hWnd);

                    if (newSessionWindow || knownLauncher || auxiliaryWindow || attachedDescendant)
                        _storeAttachedWindowHandles.Add(hWnd);

                    if (newProcess && (newSessionWindow || knownLauncher || attachedDescendant || LooksLikeAttachedLauncherProcess(processName)))
                        _storeAttachedProcessIds.Add(pid);
                }
                catch { }
            }

            ExpandStoreAttachedProcessGroup();
        }

        private void CaptureStorePendingChildWindows()
        {
            if (!_isStoreLauncherSession || _storePausedByDoorpi || _storeChildGameActive)
                return;

            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                try
                {
                    if (hWnd == IntPtr.Zero ||
                        hWnd == _mainWindowHandle ||
                        hWnd == GetShellWindow() ||
                        _storeWindowSnapshot.Contains(hWnd) ||
                        _storePendingChildWindowHandles.Contains(hWnd))
                    {
                        continue;
                    }

                    if (!GetWindowRect(hWnd, out var rect) || rect.Width < 120 || rect.Height < 80)
                        continue;

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    int pid = (int)pidRaw;
                    if (pid <= 0 || pid == Environment.ProcessId)
                        continue;

                    using var process = Process.GetProcessById(pid);
                    if (SafeHasExited(process))
                        continue;

                    string processName = SafeProcessName(process);
                    if (string.IsNullOrWhiteSpace(processName) ||
                        _shellProcessNames.Contains(processName) ||
                        IsProcessActiveStoreLauncher(process) ||
                        IsStoreAuxiliaryProcessName(processName))
                    {
                        continue;
                    }

                    _storePendingChildWindowHandles.Add(hWnd);
                    if (!_storeProcessSnapshot.Contains(pid))
                        _storePendingChildProcessIds.Add(pid);
                }
                catch { }
            }
        }

        private void PruneStorePendingChildWindows()
        {
            if (_storePendingChildWindowHandles.Count == 0 &&
                _storePendingChildProcessIds.Count == 0)
            {
                return;
            }

            bool hadPending =
                _storePendingChildWindowHandles.Count > 0 ||
                _storePendingChildProcessIds.Count > 0;

            _storePendingChildWindowHandles.RemoveWhere(hWnd =>
            {
                try
                {
                    if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
                        return true;

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                        return true;

                    using var process = Process.GetProcessById((int)pidRaw);
                    if (SafeHasExited(process))
                        return true;

                    string processName = SafeProcessName(process);
                    return IsProcessActiveStoreLauncher(process) ||
                           IsStoreAuxiliaryProcessName(processName) ||
                           (!IsWindowVisible(hWnd) && !IsIconic(hWnd));
                }
                catch { return true; }
            });

            _storePendingChildProcessIds.RemoveWhere(pid =>
            {
                try
                {
                    using var process = Process.GetProcessById(pid);
                    return SafeHasExited(process) ||
                           IsProcessActiveStoreLauncher(process) ||
                           IsStoreAuxiliaryProcessName(SafeProcessName(process));
                }
                catch { return true; }
            });

            if (hadPending &&
                _storePendingChildWindowHandles.Count == 0 &&
                _storePendingChildProcessIds.Count == 0)
            {
                DelayStorePendingChildClosedGrace();
            }
        }

        private bool HasBlockingStorePendingWindow()
        {
            PruneStorePendingChildWindows();
            return _storePendingChildWindowHandles.Count > 0 ||
                   _storePendingChildProcessIds.Count > 0;
        }

        private void ClearStorePendingChildWindows()
        {
            _storePendingChildWindowHandles.Clear();
            _storePendingChildProcessIds.Clear();
            Interlocked.Exchange(ref _storePendingChildClosedGraceUntilUtcTicks, 0);
        }

        private void DelayStoreMinimizeAvailability(int delayMs = EXTERNAL_SESSION_MINIMIZE_GRACE_MS)
        {
            Interlocked.Exchange(ref _storeMinimizeAllowedAfterUtcTicks,
                DateTime.UtcNow.AddMilliseconds(delayMs).Ticks);
        }

        private bool IsStoreMinimizeGraceActive()
            => Interlocked.Read(ref _storeMinimizeAllowedAfterUtcTicks) > DateTime.UtcNow.Ticks;

        private void ResetStoreMinimizeGrace()
            => Interlocked.Exchange(ref _storeMinimizeAllowedAfterUtcTicks, 0);

        private void DelayStorePendingChildClosedGrace(int delayMs = STORE_SUSPICIOUS_WINDOW_CLOSED_GRACE_MS)
        {
            Interlocked.Exchange(ref _storePendingChildClosedGraceUntilUtcTicks,
                DateTime.UtcNow.AddMilliseconds(delayMs).Ticks);
        }

        private bool IsStorePendingChildClosedGraceActive()
            => Interlocked.Read(ref _storePendingChildClosedGraceUntilUtcTicks) > DateTime.UtcNow.Ticks;

        private void RefreshStoreMinimizeState(bool? hasVisibleStoreWindow = null)
        {
            if (!_isStoreLauncherSession)
            {
                _storeMinimizeState = StoreMinimizeState.Opening;
                ClearStorePendingChildWindows();
                ResetStoreMinimizeGrace();
                return;
            }

            if (_storeChildGameActive && _gameSessionActive)
            {
                _storeMinimizeState = HasConfirmedGameWindow()
                    ? StoreMinimizeState.StoreChildGameValid
                    : StoreMinimizeState.StorePendingChild;
                return;
            }

            bool storeReady = hasVisibleStoreWindow ?? HasActiveStoreLauncherWindow();
            if (_storeTransitionOverlayActive ||
                _steamAccountSelectionControlsActive ||
                !_storeLauncherWindowSeen ||
                !storeReady)
            {
                _storeMinimizeState = StoreMinimizeState.Opening;
                return;
            }

            if (IsStoreMinimizeGraceActive() || IsStorePendingChildClosedGraceActive())
            {
                _storeMinimizeState = StoreMinimizeState.StoreReturningToValid;
                return;
            }

            CaptureStorePendingChildWindows();
            bool hasPendingWindow = HasBlockingStorePendingWindow();
            if (!hasPendingWindow)
            {
                _storeMinimizeState = StoreMinimizeState.StoreValid;
                return;
            }

            _storeMinimizeState = IsForegroundOwnedByActiveStore()
                ? StoreMinimizeState.StoreReturningToValid
                : StoreMinimizeState.StoreBlockedUnknown;
        }

        private bool TryGetForegroundActiveStoreMainWindow(out IntPtr hwnd)
        {
            hwnd = IntPtr.Zero;
            if (!_isStoreLauncherSession ||
                _storePausedByDoorpi ||
                string.IsNullOrWhiteSpace(_activeStoreId) ||
                string.IsNullOrWhiteSpace(_storeLauncherExe))
            {
                return false;
            }

            Process? storeProcess = null;
            try
            {
                if (!TryFindStoreWindow(_activeStoreId, _storeLauncherExe, out storeProcess, out hwnd) ||
                    hwnd == IntPtr.Zero ||
                    !IsWindowForegroundOrContainsForeground(hwnd))
                {
                    try { storeProcess?.Dispose(); } catch { }
                    hwnd = IntPtr.Zero;
                    return false;
                }

                _storeLauncherProcess = storeProcess;
                _storeLauncherWindowSeen = true;
                _storeMinimizeState = StoreMinimizeState.StoreValid;
                ClearStorePendingChildWindows();
                return true;
            }
            catch
            {
                try { storeProcess?.Dispose(); } catch { }
                hwnd = IntPtr.Zero;
                return false;
            }
        }

        private bool CanMinimizeStoreSession()
        {
            if (!_isStoreLauncherSession || _storePausedByDoorpi)
                return false;

            if (string.Equals(_storeSessionKind, "web", StringComparison.OrdinalIgnoreCase))
                return IsForegroundOwnedByActiveWebApp();

            // A janela principal validada em foreground e a fonte de verdade. Processos
            // auxiliares ou launchers filhos em segundo plano nao bloqueiam o retorno.
            return TryGetForegroundActiveStoreMainWindow(out _);
        }

        private bool IsDescendantOfAnyAttachedProcess(int pid)
        {
            try
            {
                if (_storeAttachedProcessIds.Count == 0)
                    return false;

                var parentIds = SnapshotParentProcessIds();
                return HasAncestorInGroup(pid, parentIds, _storeAttachedProcessIds);
            }
            catch { return false; }
        }

        private static bool LooksLikeAttachedLauncherProcess(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return false;

            return processName.Contains("launcher", StringComparison.OrdinalIgnoreCase) ||
                   processName.Contains("client", StringComparison.OrdinalIgnoreCase) ||
                   processName.Contains("galaxy", StringComparison.OrdinalIgnoreCase) ||
                   processName.Contains("steam", StringComparison.OrdinalIgnoreCase) ||
                   processName.Contains("epic", StringComparison.OrdinalIgnoreCase);
        }

        private void ExpandStoreAttachedProcessGroup()
        {
            if (_storeAttachedProcessIds.Count == 0)
                return;

            var parentIds = SnapshotParentProcessIds();
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return; }

            bool changed;
            do
            {
                changed = false;
                var roots = new HashSet<int>(_storeAttachedProcessIds);
                roots.UnionWith(_storeProcessGroupIds);

                foreach (var process in processes)
                {
                    int pid;
                    try { pid = process.Id; } catch { continue; }
                    if (pid <= 0 ||
                        pid == Environment.ProcessId ||
                        _storeAttachedProcessIds.Contains(pid) ||
                        _storeProcessSnapshot.Contains(pid))
                    {
                        continue;
                    }

                    if (HasAncestorInGroup(pid, parentIds, roots) &&
                        !IsProcessActiveStoreLauncher(process))
                    {
                        _storeAttachedProcessIds.Add(pid);
                        changed = true;
                    }
                }
            }
            while (changed);
        }

        private HashSet<IntPtr> GetStoreAttachedWindowsForClose()
        {
            CaptureStoreAttachedSessionArtifacts();
            return new HashSet<IntPtr>(_storeAttachedWindowHandles);
        }

        private HashSet<int> GetStoreLauncherProcessIdsForClose()
        {
            CaptureStoreAttachedSessionArtifacts();
            var ids = new HashSet<int>(_storeProcessGroupIds);
            ids.UnionWith(_storeAttachedProcessIds);

            try
            {
                if (_storeLauncherProcess != null && !SafeHasExited(_storeLauncherProcess))
                    ids.Add(_storeLauncherProcess.Id);
            }
            catch { }

            return ids;
        }

        private HashSet<int> GetStoreChildLayerProcessIdsForClose()
        {
            CaptureStoreAttachedSessionArtifacts();
            var ids = new HashSet<int>(_storeAttachedProcessIds);

            if (!string.IsNullOrWhiteSpace(_lockedGameProcessName))
            {
                foreach (var process in Process.GetProcessesByName(_lockedGameProcessName))
                {
                    try
                    {
                        if (!IsProcessActiveStoreLauncher(process))
                            ids.Add(process.Id);
                    }
                    catch { }
                    finally
                    {
                        try { process.Dispose(); } catch { }
                    }
                }
            }

            try
            {
                if (_pendingLaunchProcess != null &&
                    !SafeHasExited(_pendingLaunchProcess) &&
                    !IsProcessActiveStoreLauncher(_pendingLaunchProcess))
                {
                    ids.Add(_pendingLaunchProcess.Id);
                }
            }
            catch { }

            return ids;
        }

        private void CloseStoreAttachedWindows(IEnumerable<IntPtr> windows)
        {
            foreach (var hWnd in windows.Distinct())
            {
                try
                {
                    if (hWnd == IntPtr.Zero ||
                        hWnd == _mainWindowHandle ||
                        hWnd == GetShellWindow() ||
                        !IsWindow(hWnd))
                    {
                        continue;
                    }

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                        continue;

                    using var process = Process.GetProcessById((int)pidRaw);
                    if (IsProcessActiveStoreLauncher(process))
                        continue;

                    PostMessage(hWnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
                catch { }
            }
        }

        private void CloseStoreChildLayerArtifacts()
        {
            var windows = GetStoreAttachedWindowsForClose();
            var processIds = GetStoreChildLayerProcessIdsForClose();

            CloseStoreAttachedWindows(windows);

            var rootProcessIds = new HashSet<int>();
            try
            {
                if (_storeLauncherProcess != null && !SafeHasExited(_storeLauncherProcess))
                    rootProcessIds.Add(_storeLauncherProcess.Id);
            }
            catch { }
            rootProcessIds.UnionWith(_storeProcessGroupIds);

            processIds.ExceptWith(rootProcessIds);
            KillProcessesById(processIds);
        }

        private void BeginStoreTransitionOverlay(string mode = "returning")
        {
            if (!_isStoreLauncherSession || string.IsNullOrWhiteSpace(_activeStoreId))
                return;

            _storeTransitionOverlayActive = true;
            Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks,
                DateTime.UtcNow.AddSeconds(8).Ticks);

            try
            {
                var card = LoadStoreLaunchers().FirstOrDefault(s =>
                    string.Equals(s.Id, _activeStoreId, StringComparison.OrdinalIgnoreCase));

                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "storeTransition",
                    mode,
                    name = card?.Name ?? _activeStoreId ?? "Loja",
                    heroImage = card?.HeroImage ?? "",
                    gridImage = card?.GridImage ?? ""
                }));
            }
            catch { }
        }

        private void EndStoreTransitionOverlay(bool hide = true)
        {
            _storeTransitionOverlayActive = false;
            Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks, 0);
            if (!hide)
                return;

            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "storeTransitionDone" }));
            }
            catch { }
        }

        private async Task CloseStoreChildLayerAndResumeStoreAsync(string storeId)
        {
            if (!_storeTransitionOverlayActive)
                BeginStoreTransitionOverlay("returning");

            try
            {
                await Task.Run(CloseStoreChildLayerArtifacts).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Store] Transição para loja: " + ex.Message);
            }

            if (IsRiotStoreId(storeId))
                await RelaunchRiotClientIfNeededForStoreResumeAsync(storeId).ConfigureAwait(false);

            Dispatcher.Invoke(() =>
            {
                _storeAttachedProcessIds.Clear();
                _storeAttachedWindowHandles.Clear();

                if (!_isStoreLauncherSession ||
                    !string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase))
                {
                    EndStoreTransitionOverlay();
                    ForceFocus();
                    return;
                }

                _storePausedByDoorpi = true;
                ResumeStoreSession();
                EndStoreTransitionOverlay();
                SendRuntimeSessionsToUI();
                if (IsForegroundDoorpi())
                    ShowExecutionLockForStore();
                else
                    ScheduleStoreExecutionLockIfDoorpiStillForeground();
            });
        }

        private async Task RelaunchRiotClientIfNeededForStoreResumeAsync(string storeId)
        {
            if (!IsRiotStoreId(storeId))
                return;

            try
            {
                if (TryFindRiotWindow(out _, out _))
                    return;
            }
            catch { }

            if (IsRiotRestorableClientProcessAlive())
            {
                for (int i = 0; i < 12; i++)
                {
                    await Task.Delay(150).ConfigureAwait(false);
                    try
                    {
                        if (TryFindRiotWindow(out _, out _))
                            return;
                    }
                    catch { }
                }
            }

            string? exe = _storeLauncherExe;
            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                exe = ResolveStoreLauncherExe(storeId);

            if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
                return;

            if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                _storeLauncherExe = exe;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(exe) ?? "",
                    WindowStyle = ProcessWindowStyle.Maximized
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Store] Falha ao relançar Riot Client: " + ex.Message);
                return;
            }

            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(150).ConfigureAwait(false);
                try
                {
                    if (TryFindRiotWindow(out _, out _))
                        return;
                }
                catch { }
            }
        }

        private static void KillProcessesById(IEnumerable<int> processIds)
        {
            var killed = new HashSet<int>();
            foreach (var pid in processIds)
            {
                if (pid <= 0 || !killed.Add(pid))
                    continue;

                try
                {
                    using var process = Process.GetProcessById(pid);
                    if (process.HasExited)
                        continue;

                    process.Kill(true);
                    process.WaitForExit(1800);
                }
                catch
                {
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(900);
                        }
                    }
                    catch { }
                }
            }
        }

        private bool HasActiveStoreLauncherWindow()
        {
            if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                return false;

            try
            {
                return TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out _, out _);
            }
            catch { return false; }
        }

        private void FinalizeStoreTraySession()
        {
            if (_storeTrayCloseInProgress)
                return;

            if (!_isStoreLauncherSession || _storePausedByDoorpi || IsStoreChildGameBlockingStoreControls())
                return;

            if (!_storeLauncherWindowSeen || HasActiveStoreLauncherWindow())
                return;

            if (IsRiotStoreId(_activeStoreId) &&
                !_storeChildGameActive &&
                !IsLockedGameProcessAlive() &&
                !IsPendingLaunchProcessAlive())
            {
                CloseStoreSessionCompletely();
                return;
            }

            if (ShouldDeferEpicTrayCloseForPotentialChildLaunch())
            {
                FocusDoorpiForEpicTrayGrace();
                return;
            }

            _storeMouseModeActive = false;
            _storeMouseInputTemporarilyDisabled = false;
            _storePausedByDoorpi = false;
            ClearExecutionLock();
            SendRuntimeSessionsToUI();

            if (IsForegroundDoorpi())
                ShowExecutionLockForStore();
            else
                ForceFocus();
        }

        private bool ShouldDeferEpicTrayCloseForPotentialChildLaunch()
        {
            if (!IsEpicStoreId(_activeStoreId))
                return false;

            if (_storeChildGameActive ||
                (_gameSessionActive &&
                 string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            var nowTicks = DateTime.UtcNow.Ticks;
            var restoreUntilTicks = Interlocked.Read(ref _epicTrayRestoreUntilUtcTicks);
            if (restoreUntilTicks > nowTicks)
                return true;

            var untilTicks = Interlocked.Read(ref _epicTrayGraceUntilUtcTicks);
            if (untilTicks <= 0)
            {
                Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks,
                    DateTime.UtcNow.AddSeconds(8).Ticks);
                return true;
            }

            return nowTicks < untilTicks;
        }

        private bool IsEpicTrayGraceActive()
            => IsEpicStoreId(_activeStoreId) &&
               Interlocked.Read(ref _epicTrayGraceUntilUtcTicks) > DateTime.UtcNow.Ticks;

        private void CancelEpicTrayGrace()
        {
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
        }

        private void FocusDoorpiForEpicTrayGrace()
        {
            SendRuntimeSessionsToUI();

            Dispatcher.BeginInvoke(new Action(() =>
            {
                try
                {
                    var hwnd = _mainWindowHandle != IntPtr.Zero
                        ? _mainWindowHandle
                        : new System.Windows.Interop.WindowInteropHelper(this).Handle;

                    this.Show();

                    if (!IsForegroundDoorpi() &&
                        hwnd != IntPtr.Zero &&
                        GetWindowRect(hwnd, out var rect) &&
                        rect.Width > 0 &&
                        rect.Height > 0)
                    {
                        int clickX = rect.Left + 24;
                        int clickY = rect.Top + 24;
                        SetCursorPos(clickX, clickY);
                        mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                        mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    }
                }
                catch { }

                SendRuntimeSessionsToUI();
                ShowExecutionLockForStore();
            }), System.Windows.Threading.DispatcherPriority.Background);
        }

        private void BeginStoreLauncherSession(string storeId)
        {
            _epicLastMainWindow = IntPtr.Zero;
            _isStoreLauncherSession = true;
            _storePausedByDoorpi = false;
            _storeMouseModeRequested = false;
            _storeMouseModeActive = false;
            _storeMouseModeInitialized = false;
            _storeMouseInputTemporarilyDisabled = false;
            _storeLauncherWindowSeen = false;
            ResetXboxStoreWindowResolution();
            _storeTrayCloseInProgress = false;
            _storeTransitionOverlayActive = false;
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
            _activeStoreId = storeId;
            _storeProcessSnapshot = SnapshotProcessIds();
            _storeProcessGroupIds = new();
            _storeAttachedProcessIds = new();
            _storeAttachedWindowHandles = new();
            _storeProcessGroupRootDirectory = "";
            _storeProcessGroupExeName = "";
            _storeWindowSnapshot = SnapshotVisibleWindows();
            _storeMinimizeState = StoreMinimizeState.Opening;
            ResetStoreMinimizeGrace();
            ClearStorePendingChildWindows();
            if (string.Equals(storeId, "GOG", StringComparison.OrdinalIgnoreCase))
            {
                _gogDiagnosticLogSeen.Clear();
                ResetGogWindowLog();
            }
            _libraryKeysBeforeStore = BuildLibraryKeySet();
            _storeKeysBeforeStore = ConsumePendingStoreInstallSnapshot(storeId) ?? BuildStoreAppKeySet(storeId);
            lock (_storeLibraryMonitorLock)
                _storeKeysProcessedDuringSession = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            StartStoreLibraryMonitor(storeId);
            StartStoreChildGameDetector(storeId);
        }

        private async Task OpenStoreAsync(string storeId)
        {
            StopPostInstallStoreRuntimeWatcher();
            ResumeExecutionLockWatch();

            var store = StoreCatalog.FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase));
            if (store == null) return;

            if (IsStoreBlockedForCurrentUser(store.Id))
            {
                SendAdminPolicyBlocked("store", store.Name, store.Id);
                return;
            }

            var card = LoadStoreLaunchers().FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase));
            string heroImg = card?.HeroImage ?? "";
            string gridImg = card?.GridImage ?? "";
            string? resolvedLauncherExe = ResolveStoreLauncherExe(store.Id);

            if (string.IsNullOrWhiteSpace(resolvedLauncherExe) &&
                StoreDownloadUrls.TryGetValue(store.Id, out string? downloadUrl) &&
                !string.IsNullOrWhiteSpace(downloadUrl))
            {
                if (HasBlockingSessionForStoreDownload())
                {
                    PromptStoreDownloadBlockedBySessions(store.Id, downloadUrl, store.Name);
                    return;
                }

                await OpenStoreDownloadSiteAsync(store.Id, downloadUrl, store.Name).ConfigureAwait(false);
                return;
            }

            if (_isStoreLauncherSession)
            {
                if (string.Equals(_activeStoreId, store.Id, StringComparison.OrdinalIgnoreCase))
                {
                    if (TryRestoreStoreChildGameSession())
                        return;

                    // A Gaming App pode trocar o processo proprietario entre splash,
                    // login e janela principal. O card deve usar a mesma restauracao
                    // tardia do overlay, sem invalidar a sessao pelo PID antigo.
                    if (string.Equals(store.Id, "Xbox", StringComparison.OrdinalIgnoreCase))
                    {
                        SendGameLaunchStatus("gameLaunching", store.Name, heroImg, gridImg, "storeRestore");
                        ResumeStoreSession();
                        return;
                    }

                    if (IsActiveStoreLauncherProcessAlive())
                    {
                        SendGameLaunchStatus("gameLaunching", store.Name, heroImg, gridImg, "storeRestore");
                        ResumeStoreSession();
                        return;
                    }

                    CloseStoreSessionCompletely();
                }
                else
                {
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "storeAlreadyRunning",
                        currentStoreId = _activeStoreId
                    }));
                    return;
                }
            }

            SendGameLaunchStatus("gameLaunching", store.Name, heroImg, gridImg, "store");
            if (string.Equals(store.Id, "Xbox", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
                }
                catch { }
            }
            BeginStoreLauncherSession(store.Id);
            _storeLauncherExe = resolvedLauncherExe;

            SuspendMainUiGamepadForGameLaunch();

            if (!string.IsNullOrEmpty(_storeLauncherExe) && File.Exists(_storeLauncherExe))
            {
                _storeSessionKind = "exe";
                try
                {
                    var existing = FindRunningProcessForExe(_storeLauncherExe);
                    if (TryFindStoreWindow(store.Id, _storeLauncherExe, out var existingWindowProc, out _))
                    {
                        EnterStoreExeMode(existingWindowProc, store.Name, heroImg, gridImg);
                        return;
                    }

                    if (string.Equals(store.Id, "Xbox", StringComparison.OrdinalIgnoreCase))
                    {
                        existing?.Dispose();
                        QueueXboxStoreWindowRestore();
                        return;
                    }

                    var proc = Process.Start(new ProcessStartInfo
                    {
                        FileName = _storeLauncherExe,
                        UseShellExecute = true,
                        WorkingDirectory = Path.GetDirectoryName(_storeLauncherExe) ?? "",
                        WindowStyle = ProcessWindowStyle.Maximized
                    });

                    if (proc == null)
                    {
                        await Task.Delay(800).ConfigureAwait(false);
                        proc = FindRunningProcessForExe(_storeLauncherExe);
                    }

                    if (proc == null)
                        proc = existing;

                    if (proc != null &&
                        IsStoreMainWindowLookupAwaited(store.Id, _storeLauncherExe ?? ""))
                    {
                        EnterStoreExeMode(proc, store.Name, heroImg, gridImg);
                        return;
                    }

                    for (int i = 0; i < 20; i++)
                    {
                        var visible = FindRunningStoreProcessWithWindow(_storeLauncherExe!);
                        if (visible != null)
                        {
                            proc = visible;
                            break;
                        }

                        await Task.Delay(150).ConfigureAwait(false);
                    }

                    if (proc != null)
                    {
                        EnterStoreExeMode(proc, store.Name, heroImg, gridImg);
                        return;
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[Store] Falha ao abrir exe {store.Id}: {ex.Message}"); }
            }

            if (string.Equals(store.Id, "Xbox", StringComparison.OrdinalIgnoreCase))
            {
                _storeSessionKind = "exe";
                QueueXboxStoreWindowRestore();
                return;
            }

            _storeSessionKind = "web";
            _storeLauncherExe = null;
            await OpenWebViewInlineAsync(store.WebUrl, false, store.Name, heroImg, gridImg);
        }

        private bool TryRestoreStoreChildGameSession()
        {
            if (!_storeChildGameActive ||
                !_gameSessionActive ||
                string.IsNullOrWhiteSpace(_storeChildGameId))
            {
                return false;
            }

            var hwnd = ResolveCurrentGameWindow();
            if (hwnd != IntPtr.Zero)
            {
                _storePausedByDoorpi = true;
                _storeMouseModeActive = false;
                _storeMouseInputTemporarilyDisabled = false;
                _gameIsMinimized = false;
                _gameIsRunningAndDoorpiHidden = true;
                ClearExecutionLock();
                RestoreGameCleanly(hwnd);
                SendGameLaunchStatus("gameLaunchDone");
                SendRuntimeSessionsToUI();
                return true;
            }

            if (IsForegroundDoorpi())
                ShowExecutionLockForGame();

            SendRuntimeSessionsToUI();
            return true;
        }

        private Process? FindRunningStoreProcessWithWindow(string exePath)
        {
            try
            {
                string storeId = _activeStoreId ?? "";
                if (TryFindStoreWindow(storeId, exePath, out var storeProc, out _))
                    return storeProc;

                if (IsStoreMainWindowLookupAwaited(storeId, exePath))
                    return null;

                string name = Path.GetFileNameWithoutExtension(exePath);
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!PathsEqual(SafeProcessPath(p), exePath)) continue;
                        if (FindVisibleWindowForProcess(p.Id) != IntPtr.Zero)
                            return p;
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        private static bool IsSteamStoreWindowLookup(string storeId, string exePath)
            => string.Equals(storeId, "Steam", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(Path.GetFileNameWithoutExtension(exePath), "steam", StringComparison.OrdinalIgnoreCase);

        private static bool IsGogStoreWindowLookup(string storeId, string exePath)
            => string.Equals(storeId, "GOG", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(Path.GetFileNameWithoutExtension(exePath), "GalaxyClient", StringComparison.OrdinalIgnoreCase);

        private static bool IsStoreMainWindowLookupAwaited(string storeId, string exePath)
            => IsSteamStoreWindowLookup(storeId, exePath) ||
               IsEpicStoreId(storeId) ||
               string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(Path.GetFileNameWithoutExtension(exePath), "xboxpcapp", StringComparison.OrdinalIgnoreCase) ||
               IsRiotStoreId(storeId) ||
               IsGogStoreWindowLookup(storeId, exePath);

        private bool TryFindStoreWindow(string storeId, string exePath, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            if (string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileNameWithoutExtension(exePath), "xboxpcapp", StringComparison.OrdinalIgnoreCase))
            {
                return TryFindXboxStoreWindow(exePath, out process, out hwnd);
            }

            if (IsSteamStoreWindowLookup(storeId, exePath))
            {
                return TryFindSteamWindow(out process, out hwnd);
            }

            if (IsGogStoreId(storeId))
            {
                LogGogLauncherDiagnostics(exePath);
                return TryFindGogWindow(exePath, out process, out hwnd);
            }

            if (IsRiotStoreId(storeId))
            {
                return TryFindRiotWindow(out process, out hwnd);
            }

            if (IsEpicStoreId(storeId))
            {
                return TryFindEpicWindow(exePath, out process, out hwnd);
            }

            var running = FindRunningStoreProcessWithWindowByExeOnly(exePath);
            if (running == null)
                return TryFindGenericStoreWindowCandidate(storeId, exePath, out process, out hwnd);

            var window = FindVisibleWindowForProcess(running.Id);
            if (window == IntPtr.Zero)
                return TryFindGenericStoreWindowCandidate(storeId, exePath, out process, out hwnd);

            process = running;
            hwnd = window;
            return true;
        }

        private bool TryFindGenericStoreWindowCandidate(string storeId, string exePath, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            string storeName =
                LoadStoreLaunchers().FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase))?.Name ??
                StoreCatalog.FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase))?.Name ??
                storeId;
            string exeName = Path.GetFileNameWithoutExtension(exePath);

            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                if (!IsValidExternalAppWindow(candidateHwnd))
                    continue;

                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                int pid = (int)pidRaw;
                if (pid <= 0) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById(pid); }
                catch { continue; }

                string title = GetWindowTitle(candidateHwnd);
                string processName = SafeProcessName(candidateProcess);
                string processPath = SafeProcessPath(candidateProcess);

                int score = 0;
                if (!string.IsNullOrWhiteSpace(processPath) && File.Exists(exePath) && PathsEqual(processPath, exePath))
                    score += 120;
                if (!string.IsNullOrWhiteSpace(exeName) &&
                    string.Equals(processName, exeName, StringComparison.OrdinalIgnoreCase))
                    score += 80;
                if (WindowOrProcessMatchesAppName(candidateHwnd, candidateProcess, storeName))
                    score += 70;
                if (!_storeProcessSnapshot.Contains(pid) && !_storeWindowSnapshot.Contains(candidateHwnd))
                    score += 45;
                if (!string.IsNullOrWhiteSpace(title))
                    score += 10;

                if (score > bestScore)
                {
                    bestProcess?.Dispose();
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                    bestScore = score;
                }
                else
                {
                    candidateProcess.Dispose();
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 60)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private bool TryFindEpicWindow(string exePath, out Process process, out IntPtr hwnd, bool includeMinimized = false)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                bool minimized = IsIconic(candidateHwnd);
                if (!IsWindowVisible(candidateHwnd) || (minimized && !includeMinimized) ||
                    (!minimized && IsWindowCloaked(candidateHwnd)))
                    continue;

                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string name = SafeProcessName(candidateProcess);
                string path = SafeProcessPath(candidateProcess);
                if (!IsEpicLauncherProcess(name, path) || (!string.IsNullOrEmpty(exePath) &&
                    !PathsEqual(path, exePath)))
                {
                    candidateProcess.Dispose();
                    continue;
                }

                string windowClass = GetWindowClassNameSafe(candidateHwnd);
                bool tauri = windowClass.Equals("Tauri Window", StringComparison.OrdinalIgnoreCase);
                bool legacy = !File.Exists(Path.Combine(Path.GetDirectoryName(exePath) ?? "", "EpicGamesLauncherUpdate.exe"));
                bool legacyWindow = legacy && (minimized ? candidateHwnd == _epicLastMainWindow :
                    IsEpicRealStoreWindowSize(candidateHwnd));
                if ((!tauri && !legacyWindow) ||
                    (tauri && GetWindow(candidateHwnd, GW_OWNER) != IntPtr.Zero))
                {
                    candidateProcess.Dispose();
                    continue;
                }
                int score = tauri ? 150 : 50;
                if (!string.IsNullOrWhiteSpace(path) && PathsEqual(path, exePath)) score += 80;
                if (GetWindowRect(candidateHwnd, out RECT rect)) score += Math.Min(40, (rect.Width * rect.Height) / 50000);

                if (score > bestScore)
                {
                    bestProcess?.Dispose();
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                    bestScore = score;
                }
                else
                {
                    candidateProcess.Dispose();
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            _epicLastMainWindow = hwnd;
            return true;
        }

#if false
        // Fora do beta: Microsoft Store tem edge cases demais para loja/app/jogo UWP.
        // Guardado para retomarmos depois com launch correto e tracking de janela.
        private bool TryFindMicrosoftStoreWindow(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            try
            {
                Process? matchedProcess = null;
                IntPtr matchedHwnd = IntPtr.Zero;

                EnumWindows((candidateHwnd, _) =>
                {
                    try
                    {
                        if ((!IsWindowVisible(candidateHwnd) && !IsIconic(candidateHwnd)) ||
                            IsWindowCloaked(candidateHwnd))
                        {
                            return true;
                        }

                        string title = GetWindowTitle(candidateHwnd);
                        if (string.IsNullOrWhiteSpace(title))
                            return true;

                        bool titleMatches =
                            title.Contains("Microsoft Store", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("Loja Microsoft", StringComparison.OrdinalIgnoreCase);
                        if (!titleMatches)
                            return true;

                        GetWindowProcessId(candidateHwnd, out uint pidRaw);
                        if (pidRaw == 0)
                            return true;

                        var candidateProcess = Process.GetProcessById((int)pidRaw);
                        string processName = SafeProcessName(candidateProcess);
                        bool processMatches =
                            processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase) ||
                            processName.Equals("WinStore.App", StringComparison.OrdinalIgnoreCase);
                        if (!processMatches)
                        {
                            candidateProcess.Dispose();
                            return true;
                        }

                        matchedProcess = candidateProcess;
                        matchedHwnd = candidateHwnd;
                        return false;
                    }
                    catch { return true; }
                }, IntPtr.Zero);

                if (matchedProcess == null || matchedHwnd == IntPtr.Zero)
                    return false;

                process = matchedProcess;
                hwnd = matchedHwnd;
                return true;
            }
            catch
            {
                return false;
            }
        }
#endif

        private bool TryFindXboxStoreWindow(string exePath, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            IntPtr cachedHandle;
            int cachedProcessId;
            lock (_xboxWindowResolutionLock)
            {
                cachedHandle = _xboxStoreWindowHandle;
                cachedProcessId = _xboxStoreWindowProcessId;
            }

            Process? bestWindowOwner = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;
            bool bestIsForeground = false;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                bool isCachedWindow = candidateHwnd == cachedHandle;
                if (!TryScoreXboxStoreWindow(
                        candidateHwnd,
                        exePath,
                        isCachedWindow,
                        cachedProcessId,
                        out var candidateProcess,
                        out int score,
                        out bool isForeground))
                {
                    continue;
                }

                bool shouldReplaceBest =
                    bestWindowOwner == null ||
                    (isForeground && !bestIsForeground) ||
                    (isForeground == bestIsForeground && score > bestScore);

                if (shouldReplaceBest)
                {
                    bestWindowOwner?.Dispose();
                    bestScore = score;
                    bestWindowOwner = candidateProcess;
                    bestHwnd = candidateHwnd;
                    bestIsForeground = isForeground;
                }
                else
                {
                    candidateProcess.Dispose();
                }
            }

            if (bestWindowOwner == null || bestHwnd == IntPtr.Zero || bestScore < 90)
            {
                bestWindowOwner?.Dispose();
                lock (_xboxWindowResolutionLock)
                {
                    ClearPendingXboxWindowCandidate();
                    if (_xboxStoreWindowHandle != IntPtr.Zero && !IsWindow(_xboxStoreWindowHandle))
                    {
                        _xboxStoreWindowHandle = IntPtr.Zero;
                        _xboxStoreWindowProcessId = 0;
                    }
                }
                return false;
            }

            Interlocked.Exchange(ref _xboxLastWindowCandidateSeenTicks, DateTime.UtcNow.Ticks);

            bool candidateReady;
            bool promoted = false;
            int bestProcessId = bestWindowOwner.Id;
            long nowTicks = DateTime.UtcNow.Ticks;

            lock (_xboxWindowResolutionLock)
            {
                bool isCurrentResolvedWindow =
                    bestHwnd == _xboxStoreWindowHandle &&
                    bestProcessId == _xboxStoreWindowProcessId;

                if (isCurrentResolvedWindow)
                {
                    candidateReady = true;
                    ClearPendingXboxWindowCandidate();
                }
                else if (bestIsForeground)
                {
                    // O atalho de retorno e acionado enquanto a janela real esta em
                    // foreground. Essa e a evidencia mais forte e pode ser promovida
                    // imediatamente, mesmo que splash/login tenham existido antes.
                    candidateReady = true;
                    promoted = true;
                    ClearPendingXboxWindowCandidate();
                }
                else
                {
                    if (bestHwnd != _xboxPendingWindowHandle ||
                        bestProcessId != _xboxPendingWindowProcessId)
                    {
                        _xboxPendingWindowHandle = bestHwnd;
                        _xboxPendingWindowProcessId = bestProcessId;
                        _xboxPendingWindowSamples = 1;
                        _xboxPendingWindowFirstSeenTicks = nowTicks;
                        Debug.WriteLine(
                            $"[XboxWindow] candidato hwnd=0x{bestHwnd.ToInt64():X} pid={bestProcessId} " +
                            $"proc={SafeProcessName(bestWindowOwner)} class={GetWindowClassNameSafe(bestHwnd)} " +
                            $"title={GetWindowTitle(bestHwnd)} score={bestScore}");
                    }
                    else
                    {
                        _xboxPendingWindowSamples++;
                    }

                    candidateReady =
                        _xboxPendingWindowSamples >= 3 &&
                        nowTicks - _xboxPendingWindowFirstSeenTicks >= TimeSpan.FromMilliseconds(300).Ticks;
                    promoted = candidateReady;
                }

                if (candidateReady)
                {
                    _xboxStoreWindowHandle = bestHwnd;
                    _xboxStoreWindowProcessId = bestProcessId;
                    ClearPendingXboxWindowCandidate();
                }
            }

            if (!candidateReady)
            {
                bestWindowOwner.Dispose();
                return false;
            }

            if (promoted)
            {
                Debug.WriteLine(
                    $"[XboxWindow] promovida hwnd=0x{bestHwnd.ToInt64():X} pid={bestProcessId} " +
                    $"proc={SafeProcessName(bestWindowOwner)} class={GetWindowClassNameSafe(bestHwnd)} " +
                    $"title={GetWindowTitle(bestHwnd)} score={bestScore} foreground={bestIsForeground}");
            }

            // O processo retornado precisa ser o proprietario do HWND. Misturar o
            // XboxPcApp.exe com uma janela do ApplicationFrameHost quebra foreground,
            // restore e close porque o par PID/HWND deixa de representar a mesma UI.
            process = bestWindowOwner;
            hwnd = bestHwnd;
            return true;
        }

        private void ResetXboxStoreWindowResolution()
        {
            lock (_xboxWindowResolutionLock)
            {
                _xboxStoreWindowHandle = IntPtr.Zero;
                _xboxStoreWindowProcessId = 0;
                ClearPendingXboxWindowCandidate();
                Interlocked.Exchange(ref _xboxWindowResolutionStartedTicks, DateTime.UtcNow.Ticks);
                Interlocked.Exchange(ref _xboxLastWindowCandidateSeenTicks, 0);
                _xboxRestoreRequestId++;
            }
        }

        private void ClearPendingXboxWindowCandidate()
        {
            _xboxPendingWindowHandle = IntPtr.Zero;
            _xboxPendingWindowProcessId = 0;
            _xboxPendingWindowSamples = 0;
            _xboxPendingWindowFirstSeenTicks = 0;
        }

        private bool TryScoreXboxStoreWindow(
            IntPtr candidateHwnd,
            string exePath,
            bool isCachedWindow,
            int cachedProcessId,
            out Process process,
            out int score,
            out bool isForeground)
        {
            process = null!;
            score = 0;
            isForeground = false;

            if (candidateHwnd == IntPtr.Zero || !IsWindow(candidateHwnd))
                return false;
            if (!IsWindowVisible(candidateHwnd) && !IsIconic(candidateHwnd))
                return false;
            if (IsWindowCloaked(candidateHwnd) && !IsIconic(candidateHwnd))
                return false;
            if (!GetWindowRect(candidateHwnd, out RECT rect) || rect.Width < 320 || rect.Height < 220)
                return false;

            GetWindowProcessId(candidateHwnd, out uint pidRaw);
            if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                return false;

            try { process = Process.GetProcessById((int)pidRaw); }
            catch { return false; }

            string processName = SafeProcessName(process);
            string processPath = SafeProcessPath(process);
            string title = GetWindowTitle(candidateHwnd).Trim();
            string className = GetWindowClassNameSafe(candidateHwnd);

            bool pathMatches =
                !string.IsNullOrWhiteSpace(exePath) &&
                !string.IsNullOrWhiteSpace(processPath) &&
                PathsEqual(processPath, exePath);
            bool isXboxAppProcess =
                IsXboxMainUiProcessName(processName) ||
                IsXboxMainUiProcessName(Path.GetFileNameWithoutExtension(processPath));
            bool isGamingAppPackage =
                processPath.Contains("Microsoft.GamingApp_", StringComparison.OrdinalIgnoreCase);
            bool isFrameHost = string.Equals(processName, "applicationframehost", StringComparison.OrdinalIgnoreCase);
            bool titleLooksXbox =
                title.Contains("Xbox", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("Game Pass", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("PC Game Pass", StringComparison.OrdinalIgnoreCase);
            bool classLooksLikeAppWindow =
                className.Contains("ApplicationFrame", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("WinUIDesktop", StringComparison.OrdinalIgnoreCase) ||
                className.Contains("CoreWindow", StringComparison.OrdinalIgnoreCase);
            bool sameCachedOwner =
                isCachedWindow &&
                (cachedProcessId == 0 || cachedProcessId == (int)pidRaw);
            isForeground = IsWindowForegroundOrContainsForeground(candidateHwnd);
            bool isProcessMainWindow = false;
            try
            {
                process.Refresh();
                isProcessMainWindow = process.MainWindowHandle == candidateHwnd;
            }
            catch { }

            if (!pathMatches && !isXboxAppProcess && !(isFrameHost && (titleLooksXbox || sameCachedOwner)))
            {
                process.Dispose();
                process = null!;
                return false;
            }

            try
            {
                int exStyle = GetWindowLong(candidateHwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0 && !sameCachedOwner)
                {
                    process.Dispose();
                    process = null!;
                    return false;
                }
            }
            catch { }

            if (sameCachedOwner) score += 45;
            if (isForeground) score += 180;
            if (isProcessMainWindow) score += 90;
            if (pathMatches) score += 160;
            if (isXboxAppProcess) score += 120;
            if (isXboxAppProcess && isGamingAppPackage) score += 80;
            if (isFrameHost) score += 25;
            if (titleLooksXbox) score += 80;
            else if (!string.IsNullOrWhiteSpace(title)) score += 15;
            if (classLooksLikeAppWindow) score += 25;
            if (IsIconic(candidateHwnd)) score += 30;
            else if (IsWindowVisible(candidateHwnd)) score += 15;
            if (!IsWindowCloaked(candidateHwnd)) score += 10;
            if (rect.Width >= 900 && rect.Height >= 550) score += 30;
            else if (rect.Width >= 600 && rect.Height >= 400) score += 18;

            return true;
        }

        private Process? FindRunningStoreProcessWithWindowByExeOnly(string exePath)
        {
            try
            {
                string name = Path.GetFileNameWithoutExtension(exePath);
                foreach (var p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!PathsEqual(SafeProcessPath(p), exePath)) continue;
                        if (FindVisibleWindowForProcess(p.Id) != IntPtr.Zero)
                            return p;
                    }
                    catch { }
                }
            }
            catch { }

            return null;
        }

        private bool TryFindSteamWindow(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;
            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string processName = SafeProcessName(candidateProcess);
                bool isSteamProcess = string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase);
                bool isSteamWebHelper = string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase);
                if (!isSteamProcess && !isSteamWebHelper) continue;

                string title = GetWindowTitle(candidateHwnd);
                string className = GetWindowClassNameSafe(candidateHwnd);
                if (!IsSteamMainWindowCandidate(candidateHwnd, title, className, allowIconic: _storeLauncherWindowSeen))
                    continue;

                int score = 0;
                if (isSteamProcess) score += 45;
                if (isSteamWebHelper) score += 35;
                if (!string.IsNullOrWhiteSpace(title)) score += 25;
                if (title.Equals("Steam", StringComparison.OrdinalIgnoreCase)) score += 80;
                else if (title.Contains("Steam", StringComparison.OrdinalIgnoreCase)) score += 50;
                if (!IsIconic(candidateHwnd)) score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 45)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private bool TryFindSteamInteractiveWindow(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;
            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                if (!IsWindowVisible(candidateHwnd) || IsIconic(candidateHwnd))
                    continue;

                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string processName = SafeProcessName(candidateProcess);
                bool isSteamProcess = string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase);
                bool isSteamWebHelper = string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase);
                if (!isSteamProcess && !isSteamWebHelper) continue;

                string title = GetWindowTitle(candidateHwnd).Trim();
                string className = GetWindowClassNameSafe(candidateHwnd);
                int score = 0;

                if (isSteamProcess) score += 40;
                if (isSteamWebHelper) score += 35;
                if (!string.IsNullOrWhiteSpace(title)) score += 20;
                if (title.Contains("Steam", StringComparison.OrdinalIgnoreCase)) score += 35;
                if (string.Equals(className, "BootstrapUpdateUIClass", StringComparison.OrdinalIgnoreCase)) score += 45;
                if (title.Contains("iniciar a sessão", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("iniciando sessão", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("sessão no steam", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("signing in", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("login", StringComparison.OrdinalIgnoreCase))
                {
                    score += 45;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 35)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private bool TryFindNewSteamInteractiveWindow(HashSet<IntPtr> alreadyFocused, out IntPtr hwnd)
        {
            hwnd = IntPtr.Zero;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                if (alreadyFocused.Contains(candidateHwnd))
                    continue;

                if (!TryScoreSteamInteractiveWindow(candidateHwnd, out int score))
                    continue;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestHwnd == IntPtr.Zero || bestScore < 35)
                return false;

            hwnd = bestHwnd;
            return true;
        }

        private bool TryScoreSteamInteractiveWindow(IntPtr candidateHwnd, out int score)
        {
            score = 0;

            if (!IsWindowVisible(candidateHwnd) || IsIconic(candidateHwnd))
                return false;

            GetWindowProcessId(candidateHwnd, out uint pidRaw);
            if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                return false;

            Process candidateProcess;
            try { candidateProcess = Process.GetProcessById((int)pidRaw); }
            catch { return false; }

            string processName = SafeProcessName(candidateProcess);
            bool isSteamProcess = string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase);
            bool isSteamWebHelper = string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase);
            if (!isSteamProcess && !isSteamWebHelper)
                return false;

            string title = GetWindowTitle(candidateHwnd).Trim();
            string className = GetWindowClassNameSafe(candidateHwnd);

            if (isSteamProcess) score += 40;
            if (isSteamWebHelper) score += 35;
            if (!string.IsNullOrWhiteSpace(title)) score += 20;
            if (title.Contains("Steam", StringComparison.OrdinalIgnoreCase)) score += 35;
            if (string.Equals(className, "BootstrapUpdateUIClass", StringComparison.OrdinalIgnoreCase)) score += 45;
            if (title.Contains("iniciar a sessão", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("iniciando sessão", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("sessão no steam", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("signing in", StringComparison.OrdinalIgnoreCase) ||
                title.Contains("login", StringComparison.OrdinalIgnoreCase))
            {
                score += 45;
            }

            return score >= 35;
        }

        private bool TryFindGogWindow(string exePath, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;
            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string processName = SafeProcessName(candidateProcess);
                if (!IsGogRelatedProcessName(processName)) continue;

                string title = GetWindowTitle(candidateHwnd);
                string className = GetWindowClassNameSafe(candidateHwnd);
                if (!IsGogMainWindowCandidate(candidateHwnd, processName, title, className, allowIconic: _storeLauncherWindowSeen))
                    continue;

                int score = 0;
                if (string.Equals(processName, "GalaxyClient", StringComparison.OrdinalIgnoreCase)) score += 80;
                if (!string.IsNullOrWhiteSpace(title)) score += 20;
                if (title.Contains("GOG GALAXY", StringComparison.OrdinalIgnoreCase)) score += 90;
                if (string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase)) score += 25;
                if (!IsIconic(candidateHwnd)) score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 100)
                return false;

            process = FindRunningProcessForExe(exePath) ?? bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private bool TryFindGogInteractiveWindow(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;
            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                if (!IsWindowVisible(candidateHwnd) || IsIconic(candidateHwnd))
                    continue;

                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string processName = SafeProcessName(candidateProcess);
                if (!IsGogRelatedProcessName(processName)) continue;

                string title = GetWindowTitle(candidateHwnd).Trim();
                string className = GetWindowClassNameSafe(candidateHwnd);
                bool mainWindow = IsGogMainWindowCandidate(candidateHwnd, processName, title, className, allowIconic: false);
                int score = 0;

                if (string.Equals(processName, "GalaxyClient", StringComparison.OrdinalIgnoreCase)) score += 50;
                else score += 25;
                if (!string.IsNullOrWhiteSpace(title)) score += 20;
                if (title.Contains("GOG", StringComparison.OrdinalIgnoreCase)) score += 25;
                if (title.Contains("log in", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("login", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                    title.Contains("entrar", StringComparison.OrdinalIgnoreCase))
                {
                    score += 40;
                }
                if (mainWindow) score += 20;
                if (string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase)) score += 10;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 35)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private bool TryFindRiotWindow(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;
            Process? bestProcess = null;
            IntPtr bestHwnd = IntPtr.Zero;
            int bestScore = 0;

            foreach (var candidateHwnd in EnumerateTopLevelWindows())
            {
                if (!IsWindowVisible(candidateHwnd) && !IsIconic(candidateHwnd))
                    continue;

                GetWindowProcessId(candidateHwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) continue;

                Process candidateProcess;
                try { candidateProcess = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                string processName = SafeProcessName(candidateProcess);
                if (!IsRiotWindowProcessName(processName)) continue;

                if (!GetWindowRect(candidateHwnd, out var rect) || rect.Width < 300 || rect.Height < 240)
                    continue;

                string title = GetWindowTitle(candidateHwnd).Trim();
                string className = GetWindowClassNameSafe(candidateHwnd);
                if (!IsRiotRestorableWindowCandidate(candidateHwnd, processName, title, className, rect))
                    continue;

                int score = 0;

                if (IsRiotClientProcessName(processName)) score += 85;
                if (!string.IsNullOrWhiteSpace(title)) score += 20;
                if (title.Contains("Riot", StringComparison.OrdinalIgnoreCase)) score += 65;
                if (string.Equals(className, "Chrome_WidgetWin_1", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase))
                {
                    score += 15;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestProcess = candidateProcess;
                    bestHwnd = candidateHwnd;
                }
            }

            if (bestProcess == null || bestHwnd == IntPtr.Zero || bestScore < 55)
                return false;

            process = bestProcess;
            hwnd = bestHwnd;
            return true;
        }

        private static bool IsRiotRestorableWindowCandidate(IntPtr hwnd, string processName, string title, string className, RECT rect)
        {
            if (!IsRiotClientProcessName(processName))
                return false;

            if ((!IsWindowVisible(hwnd) && !IsIconic(hwnd)) || IsWindowCloaked(hwnd))
                return false;

            try
            {
                int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0)
                    return false;
            }
            catch { }

            if (rect.Width < 420 || rect.Height < 300)
                return false;

            return true;
        }

        private static bool IsWindowCloaked(IntPtr hwnd)
        {
            try
            {
                return DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 &&
                       cloaked != 0;
            }
            catch { return false; }
        }

        private static bool IsSteamMainWindowCandidate(IntPtr hwnd, string title, string className, bool allowIconic)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            if (!IsWindowVisible(hwnd) && !IsIconic(hwnd))
                return false;

            if (IsIconic(hwnd) && !allowIconic)
                return false;

            if (string.Equals(className, "BootstrapUpdateUIClass", StringComparison.OrdinalIgnoreCase))
                return false;

            string normalizedTitle = title?.Trim() ?? "";
            if (normalizedTitle.Contains("update", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("updating", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("atualiza", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("iniciar a sessão", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("iniciando sessão", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("sessão no steam", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("signing in", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("login", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }

        private static bool IsGogMainWindowCandidate(IntPtr hwnd, string processName, string title, string className, bool allowIconic)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            if (!IsWindowVisible(hwnd) && !IsIconic(hwnd))
                return false;

            if (IsIconic(hwnd) && !allowIconic)
                return false;

            if (!string.Equals(processName, "GalaxyClient", StringComparison.OrdinalIgnoreCase))
                return false;

            if (!string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase))
                return false;

            string normalizedTitle = title?.Trim() ?? "";
            if (string.IsNullOrWhiteSpace(normalizedTitle))
                return false;

            if (normalizedTitle.Contains("log in", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("login", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("sign in", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("entrar", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("update", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("updating", StringComparison.OrdinalIgnoreCase) ||
                normalizedTitle.Contains("atualiza", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return normalizedTitle.Contains("GOG GALAXY", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsForegroundOwnedBySteamInteractiveWindow()
        {
            if (!IsSteamStoreWindowLookup(_activeStoreId ?? "", _storeLauncherExe ?? ""))
                return false;

            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow())
                    return false;

                if (_mainWindowHandle != IntPtr.Zero &&
                    (foreground == _mainWindowHandle || IsChild(_mainWindowHandle, foreground)))
                {
                    return false;
                }

                if (!IsWindowVisible(foreground) || IsIconic(foreground))
                    return false;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                    return false;

                using var process = Process.GetProcessById((int)pidRaw);
                string processName = SafeProcessName(process);
                return string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private bool IsForegroundOwnedByGogInteractiveWindow()
        {
            if (!IsGogStoreWindowLookup(_activeStoreId ?? "", _storeLauncherExe ?? ""))
                return false;

            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow())
                    return false;

                if (_mainWindowHandle != IntPtr.Zero &&
                    (foreground == _mainWindowHandle || IsChild(_mainWindowHandle, foreground)))
                {
                    return false;
                }

                if (!IsWindowVisible(foreground) || IsIconic(foreground))
                    return false;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                    return false;

                using var process = Process.GetProcessById((int)pidRaw);
                return IsGogRelatedProcessName(SafeProcessName(process));
            }
            catch { return false; }
        }

        private static string GetWindowClassNameSafe(IntPtr hwnd)
        {
            try
            {
                var buffer = new StringBuilder(256);
                int len = GetClassName(hwnd, buffer, buffer.Capacity);
                return len > 0 ? buffer.ToString() : "";
            }
            catch { return ""; }
        }

        private void EnterStoreExeMode(Process proc, string appName, string heroImg, string gridImg, bool showLaunchOverlay = true)
        {
            string url = _storeLauncherExe ?? appName;
            var store = LoadStoreLaunchers().FirstOrDefault(s =>
                string.Equals(s.Id, _activeStoreId, StringComparison.OrdinalIgnoreCase));
            if (!_storeMouseModeInitialized)
            {
                _storeMouseModeRequested = ShouldStartMouseMode(store);
                _storeMouseModeInitialized = true;
            }
            bool startMouseMode = _storeMouseModeRequested;

            _storeLauncherWatcherCts?.Cancel();
            _storeLauncherWatcherCts = new CancellationTokenSource();
            _storeLauncherProcess = proc;
            InitializeStoreLauncherProcessGroup(proc);
            if (!string.IsNullOrWhiteSpace(_storeLauncherExe))
            {
                try
                {
                    bool firstWindowSeen = !_storeLauncherWindowSeen;
                    bool hasStoreWindow = TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out _, out _);
                    _storeLauncherWindowSeen = _storeLauncherWindowSeen || hasStoreWindow;
                    if (firstWindowSeen && hasStoreWindow)
                        DelayStoreMinimizeAvailability();
                }
                catch { }
            }
            _storePausedByDoorpi = false;
            _storeMouseModeRequested = startMouseMode;
            _storeGamepadDisabled = !startMouseMode;
            _storeMouseModeActive = startMouseMode;
            _storeMouseInputTemporarilyDisabled = false;
            int sessionId = Interlocked.Increment(ref _storeSessionId);
            var watcherCts = _storeLauncherWatcherCts;
            var watcherToken = watcherCts?.Token ?? CancellationToken.None;

            if (showLaunchOverlay)
                SendGameLaunchStatus("gameLaunching", appName, heroImg, gridImg, "store");
            else
                SendGameLaunchStatus("gameLaunchDone");
            _ = Task.Run(async () =>
            {
                await TryMaximizeExternalWindowAsync(
                    proc,
                    url,
                    requireControllerActive: false,
                    token: watcherToken).ConfigureAwait(false);
                if (!watcherToken.IsCancellationRequested && showLaunchOverlay)
                    SendGameLaunchStatus("gameLaunchDone");
            });

            StartStoreLauncherWatcher(proc, appName, sessionId, watcherToken);
            EnsureStoreShortcutThread(sessionId);

            if (startMouseMode)
            {
                Dispatcher.Invoke(() =>
                {
                    while (ShowCursor(true) < 0) { }
                    _mainScreenMouseVisible = true;
                    CenterCursorOnScreen();
                    UpdateHoverStateInWebView();
                });
                EnsureStoreControllerThread(sessionId);
            }
            SendRuntimeSessionsToUI();
        }

        private void StartStoreLauncherWatcher(Process proc, string appName, int sessionId, CancellationToken token)
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    int missingWindowCount = 0;
                    DateTime? epicHandoffSince = null;

                    while (!token.IsCancellationRequested &&
                           _isStoreLauncherSession &&
                           _storeSessionId == sessionId)
                    {
                        bool watchingXbox = string.Equals(
                            _activeStoreId,
                            "Xbox",
                            StringComparison.OrdinalIgnoreCase);

                        if (_gameSessionActive &&
                            string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
                        {
                            await Task.Delay(250, token).ConfigureAwait(false);
                            continue;
                        }

                        if (_storePausedByDoorpi || IsStoreChildGameBlockingStoreControls())
                        {
                            if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
                                    {
                                        CloseStoreSessionCompletely();
                                    }
                                });
                                return;
                            }

                            await Task.Delay(250, token).ConfigureAwait(false);
                            continue;
                        }

                        if (!watchingXbox)
                            CaptureStoreAttachedSessionArtifacts();

                        if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
                                {
                                    CloseStoreSessionCompletely();
                                }
                            });
                            return;
                        }

                        bool processAlive = IsActiveStoreLauncherProcessAlive();
                        if (!processAlive)
                        {
                            if (IsEpicStoreId(_activeStoreId) && !string.IsNullOrEmpty(_storeLauncherExe))
                            {
                                epicHandoffSince ??= DateTime.UtcNow;
                                if (HasEpicMaintenanceProcess(_storeLauncherExe)) epicHandoffSince = DateTime.UtcNow;
                                if (DateTime.UtcNow - epicHandoffSince.Value < TimeSpan.FromSeconds(3))
                                {
                                    await Task.Delay(300, token).ConfigureAwait(false);
                                    continue;
                                }
                            }
                            Dispatcher.Invoke(CloseStoreSessionCompletely);
                            return;
                        }
                        epicHandoffSince = null;

                        bool hasVisibleWindow = false;
                        try
                        {
                            if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                                TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out var visibleProc, out _))
                            {
                                _storeLauncherProcess = visibleProc;
                                hasVisibleWindow = true;
                                bool firstWindowSeen = !_storeLauncherWindowSeen;
                                _storeLauncherWindowSeen = true;
                                if (firstWindowSeen)
                                    DelayStoreMinimizeAvailability();
                                Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
                                Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
                                missingWindowCount = 0;
                            }
                        }
                        catch { }

                        if (!hasVisibleWindow)
                        {
                            if (watchingXbox)
                            {
                                // No handoff login -> principal nao cria estado de
                                // execucao intermediario. A proxima iteracao encontra
                                // a nova janela ou encerra a sessao apos a grace curta.
                                await Task.Delay(200, token).ConfigureAwait(false);
                                continue;
                            }

                            bool waitingForLauncherMainWindow =
                                IsStoreMainWindowLookupAwaited(_activeStoreId ?? "", _storeLauncherExe ?? "") &&
                                !_storeLauncherWindowSeen;

                            if (_storeLauncherWindowSeen)
                            {
                                missingWindowCount++;
                                if (missingWindowCount >= 2)
                                {
                                    Dispatcher.Invoke(FinalizeStoreTraySession);
                                    if (!_isStoreLauncherSession || _storeSessionId != sessionId)
                                        return;
                                    missingWindowCount = 0;
                                }
                            }
                            else
                            {
                                missingWindowCount = 0;
                            }

                            if (waitingForLauncherMainWindow)
                            {
                                await Task.Delay(300, token).ConfigureAwait(false);
                                continue;
                            }

                            if (!IsForegroundDoorpi())
                            {
                                await Task.Delay(300, token).ConfigureAwait(false);
                                continue;
                            }

                            Dispatcher.Invoke(() =>
                            {
                                if (!_isStoreLauncherSession ||
                                    _storePausedByDoorpi ||
                                    IsStoreChildGameBlockingStoreControls() ||
                                    !IsActiveStoreLauncherProcessAlive())
                                {
                                    return;
                                }

                                if (_storeLauncherWindowSeen && !HasActiveStoreLauncherWindow())
                                    FinalizeStoreTraySession();
                                else
                                    ShowExecutionLockForStore();
                            });
                        }
                        else if (hasVisibleWindow)
                        {
                            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
                            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
                            missingWindowCount = 0;
                        }

                        if (watchingXbox)
                        {
                            _storeMinimizeState = hasVisibleWindow
                                ? StoreMinimizeState.StoreValid
                                : StoreMinimizeState.Opening;
                        }
                        else
                        {
                            RefreshStoreMinimizeState(hasVisibleWindow);
                        }

                        if (!IsForegroundDoorpi() &&
                            (_executionLockActive ||
                             _storeControllerThread?.IsAlive != true ||
                             (!_storeGamepadDisabled && !_storeMouseModeActive)))
                        {
                            Dispatcher.Invoke(ReactivateStoreControlsForForeground);
                        }

                        await Task.Delay(300, token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Debug.WriteLine("[Store] Watcher launcher: " + ex.Message); }
            }, token);
        }

        private void MinimizeStoreSessionAndShowMenu()
        {
            if (!_isStoreLauncherSession) return;

            bool isWebStore = string.Equals(_storeSessionKind, "web", StringComparison.OrdinalIgnoreCase);
            IntPtr storeHwnd = IntPtr.Zero;
            if (isWebStore)
            {
                if (_storePausedByDoorpi || !IsForegroundOwnedByActiveWebApp()) return;
            }
            else if (!TryGetForegroundActiveStoreMainWindow(out storeHwnd))
            {
                return;
            }

            _storePausedByDoorpi = true;
            _storeMouseModeActive = false;
            _storeMouseInputTemporarilyDisabled = false;

           
            _mainUiGamepadSuspendedForGame = false;
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks, 0);

            SuspendExecutionLockWatch();

            if (isWebStore)
            {
                try
                {
                    if (_webAppWindow != null)
                        _webAppWindow.WindowState = System.Windows.WindowState.Minimized;
                }
                catch { }
            }
            else if (storeHwnd != IntPtr.Zero)
            {
                ShowWindow(storeHwnd, 6);
            }

            SendGameLaunchStatus("gameLaunchDone");

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                FocusDoorpiKeepSession();
                webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"hideStoreSessionMenu\"}");
                webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"storeSessionReturnedToDoorpi\"}");
            });
            SendRuntimeSessionsToUI();
        }

        private static void MinimizeProcessWindows(Process proc)
        {
            try
            {
                EnumWindows((hWnd, _) =>
                {
                    GetWindowProcessId(hWnd, out uint pid);
                    if (pid != (uint)proc.Id || !IsWindowVisible(hWnd)) return true;
                    if (GetWindowTextLength(hWnd) <= 0) return true;
                    ShowWindow(hWnd, 6);
                    return true;
                }, IntPtr.Zero);
            }
            catch { }
        }

        private void ResumeStoreSession()
        {
            ResumeExecutionLockWatch();

            if (!_isStoreLauncherSession) return;
            if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
            {
                CloseStoreSessionCompletely();
                return;
            }

            bool restoreFromEpicTrayGrace = IsEpicTrayGraceActive();
            if (restoreFromEpicTrayGrace)
            {
                CancelEpicTrayGrace();
                Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks,
                    DateTime.UtcNow.AddSeconds(12).Ticks);
            }

            if (_gameSessionActive &&
                string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (_storeChildGameActive && _gameSessionActive && !_gameIsMinimized) return;

            _storePausedByDoorpi = false;
            ClearExecutionLock();

            Dispatcher.Invoke(() =>
                webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"hideStoreSessionMenu\"}"));
            SendRuntimeSessionsToUI();

            if (_storeSessionKind == "web")
            {
                Dispatcher.Invoke(() =>
                {
                    if (_webAppWindow != null)
                    {
                        _webAppWindow.WindowState = System.Windows.WindowState.Maximized;
                        _webAppWindow.Activate();
                        _ytWebView?.Focus();
                    }
                    StartMediaControllerMode();
                });
                return;
            }

            if (string.Equals(_activeStoreId, "Xbox", StringComparison.OrdinalIgnoreCase))
            {
                QueueXboxStoreWindowRestore();
                return;
            }

            if (IsEpicStoreId(_activeStoreId) && !string.IsNullOrWhiteSpace(_storeLauncherExe))
            {
                _ = ResumeEpicStoreWindowAsync(_storeLauncherExe, _storeSessionId);
                return;
            }

            Process? proc = _storeLauncherProcess;
            if (proc == null || SafeHasExited(proc))
            {
                if (!string.IsNullOrEmpty(_storeLauncherExe))
                    proc = FindRunningProcessForExe(_storeLauncherExe);
            }

            if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out var storeWindowProc, out var storeWindowHwnd))
            {
                RestoreStoreWindow(storeWindowProc, storeWindowHwnd);
                return;
            }

            if (proc != null && !SafeHasExited(proc))
            {
                IntPtr hwnd = FindVisibleWindowForProcess(proc.Id);
                if (hwnd == IntPtr.Zero)
                {
                    foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(_storeLauncherExe ?? "")))
                    {
                        hwnd = FindVisibleWindowForProcess(p.Id);
                        if (hwnd != IntPtr.Zero) { proc = p; break; }
                    }
                }

                if (hwnd != IntPtr.Zero)
                {
                    RestoreStoreWindow(proc, hwnd);
                    return;
                }

                if (IsActiveStoreLauncherProcessAlive())
                {
                    if (string.Equals(_activeStoreId, "Steam", StringComparison.OrdinalIgnoreCase))
                    {
                        _ = ResumeSteamStoreWindowAsync();
                        return;
                    }

                    if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                        TryRestoreStoreLauncherWindowWithFallbacks(out var restoredProc, out var restoredHwnd))
                    {
                        RestoreStoreWindow(restoredProc, restoredHwnd);
                        return;
                    }

                    SendRuntimeSessionsToUI();
                    if (IsForegroundDoorpi())
                        ShowExecutionLockForStore();
                    return;
                }
            }

            if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                TryRestoreStoreLauncherWindowWithFallbacks(out var fallbackProc, out var fallbackHwnd))
            {
                RestoreStoreWindow(fallbackProc, fallbackHwnd);
                return;
            }

            CloseStoreSessionCompletely();
        }

        private void QueueXboxStoreWindowRestore()
        {
            int requestId;
            lock (_xboxWindowResolutionLock)
                requestId = ++_xboxRestoreRequestId;

            _ = ResumeXboxStoreWindowAsync(_storeSessionId, requestId);
        }

        private async Task ResumeXboxStoreWindowAsync(int sessionId, int requestId)
        {
            bool RequestIsCurrent()
            {
                lock (_xboxWindowResolutionLock)
                {
                    return requestId == _xboxRestoreRequestId &&
                           _isStoreLauncherSession &&
                           _storeSessionId == sessionId &&
                           string.Equals(_activeStoreId, "Xbox", StringComparison.OrdinalIgnoreCase);
                }
            }

            bool TryRestoreResolvedWindow()
            {
                if (!RequestIsCurrent())
                    return true;

                if (!TryFindXboxStoreWindow(_storeLauncherExe ?? "", out var xboxProcess, out var xboxHwnd))
                    return false;

                bool restored = false;
                Dispatcher.Invoke(() =>
                {
                    if (!RequestIsCurrent() || !IsWindow(xboxHwnd))
                        return;

                    RestoreStoreWindow(xboxProcess, xboxHwnd);
                    restored = true;
                });

                if (!restored)
                    xboxProcess.Dispose();
                return restored || !RequestIsCurrent();
            }

            try
            {
                if (TryRestoreResolvedWindow())
                    return;

                RequestXboxMainWindow();

                for (int attempt = 0; attempt < 80; attempt++)
                {
                    await Task.Delay(125).ConfigureAwait(false);
                    if (!RequestIsCurrent())
                        return;

                    if (TryRestoreResolvedWindow())
                        return;

                    // Alguns builds da Gaming App ignoram o primeiro protocolo
                    // enquanto ainda reconstroem a janela depois do minimize.
                    if (attempt == 23)
                        RequestXboxMainWindow();
                }

                Debug.WriteLine(
                    $"[XboxWindow] timeout de restore session={sessionId} " +
                    $"cached=0x{_xboxStoreWindowHandle.ToInt64():X} pid={_xboxStoreWindowProcessId}");

                Dispatcher.Invoke(() =>
                {
                    if (!RequestIsCurrent())
                        return;

                    SendGameLaunchStatus("gameLaunchDone");
                    SendRuntimeSessionsToUI();
                    if (IsForegroundDoorpi())
                        ShowExecutionLockForStore();
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[XboxWindow] Falha no restore aguardado: " + ex.Message);
                Dispatcher.Invoke(() =>
                {
                    if (!RequestIsCurrent())
                        return;

                    SendGameLaunchStatus("gameLaunchDone");
                    SendRuntimeSessionsToUI();
                    if (IsForegroundDoorpi())
                        ShowExecutionLockForStore();
                });
            }
        }

        private Process? StartStoreLauncherExecutable(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return null;

            try
            {
                return Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? "",
                    WindowStyle = ProcessWindowStyle.Maximized
                });
            }
            catch { return null; }
        }

        private bool WaitForStoreLauncherWindow(int attempts, int delayMs, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                return false;

            for (int i = 0; i < attempts; i++)
            {
                if (!_isStoreLauncherSession)
                    return false;

                if (TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out process, out hwnd) &&
                    hwnd != IntPtr.Zero)
                {
                    return true;
                }

                Thread.Sleep(delayMs);
            }

            return false;
        }

        private bool TryRestoreStoreLauncherWindowWithFallbacks(out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                return false;

            if (WaitForStoreLauncherWindow(1, 1, out process, out hwnd))
                return true;

            bool processAlive = IsActiveStoreLauncherProcessAlive();
            if (processAlive)
            {
                StartStoreLauncherExecutable(_storeLauncherExe);
                if (WaitForStoreLauncherWindow(24, 125, out process, out hwnd))
                    return true;
            }

            if (File.Exists(_storeLauncherExe))
            {
                try { KillLauncherProcessTree(_storeLauncherExe); } catch { }
                Thread.Sleep(250);

                var relaunched = StartStoreLauncherExecutable(_storeLauncherExe);
                if (relaunched != null)
                    _storeLauncherProcess = relaunched;

                if (WaitForStoreLauncherWindow(32, 125, out process, out hwnd))
                    return true;
            }

            return false;
        }

        private void RestoreStoreWindow(Process proc, IntPtr hwnd)
        {
            _storeLauncherProcess = proc;
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
            ShowWindow(hwnd, 3);
            FocusExternalWindow(hwnd);

            var card = LoadStoreLaunchers().FirstOrDefault(s => s.Id == _activeStoreId);
            EnterStoreExeMode(proc, card?.Name ?? "Loja", card?.HeroImage ?? "", card?.GridImage ?? "", showLaunchOverlay: false);
            ReactivateStoreControlsForForeground();
            ApplyGogRestoreInputFixIfNeeded(hwnd);
        }

        private static bool IsGogStoreId(string? storeId)
            => string.Equals(storeId, "GOG", StringComparison.OrdinalIgnoreCase);

        private static bool IsEpicStoreId(string? storeId)
            => string.Equals(storeId, "Epic", StringComparison.OrdinalIgnoreCase);

        private static readonly string[] EpicMaintenanceNames =
            { "EpicGamesLauncherUpdate", "EpicGamesLauncherSetup", "EpicGamesLauncherMigrate" };

        private static bool IsEpicMaintenanceProcess(string name)
            => EpicMaintenanceNames.Contains(name, StringComparer.OrdinalIgnoreCase);

        private static bool HasEpicMaintenanceProcess(string launcherExe)
        {
            string? directory = Path.GetDirectoryName(launcherExe);
            if (string.IsNullOrEmpty(directory)) return false;
            foreach (string name in EpicMaintenanceNames)
            {
                bool matched = false;
                foreach (var process in Process.GetProcessesByName(name))
                {
                    using (process)
                        matched |= PathsEqual(SafeProcessPath(process), Path.Combine(directory, name + ".exe"));
                }
                if (matched) return true;
            }
            return false;
        }

        private static bool IsEpicLauncherProcess(string name, string path)
        {
            return string.Equals(name, "EpicGamesLauncher", StringComparison.OrdinalIgnoreCase) ||
                   (!string.IsNullOrWhiteSpace(path) &&
                    string.Equals(Path.GetFileName(path), "EpicGamesLauncher.exe", StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsEpicRealStoreWindowSize(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out RECT rect))
                return false;

            // A Epic usa uma janela pequena de updater/bootstrap com o proprio
            // EpicGamesLauncher.exe. So promovemos para loja quando a janela ja
            // tem porte de client real.
            return rect.Width >= 700 && rect.Height >= 420;
        }

        private static bool IsRiotStoreId(string? storeId)
            => string.Equals(storeId, "Riot", StringComparison.OrdinalIgnoreCase);

        private void LogGogLauncherDiagnostics(string exePath)
        {
            try
            {
                var processNames = SnapshotProcessNamesById();

                EnumWindows((candidateHwnd, _) =>
                {
                    try
                    {
                        if (candidateHwnd == IntPtr.Zero ||
                            candidateHwnd == _mainWindowHandle ||
                            candidateHwnd == GetShellWindow())
                        {
                            return true;
                        }

                        GetWindowProcessId(candidateHwnd, out uint pidRaw);
                        if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                            return true;

                        if (!processNames.TryGetValue((int)pidRaw, out var exeName) ||
                            !IsGogRelatedProcessName(exeName))
                            return true;

                        string processName = Path.GetFileNameWithoutExtension(exeName);
                        string title = GetWindowTitle(candidateHwnd);
                        string className = GetWindowClassNameSafe(candidateHwnd);
                        bool visible = IsWindowVisible(candidateHwnd);
                        bool iconic = IsIconic(candidateHwnd);
                        bool hasRect = GetWindowRect(candidateHwnd, out var rect);
                        int width = hasRect ? rect.Width : 0;
                        int height = hasRect ? rect.Height : 0;
                        bool hasTitle = !string.IsNullOrWhiteSpace(title);
                        string relation = GetGogProcessRelation(exeName, exePath);

                        bool mainProcess = string.Equals(processName, "GalaxyClient", StringComparison.OrdinalIgnoreCase);
                        bool accepted = IsGogMainWindowCandidate(candidateHwnd, processName, title, className, allowIconic: false);
                        string reason =
                            accepted ? "accepted" :
                            !visible && !iconic ? "hidden" :
                            !mainProcess ? "related-process" :
                            !hasTitle ? "no-title" :
                            !string.Equals(className, "Chrome_WidgetWin_0", StringComparison.OrdinalIgnoreCase) ? "non-main-class" :
                            title.Contains("log in", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("login", StringComparison.OrdinalIgnoreCase) ||
                            title.Contains("sign in", StringComparison.OrdinalIgnoreCase) ? "login-window" :
                            !title.Contains("GOG GALAXY", StringComparison.OrdinalIgnoreCase) ? "non-main-title" :
                            width < 320 || height < 220 ? "small-window" :
                            "rejected";

                        string rectText = hasRect
                            ? $"{rect.Left},{rect.Top},{rect.Right},{rect.Bottom}"
                            : "unknown";
                        string sizeText = hasRect ? $"{width}x{height}" : "unknown";
                        string hwndText = $"0x{candidateHwnd.ToInt64():X}";
                        string key = $"win|{hwndText}|{pidRaw}|{processName}|{className}|{title}|{visible}|{iconic}|{rectText}|{accepted}|{reason}";

                        if (_gogDiagnosticLogSeen.Add(key))
                        {
                            WriteGogWindowLog(
                                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] gog accepted={accepted} reason={reason} hwnd={hwndText} pid={pidRaw} process=\"{LogValue(processName)}\" relation=\"{LogValue(relation)}\" class=\"{LogValue(className)}\" title=\"{LogValue(title)}\" visible={visible} iconic={iconic} rect={rectText} size={sizeText}");
                        }
                    }
                    catch { }

                    return true;
                }, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[GOG] Diagnóstico: " + ex.Message);
            }
        }

        private Dictionary<int, string> SnapshotProcessNamesById()
        {
            var result = new Dictionary<int, string>();
            IntPtr snapshot = IntPtr.Zero;

            try
            {
                snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (snapshot == IntPtr.Zero || snapshot == INVALID_HANDLE_VALUE)
                    return result;

                var entry = new PROCESSENTRY32 { dwSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<PROCESSENTRY32>() };
                if (!Process32FirstW(snapshot, ref entry))
                    return result;

                do
                {
                    if (entry.th32ProcessID <= int.MaxValue &&
                        !string.IsNullOrWhiteSpace(entry.szExeFile))
                    {
                        result[(int)entry.th32ProcessID] = entry.szExeFile;
                    }
                }
                while (Process32NextW(snapshot, ref entry));
            }
            catch { }
            finally
            {
                if (snapshot != IntPtr.Zero && snapshot != INVALID_HANDLE_VALUE)
                {
                    try { CloseHandle(snapshot); } catch { }
                }
            }

            return result;
        }

        private static bool IsGogRelatedProcessName(string exeName)
        {
            var name = Path.GetFileNameWithoutExtension(exeName);
            return name.Contains("galaxy", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("gog", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRiotRelatedProcessName(string exeName)
        {
            var name = Path.GetFileNameWithoutExtension(exeName);
            return name.Equals("RiotClientServices", StringComparison.OrdinalIgnoreCase) ||
                   IsRiotClientProcessName(name);
        }

        private static bool IsRiotServiceProcessName(string exeName)
        {
            var name = Path.GetFileNameWithoutExtension(exeName);
            return name.Equals("RiotClientServices", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsRiotRestorableClientProcessName(string exeName)
        {
            return IsRiotClientProcessName(exeName);
        }

        private static bool IsRiotWindowProcessName(string exeName)
        {
            return IsRiotClientProcessName(exeName);
        }

        private static bool IsRiotClientProcessName(string exeName)
        {
            var name = Path.GetFileNameWithoutExtension(exeName);
            return name.Equals("Riot Client", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetGogProcessRelation(string exeName, string exePath)
        {
            string launcherExe = "";
            try { launcherExe = Path.GetFileName(exePath); } catch { }

            if (!string.IsNullOrWhiteSpace(launcherExe) &&
                string.Equals(exeName, launcherExe, StringComparison.OrdinalIgnoreCase))
                return "launcher-exe-name";

            return "process-name";
        }

        private void ResetGogWindowLog()
        {
#if !DEBUG
            return;
#else
            try
            {
                File.WriteAllText(GetGogWindowLogPath(), "", Encoding.UTF8);
            }
            catch { }
#endif
        }

        private string GetGogWindowLogPath()
        {
            var dir = DoorpiPaths.LogsFolder;
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "gog-windows.log");
        }

        private void WriteGogWindowLog(string line)
        {
#if !DEBUG
            return;
#else
            try
            {
                Debug.WriteLine("[GogWindow] " + line);
                File.AppendAllText(GetGogWindowLogPath(), line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
#endif
        }

        private static string LogValue(string? value)
            => (value ?? "").Replace("\"", "'");

        private void ApplyGogRestoreInputFixIfNeeded(IntPtr hwnd)
        {
            if (!IsGogStoreId(_activeStoreId) || hwnd == IntPtr.Zero)
                return;

            bool sendBackInput = _gogBackInputPendingOnStoreResume;
            _gogBackInputPendingOnStoreResume = false;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(260).ConfigureAwait(false);

                    if (!_isStoreLauncherSession ||
                        !IsGogStoreId(_activeStoreId) ||
                        !IsWindow(hwnd))
                    {
                        return;
                    }

                    Dispatcher.Invoke(() =>
                    {
                        if (GetWindowRect(hwnd, out var rect) && rect.Width > 0 && rect.Height > 0)
                        {
                            int clickX = Math.Min(rect.Right - 24, rect.Left + 36);
                            int clickY = Math.Max(rect.Top + 24, rect.Bottom - 96);
                            SetCursorPos(clickX, clickY);
                            mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                            mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                        }
                    });

                    if (!sendBackInput)
                        return;

                    await Task.Delay(420).ConfigureAwait(false);

                    if (!_isStoreLauncherSession ||
                        !IsGogStoreId(_activeStoreId) ||
                        !IsWindow(hwnd))
                    {
                        return;
                    }

                    mouse_event(MOUSEEVENTF_XDOWN, 0, 0, XBUTTON1, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_XUP, 0, 0, XBUTTON1, UIntPtr.Zero);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[GOG] Ajuste de restore: " + ex.Message);
                }
            });
        }

        private async Task ResumeSteamStoreWindowAsync()
        {
            try
            {
                RequestSteamMainWindow();

                for (int i = 0; i < 20; i++)
                {
                    await Task.Delay(100).ConfigureAwait(false);
                    if (!_isStoreLauncherSession ||
                        !string.Equals(_activeStoreId, "Steam", StringComparison.OrdinalIgnoreCase) ||
                        string.IsNullOrWhiteSpace(_storeLauncherExe))
                    {
                        return;
                    }

                    if (TryFindSteamWindow(out var steamProc, out var steamHwnd))
                    {
                        Dispatcher.Invoke(() =>
                        {
                            if (!_isStoreLauncherSession ||
                                !string.Equals(_activeStoreId, "Steam", StringComparison.OrdinalIgnoreCase))
                            {
                                return;
                            }

                            RestoreStoreWindow(steamProc, steamHwnd);
                            SendRuntimeSessionsToUI();
                        });
                        return;
                    }
                }

                Dispatcher.Invoke(() =>
                {
                    SendRuntimeSessionsToUI();
                    if (IsForegroundDoorpi())
                        ShowExecutionLockForStore();
                });
            }
            catch (Exception ex) { Debug.WriteLine("[Store] Retomar Steam: " + ex.Message); }
        }

        private static void RequestSteamMainWindow()
        {
            try
            {
                Process.Start(new ProcessStartInfo("steam://open/main")
                {
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private static void RequestXboxMainWindow()
        {
            try
            {
                Process.Start(new ProcessStartInfo("msxbox://")
                {
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private async Task ResumeEpicStoreWindowAsync(string exePath, int sessionId)
        {
            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, DateTime.UtcNow.AddSeconds(12).Ticks);
            for (int attempt = 0; attempt < 60; attempt++)
            {
                if (!_isStoreLauncherSession || _storeSessionId != sessionId || _storePausedByDoorpi ||
                    IsStoreChildGameBlockingStoreControls()) return;
                if (TryFindEpicWindow(exePath, out var process, out var hwnd, includeMinimized: true))
                {
                    RestoreStoreWindow(process, hwnd);
                    return;
                }
                if (attempt == 0) RequestEpicMainWindow(exePath);
                await Task.Delay(150);
            }
            if (_storeSessionId == sessionId && _isStoreLauncherSession)
            {
                SendGameLaunchStatus("gameLaunchDone");
                ShowExecutionLockForStore();
            }
        }

        private static void RequestEpicMainWindow(string? exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return;

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(exePath) ?? ""
                });
            }
            catch { }
        }

        private void ReactivateStoreControlsForForeground()
        {
            if (!_isStoreLauncherSession || _storePausedByDoorpi || IsStoreChildGameBlockingStoreControls())
                return;
            if (_gameSessionActive &&
                string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var store = LoadStoreLaunchers().FirstOrDefault(s =>
                string.Equals(s.Id, _activeStoreId, StringComparison.OrdinalIgnoreCase));
            if (!_storeMouseModeInitialized)
            {
                _storeMouseModeRequested = ShouldStartMouseMode(store);
                _storeMouseModeInitialized = true;
            }

            _storeGamepadDisabled = !_storeMouseModeRequested;
            _storeMouseModeActive = _storeMouseModeRequested;
            _storeMouseInputTemporarilyDisabled = false;
            EnsureStoreShortcutThread(_storeSessionId);

            if (_storeMouseModeRequested)
            {
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                EnsureStoreControllerThread(_storeSessionId);
            }

            SendRuntimeSessionsToUI();
        }

        public void CloseStoreSessionCompletely()
        {
            if (!_isStoreLauncherSession) return;

            EndStoreTransitionOverlay();
            SendGameLaunchStatus("gameLaunchDone");

            var snapshot = _libraryKeysBeforeStore;
            var storeSnapshot = _storeKeysBeforeStore;
            string? storeId = _activeStoreId;
            string? exe = _storeLauncherExe;
            bool wasWeb = _storeSessionKind == "web";
            bool hadStoreChildGame = _storeChildGameActive;
            bool closingEpic = !wasWeb && IsEpicStoreId(storeId) && !string.IsNullOrWhiteSpace(exe);
            if (closingEpic && !StopEpicLauncher(exe!))
            {
                ShowExecutionLockForStore();
                return;
            }
            bool shouldKillRiotClient =
                IsRiotStoreId(storeId) &&
                !hadStoreChildGame &&
                !IsLockedGameProcessAlive() &&
                !IsPendingLaunchProcessAlive();
            var capturedAttachedWindows = !wasWeb && !closingEpic
                ? GetStoreAttachedWindowsForClose()
                : new HashSet<IntPtr>();
            var capturedStoreProcessIds = !wasWeb && !closingEpic
                ? GetStoreLauncherProcessIdsForClose()
                : new HashSet<int>();
            bool closingXboxStore = string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase);
            IntPtr capturedXboxWindow = closingXboxStore
                ? _xboxStoreWindowHandle
                : IntPtr.Zero;
            if (closingXboxStore)
            {
                capturedStoreProcessIds.RemoveWhere(pid =>
                {
                    try
                    {
                        using var candidate = Process.GetProcessById(pid);
                        return !IsXboxMainUiProcessName(SafeProcessName(candidate));
                    }
                    catch { return false; }
                });
            }
            StopStoreLibraryMonitor();
            StopStoreChildGameDetector();
            try { _storeLauncherWatcherCts?.Cancel(); } catch { }
            _storeLauncherWatcherCts?.Dispose();
            _storeLauncherWatcherCts = null;
            if (hadStoreChildGame)
            {
                CommitActiveSession();
                ClearGameWindowSession();
            }
            _storeChildGameActive = false;
            _storeChildGameStoreId = "";
            _storeChildGameId = "";
            _storeAttachedProcessIds.Clear();
            _storeAttachedWindowHandles.Clear();
            ClearStorePendingChildWindows();
            _storeGamepadDisabled = false;
            _storeMouseModeRequested = false;
            _storeMouseModeActive = false;
            _storeMouseModeInitialized = false;
            _storeMouseInputTemporarilyDisabled = false;
            _storeMinimizeState = StoreMinimizeState.Opening;
            ResetStoreMinimizeGrace();
            _storeLauncherWindowSeen = false;
            ResetXboxStoreWindowResolution();
            _storeTransitionOverlayActive = false;
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
            _storeLauncherProcess = null;
            _storeSessionId++;
            ClearExecutionLock();

            _isStoreLauncherSession = false;
            _storePausedByDoorpi = false;
            _storeLauncherExe = null;
            _storeSessionKind = "";
            _activeStoreId = null;
            _libraryKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
            _storeKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
            _storeProcessSnapshot = new();
            _storeProcessGroupIds = new();
            _storeAttachedProcessIds = new();
            _storeAttachedWindowHandles = new();
            _storeProcessGroupRootDirectory = "";
            _storeProcessGroupExeName = "";
            _storeWindowSnapshot = new();

            if (wasWeb)
                Dispatcher.Invoke(() => CloseYouTubeInline(skipStoreCompletion: true));
            else
            {
                if ((!closingEpic && !string.IsNullOrEmpty(exe)) || shouldKillRiotClient || closingXboxStore)
                {
                    _ = Task.Run(() =>
                    {
                        if (capturedXboxWindow != IntPtr.Zero && IsWindow(capturedXboxWindow))
                        {
                            try { PostMessage(capturedXboxWindow, WM_CLOSE, IntPtr.Zero, IntPtr.Zero); }
                            catch { }
                        }
                        try { CloseStoreAttachedWindows(capturedAttachedWindows); } catch { }
                        if (!string.IsNullOrEmpty(exe))
                            KillLauncherProcessTree(exe, capturedStoreProcessIds);
                        if (closingXboxStore && !hadStoreChildGame)
                            KillXboxRuntimeProcesses();
                        if (shouldKillRiotClient)
                            KillRiotClientProcesses();
                    });
                }

                Dispatcher.Invoke(() =>
                {
                    _desktopVkb?.Close();
                    _desktopVkb = null;
                    webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"hideStoreSessionMenu\"}");
                    FocusDoorpiKeepSession();
                });
            }

            SendRuntimeSessionsToUI();
            ValidateStoreChildGameAfterStoreClosed(hadStoreChildGame);
            ScheduleStoreLibraryRevalidation(snapshot, storeId, storeSnapshot);
        }

        private void FinalizeStoreSessionFromWebClose()
        {
            EndStoreTransitionOverlay();
            SendGameLaunchStatus("gameLaunchDone");

            var snapshot = _libraryKeysBeforeStore;
            var storeSnapshot = _storeKeysBeforeStore;
            string? storeId = _activeStoreId;
            bool hadStoreChildGame = _storeChildGameActive;
            StopStoreLibraryMonitor();
            StopStoreChildGameDetector();
            try { _storeLauncherWatcherCts?.Cancel(); } catch { }
            _storeLauncherWatcherCts?.Dispose();
            _storeLauncherWatcherCts = null;
            _storeChildGameActive = false;
            _storeChildGameStoreId = "";
            _storeChildGameId = "";
            ClearStorePendingChildWindows();
            _storeMouseModeRequested = false;
            _storeMouseModeActive = false;
            _storeMouseModeInitialized = false;
            _storeMouseInputTemporarilyDisabled = false;
            _storeMinimizeState = StoreMinimizeState.Opening;
            ResetStoreMinimizeGrace();
            _storeLauncherWindowSeen = false;
            ResetXboxStoreWindowResolution();
            _storeTransitionOverlayActive = false;
            _storeTrayCloseInProgress = false;
            Interlocked.Exchange(ref _epicTrayGraceUntilUtcTicks, 0);
            Interlocked.Exchange(ref _epicTrayRestoreUntilUtcTicks, 0);
            _storeLauncherProcess = null;
            _storeSessionId++;
            _isStoreLauncherSession = false;
            _storePausedByDoorpi = false;
            _storeLauncherExe = null;
            _storeSessionKind = "";
            _activeStoreId = null;
            _libraryKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
            _storeKeysBeforeStore = new(StringComparer.OrdinalIgnoreCase);
            _storeProcessSnapshot = new();
            _storeProcessGroupIds = new();
            _storeAttachedProcessIds = new();
            _storeAttachedWindowHandles = new();
            _storeProcessGroupRootDirectory = "";
            _storeProcessGroupExeName = "";
            _storeWindowSnapshot = new();

            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"hideStoreSessionMenu\"}"));

            SendRuntimeSessionsToUI();
            ValidateStoreChildGameAfterStoreClosed(hadStoreChildGame);
            ScheduleStoreLibraryRevalidation(snapshot, storeId, storeSnapshot);
        }

        private void ValidateStoreChildGameAfterStoreClosed(bool hadStoreChildGame)
        {
            if (!hadStoreChildGame) return;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(1200).ConfigureAwait(false);

                    Dispatcher.Invoke(() =>
                    {
                        if (!_gameSessionActive || string.IsNullOrWhiteSpace(_activeSessionGameId))
                            return;

                        bool gameProcessAlive = IsLockedGameProcessAlive() || IsPendingLaunchProcessAlive();
                        if (gameProcessAlive)
                            return;

                        CommitActiveSession();
                        ClearGameWindowSession();
                        ClearExecutionLock();
                        SendGameLaunchStatus("gameLaunchDone");
                        SendRuntimeSessionsToUI();
                    });
                }
                catch { }
            });
        }

        private void ScheduleStoreLibraryRevalidation(HashSet<string> snapshot, string? storeId, HashSet<string> storeSnapshot)
        {
            _ = Task.Run(async () =>
            {
                try { await HandleStoreSessionClosedAsync(snapshot, storeId, storeSnapshot).ConfigureAwait(false); }
                catch (Exception ex) { Debug.WriteLine("[Store] Revalidação: " + ex.Message); }
            });
        }

        private bool StopEpicLauncher(string exe)
        {
            var owned = new List<Process>();
            try
            {
                using var host = Process.GetCurrentProcess();
                foreach (var candidate in Process.GetProcessesByName("EpicGamesLauncher"))
                {
                    if (candidate.SessionId == host.SessionId && PathsEqual(SafeProcessPath(candidate), exe))
                        owned.Add(candidate);
                    else candidate.Dispose();
                }
                var roots = owned.Select(p => p.Id).ToHashSet();
                var parents = SnapshotParentProcessIds();
                foreach (string helper in new[] { "msedgewebview2", "EpicWebHelper" })
                {
                    foreach (var candidate in Process.GetProcessesByName(helper))
                    {
                        if (HasAncestorInGroup(candidate.Id, parents, roots)) owned.Add(candidate);
                        else candidate.Dispose();
                    }
                }
                foreach (var process in owned)
                {
                    try { if (!process.HasExited) process.Kill(); }
                    catch (InvalidOperationException) when (SafeHasExited(process)) { }
                }
                return owned.All(process => process.WaitForExit(1500));
            }
            catch (Exception ex) { Debug.WriteLine("[Epic] Encerramento: " + ex.Message); return false; }
            finally { foreach (var process in owned) process.Dispose(); }
        }

        private static void KillLauncherProcessTree(string? launcherExe, IEnumerable<int>? capturedProcessIds = null)
        {
            var killed = new HashSet<int>();

            void Kill(Process? proc)
            {
                if (proc == null) return;
                try
                {
                    if (proc.HasExited) return;
                    int pid = proc.Id;
                    if (!killed.Add(pid)) return;
                    proc.Kill(true);
                    proc.WaitForExit(2000);
                }
                catch
                {
                    try
                    {
                        if (!proc.HasExited)
                        {
                            proc.Kill();
                            proc.WaitForExit(1000);
                        }
                    }
                    catch { }
                }
            }

            if (capturedProcessIds != null)
            {
                foreach (int pid in capturedProcessIds)
                {
                    try { Kill(Process.GetProcessById(pid)); }
                    catch { }
                }
            }

            if (string.IsNullOrWhiteSpace(launcherExe)) return;

            string procName;
            try { procName = Path.GetFileNameWithoutExtension(launcherExe); }
            catch { return; }

            if (string.IsNullOrEmpty(procName)) return;

            Process[] processes;
            try { processes = Process.GetProcessesByName(procName); }
            catch { return; }

            foreach (var proc in processes)
            {
                bool matchesPath = false;
                try
                {
                    string processPath = SafeProcessPath(proc);
                    matchesPath = !string.IsNullOrWhiteSpace(processPath) && PathsEqual(processPath, launcherExe);
                }
                catch { }

                if (matchesPath)
                    Kill(proc);
            }

            foreach (var proc in processes)
                Kill(proc);
        }

        private static void KillXboxRuntimeProcesses()
        {
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return; }

            foreach (var process in processes)
            {
                try
                {
                    if (process.Id == Environment.ProcessId ||
                        SafeHasExited(process) ||
                        !IsXboxRuntimeProcessName(SafeProcessName(process)))
                    {
                        continue;
                    }

                    try
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(1200);
                    }
                    catch
                    {
                        try
                        {
                            if (!process.HasExited)
                                process.Kill();
                        }
                        catch { }
                    }
                }
                catch { }
                finally
                {
                    process.Dispose();
                }
            }
        }

        private void KillRiotClientProcesses()
        {
            try
            {
                for (int attempt = 0; attempt < 3; attempt++)
                {
                    var pids = new HashSet<int>();
                    foreach (var process in Process.GetProcesses())
                    {
                        try
                        {
                            if (process.Id == Environment.ProcessId || SafeHasExited(process))
                                continue;

                            if (!IsRiotRelatedProcessName(SafeProcessName(process)))
                                continue;

                            pids.Add(process.Id);
                        }
                        catch { }
                        finally
                        {
                            try { process.Dispose(); } catch { }
                        }
                    }

                    if (pids.Count == 0)
                        return;

                    KillProcessesById(pids);

                    if (attempt < 2)
                    {
                        try { Thread.Sleep(180); } catch { }
                    }
                }
            }
            catch { }
        }

        private async Task HandleStoreSessionClosedAsync(HashSet<string> librarySnapshot, string? storeId, HashSet<string> storeSnapshot)
        {
            StoreRefreshResult result;
            if (!string.IsNullOrWhiteSpace(storeId))
            {
                result = await RefreshStoreAppsAndFindChangesAsync(
                    storeId,
                    storeSnapshot,
                    CancellationToken.None).ConfigureAwait(false);
            }
            else
            {
                await UpdateAppCacheAsync().ConfigureAwait(false);
                var cache = LoadAppCache() ?? new AppCacheModel();
                result = new StoreRefreshResult
                {
                    NewApps = FindNewAppsComparedToSnapshot(cache, librarySnapshot)
                };
            }

            var settings = GetStoreAutoAddSettings();
            var newApps = result.NewApps
                .Where(IsAutoAddEligiblePlatformGame)
                .Where(a => !IsStoreBlockedForCurrentUser(a.Source))
                .ToList();
            var toAutoAdd = newApps.Where(a => IsStoreAutoAddEnabled(settings, a.Source)).ToList();

            if (toAutoAdd.Count > 0) ShowPreparingGameSkeletons(toAutoAdd.Count);
            bool autoAdded = toAutoAdd.Count > 0 && UpsertAutoAddedPlatformGames(toAutoAdd);
            if (toAutoAdd.Count > 0) StartStoreArtworkRefresh();
            if (autoAdded) Dispatcher.Invoke(() => LoadGamesIntoUI());

            var payload = new
            {
                type = "libraryRevalidated",
                hasNewGames = newApps.Count > 0,
                hasRemovedGames = result.RemovedGames.Count > 0,
                games = newApps.Select(a => new
                {
                    a.Name,
                    a.LaunchUrl,
                    a.Path,
                    a.Source,
                    a.IconBase64,
                    autoAdded = IsStoreAutoAddEnabled(settings, a.Source)
                }).ToList()
            };

            Dispatcher.Invoke(() =>
            {
                if (result.RemovedGames.Count > 0) LoadGamesIntoUI();
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(payload));
                if (newApps.Count > 0)
                {
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "newGamesDetected",
                        games = payload.games
                    }));
                }
                if (result.RemovedGames.Count > 0)
                {
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "gamesRemoved",
                        games = result.RemovedGames.Select(g => new
                        {
                            g.Name,
                            g.LaunchUrl,
                            g.Path
                        }).ToList()
                    }));
                }
            });
            SendInstalledAppsToUI();
        }

        private List<MediaAppModel> LoadStoreLaunchers()
        {
            if (string.IsNullOrEmpty(storesFile) || !File.Exists(storesFile)) return new List<MediaAppModel>();
            try
            {
                return JsonSerializer.Deserialize<List<MediaAppModel>>(SafeReadAllText(storesFile)) ?? new();
            }
            catch { return new List<MediaAppModel>(); }
        }

        private void SaveStoreLaunchers(List<MediaAppModel> stores)
        {
            if (string.IsNullOrEmpty(storesFile)) return;
            SafeWriteAllText(storesFile, JsonSerializer.Serialize(stores, IndentedJsonOptions));
        }

        private async Task InitializeStoreLaunchersAsync(string owner, long generation)
        {
            if (!IsCurrentSession(owner, generation)) return;
            string path = Path.Combine(dataFolder, "users", owner, "stores.json");
            var snapshot = Doorpi.Storage.StateStorage.ReadSnapshot(new[] { path });
            var existing = snapshot.Documents[path] is string json
                ? JsonSerializer.Deserialize<List<MediaAppModel>>(json) ?? throw new InvalidDataException("Catálogo de lojas inválido.")
                : new List<MediaAppModel>();
            var byId = existing.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
            var stores = new List<MediaAppModel>();
            bool changed = false;

            foreach (var store in StoreCatalog)
            {
                var (id, name) = (store.Id, store.Name);
                if (!IsCurrentSession(owner, generation)) return;
                byId.TryGetValue(id, out var entry);
                entry ??= new MediaAppModel { Id = id, Name = name, Type = "store", Url = id, OwnerUserId = owner, DateAdded = DateTime.Now };

                if (!entry.DisableGamepadControlConfigured && IsStoreMouseModeDisabledByDefault(id))
                {
                    entry.DisableGamepadControl = true;
                    entry.DisableGamepadControlConfigured = true;
                    changed = true;
                }
                else if (!entry.DisableGamepadControlConfigured && IsStoreMouseModeEnabledByDefault(id))
                {
                    entry.DisableGamepadControl = false;
                    entry.DisableGamepadControlConfigured = true;
                    changed = true;
                }
                else if (string.Equals(id, "GOG", StringComparison.OrdinalIgnoreCase) &&
                         entry.DisableGamepadControlConfigured &&
                         entry.DisableGamepadControl)
                {
                    entry.DisableGamepadControl = false;
                    changed = true;
                }
                else if (string.Equals(id, "Xbox", StringComparison.OrdinalIgnoreCase) &&
                         entry.DisableGamepadControlConfigured &&
                         !entry.DisableGamepadControl)
                {
                    entry.DisableGamepadControl = true;
                    changed = true;
                }

                string folder = "stores/" + id.ToLowerInvariant();
                if (string.IsNullOrEmpty(entry.GridImage)) { entry.GridImage = FindNativeAssetUrl(folder, "grid"); changed = true; }
                if (string.IsNullOrEmpty(entry.GridHorizontalImage)) { entry.GridHorizontalImage = FindNativeAssetUrl(folder, "grid-horizontal"); changed = true; }
                if (string.IsNullOrEmpty(entry.HeroImage)) { entry.HeroImage = FindNativeAssetUrl(folder, "hero"); changed = true; }
                if (string.IsNullOrEmpty(entry.LogoImage)) { entry.LogoImage = FindNativeAssetUrl(folder, "logo"); changed = true; }

                entry.Name = name;
                entry.Type = "store";
                entry.Url = id;
                stores.Add(entry);
            }

            if (!IsCurrentSession(owner, generation)) return;
            if (changed || existing.Count != stores.Count)
                Doorpi.Storage.StateStorage.WriteBatchIfRevision(
                    new Dictionary<string,string?> { [path] = JsonSerializer.Serialize(stores, IndentedJsonOptions) }, snapshot.Revisions);

            _ = Dispatcher.BeginInvoke(() =>
            {
                if (!IsCurrentSession(owner, generation)) return;
                SendStoresToUI(stores);
                SendStoreAutoAddSettingsToUI();
            });
        }

        private void SendStoresToUI(List<MediaAppModel> stores)
        {
            var sorted = stores.OrderBy(s => s.Name).ToList();
            var installedById = sorted
                .Select(s => new { s.Id, Installed = IsStoreLauncherInstalled(s.Id) })
                .ToDictionary(s => s.Id, s => s.Installed, StringComparer.OrdinalIgnoreCase);
            var installedStores = sorted
                .Where(s => installedById.TryGetValue(s.Id, out bool installed) && installed)
                .ToList();
            var supportedInstallerStores = sorted
                .Where(s => StoreDownloadUrls.ContainsKey(s.Id))
                .ToList();
            var blockedStores = GetAdminBlockedStoreIds();
            bool isAdmin = IsCurrentUserAdmin();
            bool steamForceSelection = IsSteamAccountSelectionForced();
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new
                    {
                        type = "storesAppsLoaded",
                        isAdmin,
                        blockedStoreIds = blockedStores.ToList(),
                        steamForceAccountSelection = steamForceSelection,
                        supportedStores = supportedInstallerStores.Select(s => new
                        {
                            s.Id,
                            s.Name,
                            downloadUrl = StoreDownloadUrls.TryGetValue(s.Id, out string? downloadUrl) ? downloadUrl : "",
                            installed = installedById.TryGetValue(s.Id, out bool installed) && installed,
                            s.GridImage,
                            s.GridStaticImage,
                            s.GridHorizontalImage,
                            s.GridHorizontalStaticImage,
                            s.HeroImage,
                            s.HeroStaticImage,
                            s.LogoImage,
                            s.LogoStaticImage,
                            s.AssetQuery
                        }).ToList(),
                        apps = installedStores.Select(s => new
                        {
                            s.Id,
                            s.Name,
                            s.Url,
                            s.Type,
                            s.OwnerUserId,
                            s.DisableGamepadControl,
                            s.DisableGamepadControlConfigured,
                            s.GridImage,
                            s.GridStaticImage,
                            s.GridHorizontalImage,
                            s.GridHorizontalStaticImage,
                            s.HeroImage,
                            s.HeroStaticImage,
                            s.LogoImage,
                            s.LogoStaticImage,
                            s.AssetQuery,
                            isAdminLocked = !isAdmin && blockedStores.Contains(NormalizeStorePolicyKey(s.Id)),
                            adminLockReason = "blocked-store",
                            adminStoreBlocked = blockedStores.Contains(NormalizeStorePolicyKey(s.Id)),
                            steamForceAccountSelection = steamForceSelection
                        }).ToList()
                    })));
        }

        private static bool IsStoreLauncherInstalled(string storeId)
        {
            try
            {
                string? exe = ResolveStoreLauncherExe(storeId);
                return !string.IsNullOrWhiteSpace(exe);
            }
            catch
            {
                return false;
            }
        }

        private void SaveStoreGamepadControlSetting(string storeId, bool disabled)
        {
            var stores = LoadStoreLaunchers();
            var store = stores.FirstOrDefault(s => string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase));
            if (store == null) return;

            store.DisableGamepadControl = disabled;
            store.DisableGamepadControlConfigured = true;
            SaveStoreLaunchers(stores);
            SendStoresToUI(stores);
        }

        private static string? ResolveStoreLauncherExe(string storeId)
        {
            string normalizedStoreId = (storeId ?? "").Trim();
            if (normalizedStoreId.Equals("Steam", StringComparison.OrdinalIgnoreCase)) return ResolveSteamExe();
            if (normalizedStoreId.Equals("Epic", StringComparison.OrdinalIgnoreCase)) return ResolveEpicExe();
            if (normalizedStoreId.Equals("GOG", StringComparison.OrdinalIgnoreCase)) return ResolveGogExe();
            if (normalizedStoreId.Equals("Riot", StringComparison.OrdinalIgnoreCase)) return ResolveRiotExe();
            if (normalizedStoreId.Equals("Xbox", StringComparison.OrdinalIgnoreCase)) return ResolveXboxExe();
            return null;
        }

        private static string? ResolveSteamExe()
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam")
                         ?? Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Valve\Steam");
            if (key?.GetValue("InstallPath") is string path)
            {
                string exe = Path.Combine(path, "steam.exe");
                if (File.Exists(exe)) return exe;
            }
            return null;
        }

        private static string? ResolveEpicExe()
        {
            try
            {
                using var key = Registry.ClassesRoot.OpenSubKey(@"com.epicgames.launcher\shell\open\command");
                if (LaunchCommand.TryParse(key?.GetValue(null) as string, out var handler) && handler != null &&
                    Path.IsPathFullyQualified(handler.FileName) &&
                    string.Equals(Path.GetFileName(handler.FileName), "EpicGamesLauncher.exe", StringComparison.OrdinalIgnoreCase) &&
                    File.Exists(handler.FileName)) return handler.FileName;
            }
            catch (Exception ex) { Debug.WriteLine("Epic protocol: " + ex.Message); }
            string perUser = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Epic Games", "Launcher", "EpicGamesLauncher.exe");
            if (File.Exists(perUser)) return perUser;

            var candidates = new List<string>();

            void AddCandidate(string? path)
            {
                if (string.IsNullOrWhiteSpace(path)) return;

                string clean = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                int comma = clean.LastIndexOf(',');
                if (comma > 2)
                {
                    string beforeComma = clean[..comma].Trim().Trim('"');
                    if (beforeComma.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        clean = beforeComma;
                }

                if (clean.EndsWith("EpicGamesLauncher.exe", StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(clean);
                    return;
                }

                candidates.Add(Path.Combine(clean, "EpicGamesLauncher.exe"));
                candidates.Add(Path.Combine(clean, "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"));
            }

            string[] roots =
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"),
            };

            candidates.AddRange(roots);

            try
            {
                string[] uninstallRoots =
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                };

                foreach (string root in uninstallRoots)
                {
                    using var key = Registry.LocalMachine.OpenSubKey(root);
                    if (key == null) continue;

                    foreach (string subName in key.GetSubKeyNames())
                    {
                        using var sub = key.OpenSubKey(subName);
                        string displayName = sub?.GetValue("DisplayName") as string ?? "";
                        if (!displayName.Contains("Epic Games Launcher", StringComparison.OrdinalIgnoreCase))
                            continue;

                        AddCandidate(sub?.GetValue("InstallLocation") as string);
                        AddCandidate(sub?.GetValue("DisplayIcon") as string);
                    }
                }
            }
            catch { }

            return candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(File.Exists);
        }

        private static string? ResolveGogExe()
        {
            var candidates = new List<string>();

            void AddCandidate(string? value)
            {
                if (string.IsNullOrWhiteSpace(value)) return;

                string clean = Environment.ExpandEnvironmentVariables(value.Trim().Trim('"'));
                int comma = clean.LastIndexOf(',');
                if (comma > 2)
                {
                    string beforeComma = clean[..comma].Trim().Trim('"');
                    if (beforeComma.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        clean = beforeComma;
                }

                if (clean.EndsWith("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase))
                {
                    candidates.Add(clean);
                    return;
                }

                candidates.Add(Path.Combine(clean, "GalaxyClient.exe"));
                candidates.Add(Path.Combine(clean, "GOG Galaxy", "GalaxyClient.exe"));
            }

            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "GOG Galaxy", "GalaxyClient.exe"));
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "GOG Galaxy", "GalaxyClient.exe"));

            try
            {
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);

                    using (var pathsKey = baseKey.OpenSubKey(@"SOFTWARE\GOG.com\GalaxyClient\paths"))
                    {
                        AddCandidate(pathsKey?.GetValue("client") as string);
                        AddCandidate(pathsKey?.GetValue("path") as string);
                    }

                    using (var pathsKey = baseKey.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\GalaxyClient\paths"))
                    {
                        AddCandidate(pathsKey?.GetValue("client") as string);
                        AddCandidate(pathsKey?.GetValue("path") as string);
                    }

                    string[] uninstallRoots =
                    {
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                    };

                    foreach (string root in uninstallRoots)
                    {
                        using var key = baseKey.OpenSubKey(root);
                        if (key == null) continue;

                        foreach (string subName in key.GetSubKeyNames())
                        {
                            using var sub = key.OpenSubKey(subName);
                            if (sub == null) continue;

                            string displayName = sub.GetValue("DisplayName") as string ?? "";
                            string icon = sub.GetValue("DisplayIcon") as string ?? "";
                            string installLocation = sub.GetValue("InstallLocation") as string ?? "";

                            if (!IsGogGalaxyUninstallEntry(displayName, icon, installLocation))
                                continue;

                            AddCandidate(installLocation);
                            AddCandidate(icon);
                        }
                    }
                }
            }
            catch { }

            return candidates
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault(File.Exists);
        }

        private static bool IsGogGalaxyUninstallEntry(string displayName, string icon, string installLocation)
        {
            return displayName.Equals("GOG Galaxy", StringComparison.OrdinalIgnoreCase) ||
                   displayName.Equals("GOG GALAXY", StringComparison.OrdinalIgnoreCase) ||
                   displayName.Contains("GOG Galaxy", StringComparison.OrdinalIgnoreCase) ||
                   displayName.Contains("GOG GALAXY", StringComparison.OrdinalIgnoreCase) ||
                   icon.Contains("GalaxyClient.exe", StringComparison.OrdinalIgnoreCase) ||
                   installLocation.Contains("GOG Galaxy", StringComparison.OrdinalIgnoreCase);
        }

        private static string? ResolveRiotExe()
        {
            static string CleanPath(string value)
            {
                value = (value ?? "").Trim();
                if (value.StartsWith('"'))
                {
                    int endQuote = value.IndexOf('"', 1);
                    if (endQuote > 1) return value.Substring(1, endQuote - 1);
                }

                var match = Regex.Match(value, @"[A-Za-z]:\\[^\r\n]*?RiotClientServices\.exe", RegexOptions.IgnoreCase);
                return match.Success ? match.Value.Trim('"') : value.Split(',')[0].Trim('"', ' ');
            }

            try
            {
                string[] uninstallRoots =
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                };

                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    foreach (string root in uninstallRoots)
                    {
                        using var key = baseKey.OpenSubKey(root);
                        if (key == null) continue;

                        foreach (string subKeyName in key.GetSubKeyNames())
                        {
                            using var sub = key.OpenSubKey(subKeyName);
                            if (sub == null) continue;

                            string displayName = sub.GetValue("DisplayName") as string ?? "";
                            string publisher = sub.GetValue("Publisher") as string ?? "";
                            string uninstall = sub.GetValue("UninstallString") as string ?? "";
                            string icon = sub.GetValue("DisplayIcon") as string ?? "";

                            bool isRiotClient =
                                displayName.Equals("Riot Client", StringComparison.OrdinalIgnoreCase) ||
                                publisher.Contains("Riot Games", StringComparison.OrdinalIgnoreCase) ||
                                uninstall.Contains("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase);

                            if (!isRiotClient) continue;

                            foreach (string raw in new[] { uninstall, icon })
                            {
                                string candidate = CleanPath(raw);
                                if (candidate.EndsWith("RiotClientServices.exe", StringComparison.OrdinalIgnoreCase) &&
                                    File.Exists(candidate))
                                {
                                    return candidate;
                                }
                            }
                        }
                    }
                }
            }
            catch { }

            string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            string[] candidates =
            {
                Path.Combine(systemRoot, "Riot Games", "Riot Client", "RiotClientServices.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "Riot Games", "Riot Client", "RiotClientServices.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                    "Riot Games", "Riot Client", "RiotClientServices.exe"),
            };

            return candidates.FirstOrDefault(File.Exists);
        }

        private static string? ResolveXboxExe()
        {
            string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "WindowsApps", "Microsoft.GamingApp_8wekyb3d8bbwe", "XboxPcApp.exe");
            if (File.Exists(exe)) return exe;
            try
            {
                string? loc = RunPowerShell(
                    "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                    "(Get-AppxPackage -Name Microsoft.GamingApp | Select-Object -First 1 -ExpandProperty InstallLocation)");
                if (!string.IsNullOrWhiteSpace(loc))
                {
                    string candidate = Path.Combine(loc.Trim(), "XboxPcApp.exe");
                    if (File.Exists(candidate)) return candidate;
                    candidate = Path.Combine(loc.Trim(), "XboxPcAppFT.exe");
                    if (File.Exists(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        // ========================= FINGERPRINTS =========================

        private static HashSet<string> XboxFingerprint(IEnumerable<XboxPackageInfo> packages)
            => packages.Select(pkg => $"{pkg.Name}|{pkg.Version}").ToHashSet(StringComparer.OrdinalIgnoreCase);

        private HashSet<string> GetXboxFingerprint()
        {
            try { return XboxFingerprint(EnumerateXboxPackages()); }
            catch (Exception ex) { Debug.WriteLine("XboxFingerprint: " + ex.Message); return new(); }
        }

        // ========================= GAME SCANNERS =========================

        private List<InstalledApp> GetXboxGames(bool includeIcons = true, IEnumerable<XboxPackageInfo>? packages = null)
        {
            var list = new List<InstalledApp>();
            try
            {
                foreach (var pkg in packages ?? EnumerateXboxPackages())
                {
                    if (!TryParseXboxManifest(pkg, out string appId, out string displayName, out string logoPath))
                        continue;

                    string launchUrl = $"explorer.exe shell:AppsFolder\\{pkg.PackageFamilyName}!{appId}";
                    string iconBase64 = "";
                    if (includeIcons)
                    {
                        if (!string.IsNullOrEmpty(logoPath)) iconBase64 = GetCachedImageAsPngBase64(logoPath);
                    }

                    list.Add(new InstalledApp
                    {
                        Name = displayName,
                        LaunchUrl = launchUrl,
                        Path = pkg.InstallLocation,
                        Source = "Xbox",
                        IconBase64 = iconBase64
                    });
                }
            }
            catch (Exception ex) { Debug.WriteLine("Erro Xbox: " + ex.Message); }
            return list.GroupBy(a => a.LaunchUrl, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }

#if false
        // Fora do beta: Microsoft Store exige um fluxo dedicado.
        // Edge cases pendentes:
        // - app pode abrir dentro da própria Microsoft Store;
        // - pode abrir loja de jogos dentro da Store;
        // - launch por shell:AppsFolder precisa de validação por app/janela;
        // - tracking de janela UWP/ApplicationFrameHost precisa ser específico por AUMID.
        private HashSet<string> GetMicrosoftStoreFingerprint()
        {
            try
            {
                return GetMicrosoftStoreApps(includeIcons: false)
                    .SelectMany(AutoAddKeysForApp)
                    .Where(k => !string.IsNullOrWhiteSpace(k))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("MicrosoftStoreFingerprint: " + ex.Message);
                return new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            }
        }

        private List<InstalledApp> GetMicrosoftStoreApps(bool includeIcons = true)
        {
            var list = new List<InstalledApp>();
            try
            {
                foreach (var app in EnumerateMicrosoftStoreLaunchableApps())
                {
                    if (!IsLikelyMicrosoftStoreUserApp(app)) continue;

                    string launchUrl = $"explorer.exe shell:AppsFolder\\{app.AppUserModelId}";
                    string iconBase64 = "";
                    if (includeIcons)
                    {
                        string? exe = FindMainExecutable(app.InstallLocation, app.DisplayName,
                            new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 4 });
                        if (!string.IsNullOrWhiteSpace(exe)) iconBase64 = GetCachedIcon(exe);
                    }

                    list.Add(new InstalledApp
                    {
                        Name = app.DisplayName,
                        LaunchUrl = launchUrl,
                        Path = app.InstallLocation,
                        Source = "MicrosoftStore",
                        IconBase64 = iconBase64
                    });
                }
            }
            catch (Exception ex) { Debug.WriteLine("Erro Microsoft Store: " + ex.Message); }

            return list
                .GroupBy(a => a.LaunchUrl, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();
        }

        private sealed record MicrosoftStoreAppInfo(
            string Name,
            string PackageFamilyName,
            string PackageFullName,
            string InstallLocation,
            string Version,
            bool IsFramework,
            bool IsResourcePackage,
            bool NonRemovable,
            string SignatureKind,
            string AppUserModelId,
            string DisplayName);

        private IEnumerable<MicrosoftStoreAppInfo> EnumerateMicrosoftStoreLaunchableApps()
        {
            const string script = @"
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8;
$ErrorActionPreference = 'SilentlyContinue';
$shell = New-Object -ComObject Shell.Application;
$folder = $shell.Namespace('shell:AppsFolder');
$launchables = @{};
if ($folder -ne $null) {
  foreach ($item in $folder.Items()) {
    $aumid = [string]$item.ExtendedProperty('System.AppUserModel.ID');
    if ([string]::IsNullOrWhiteSpace($aumid) -or $aumid -notmatch '!') { continue; }
    $pfn = $aumid.Split('!')[0];
    $launchables[$aumid] = [pscustomobject]@{
      AppUserModelId = $aumid;
      PackageFamilyName = $pfn;
      DisplayName = [string]$item.Name
    };
  }
}
$packagesByFamily = @{};
Get-AppxPackage | ForEach-Object { $packagesByFamily[$_.PackageFamilyName] = $_ };
$result = foreach ($entry in $launchables.Values) {
  $pkg = $packagesByFamily[$entry.PackageFamilyName];
  if ($null -eq $pkg) { continue; }
  [pscustomobject]@{
    Name = [string]$pkg.Name;
    PackageFamilyName = [string]$pkg.PackageFamilyName;
    PackageFullName = [string]$pkg.PackageFullName;
    InstallLocation = [string]$pkg.InstallLocation;
    Version = [string]$pkg.Version;
    IsFramework = [bool]$pkg.IsFramework;
    IsResourcePackage = [bool]$pkg.IsResourcePackage;
    NonRemovable = [bool]$pkg.NonRemovable;
    SignatureKind = [string]$pkg.SignatureKind;
    AppUserModelId = [string]$entry.AppUserModelId;
    DisplayName = [string]$entry.DisplayName
  };
};
$result | ConvertTo-Json -Compress -Depth 3";

            string? output = RunPowerShell(script);
            if (string.IsNullOrWhiteSpace(output)) yield break;

            using var doc = JsonDocument.Parse(output.Trim());
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                {
                    var app = ParseMicrosoftStoreAppElement(item);
                    if (app != null) yield return app;
                }
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                var app = ParseMicrosoftStoreAppElement(root);
                if (app != null) yield return app;
            }
        }

        private static MicrosoftStoreAppInfo? ParseMicrosoftStoreAppElement(JsonElement item)
        {
            static string ReadString(JsonElement element, string name)
                => element.TryGetProperty(name, out var value) ? value.GetString() ?? "" : "";

            static bool ReadBool(JsonElement element, string name)
            {
                if (!element.TryGetProperty(name, out var value)) return false;
                return value.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.String => bool.TryParse(value.GetString(), out bool parsed) && parsed,
                    _ => false
                };
            }

            string name = ReadString(item, "Name");
            string pfn = ReadString(item, "PackageFamilyName");
            string installLocation = ReadString(item, "InstallLocation");
            string appUserModelId = ReadString(item, "AppUserModelId");
            string displayName = ReadString(item, "DisplayName");

            if (string.IsNullOrWhiteSpace(name) ||
                string.IsNullOrWhiteSpace(pfn) ||
                string.IsNullOrWhiteSpace(installLocation) ||
                string.IsNullOrWhiteSpace(appUserModelId) ||
                string.IsNullOrWhiteSpace(displayName))
            {
                return null;
            }

            return new MicrosoftStoreAppInfo(
                name,
                pfn,
                ReadString(item, "PackageFullName"),
                installLocation,
                ReadString(item, "Version"),
                ReadBool(item, "IsFramework"),
                ReadBool(item, "IsResourcePackage"),
                ReadBool(item, "NonRemovable"),
                ReadString(item, "SignatureKind"),
                appUserModelId,
                displayName);
        }

        private static bool IsLikelyMicrosoftStoreUserApp(MicrosoftStoreAppInfo app)
        {
            if (app.IsFramework || app.IsResourcePackage) return false;
            if (string.IsNullOrWhiteSpace(app.DisplayName) ||
                app.DisplayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                return false;
            if (string.IsNullOrWhiteSpace(app.AppUserModelId) ||
                !app.AppUserModelId.Contains('!'))
                return false;

            string installLocation = app.InstallLocation ?? "";
            if (installLocation.Contains(@"\Windows\SystemApps\", StringComparison.OrdinalIgnoreCase))
                return false;
            if (app.NonRemovable &&
                app.Name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
                return false;

            string[] deniedExactNames =
            {
                "Microsoft.WindowsStore",
                "Microsoft.StorePurchaseApp",
                "Microsoft.DesktopAppInstaller",
                "Microsoft.GamingServices",
                "Microsoft.GamingServicesNet",
                "Microsoft.XboxIdentityProvider"
            };

            if (deniedExactNames.Any(n => string.Equals(app.Name, n, StringComparison.OrdinalIgnoreCase)))
                return false;

            string[] deniedPrefixes =
            {
                "Microsoft.VCLibs",
                "Microsoft.NET.",
                "Microsoft.UI.Xaml",
                "Microsoft.WindowsAppRuntime",
                "Microsoft.WinAppRuntime",
                "Microsoft.Services.Store.Engagement",
                "Microsoft.Windows.",
                "Windows.",
                "Microsoft.AAD.",
                "Microsoft.AccountsControl",
                "Microsoft.LockApp",
                "Microsoft.SecHealthUI",
                "Microsoft.PeopleExperienceHost",
                "MicrosoftWindows.Client."
            };

            if (deniedPrefixes.Any(p => app.Name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                return false;

            string[] deniedFragments =
            {
                "Runtime",
                "VCLibs",
                "Framework",
                "Extension",
                "WebView",
                "HEIFImageExtension",
                "WebpImageExtension",
                "RawImageExtension",
                "MPEG2VideoExtension",
                "AV1VideoExtension",
                "VP9VideoExtensions",
                "StorePurchase",
                "DesktopAppInstaller",
                "GamingServices",
                "XboxIdentity"
            };

            if (deniedFragments.Any(f => app.Name.Contains(f, StringComparison.OrdinalIgnoreCase)))
                return false;

            string[] deniedDisplayNames =
            {
                "Microsoft Store",
                "App Installer",
                "Gaming Services",
                "Xbox Identity Provider"
            };

            if (deniedDisplayNames.Any(n => string.Equals(app.DisplayName, n, StringComparison.OrdinalIgnoreCase)))
                return false;

            return true;
        }
#endif

        private sealed record XboxPackageInfo(string Name, string PackageFamilyName, string InstallLocation, string Version);

        private IEnumerable<XboxPackageInfo> EnumerateXboxPackages()
        {
            string? output = RunPowerShell(
                "[Console]::OutputEncoding = [System.Text.Encoding]::UTF8; " +
                "Get-AppxPackage | Where-Object { $_.IsFramework -eq $false -and $_.InstallLocation -and $_.Name -notlike 'Windows.*' } | " +
                "Select-Object Name, PackageFamilyName, InstallLocation, Version | ConvertTo-Json -Compress");

            if (string.IsNullOrWhiteSpace(output)) yield break;

            using var doc = JsonDocument.Parse(output.Trim());
            var root = doc.RootElement;

            if (root.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in root.EnumerateArray())
                {
                    var pkg = ParseXboxPackageElement(item);
                    if (pkg != null && IsLikelyXboxGamePackage(pkg)) yield return pkg;
                }
            }
            else if (root.ValueKind == JsonValueKind.Object)
            {
                var pkg = ParseXboxPackageElement(root);
                if (pkg != null && IsLikelyXboxGamePackage(pkg)) yield return pkg;
            }
        }

        private static XboxPackageInfo? ParseXboxPackageElement(JsonElement item)
        {
            string name = item.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
            string pfn = item.TryGetProperty("PackageFamilyName", out var p) ? p.GetString() ?? "" : "";
            string loc = item.TryGetProperty("InstallLocation", out var l) ? l.GetString() ?? "" : "";
            string ver = item.TryGetProperty("Version", out var v) ? v.GetString() ?? "" : "";
            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(pfn) || string.IsNullOrWhiteSpace(loc))
                return null;
            return new XboxPackageInfo(name, pfn, loc, ver);
        }

        private static bool IsLikelyXboxGamePackage(XboxPackageInfo pkg)
        {
            if (string.IsNullOrWhiteSpace(pkg.Name)) return false;

            foreach (var prefix in XboxDeniedPackagePrefixes)
            {
                if (pkg.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            foreach (var fragment in XboxDeniedPackageFragments)
            {
                if (pkg.Name.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                    return false;
            }

            // Jogos Game Pass / Xbox costumam ter Publisher.AppName (ex: BethesdaSoftworks.Sku)
            int dot = pkg.Name.IndexOf('.');
            if (dot <= 0 || dot >= pkg.Name.Length - 1) return false;

            string publisher = pkg.Name[..dot];
            if (publisher.Equals("NVIDIA", StringComparison.OrdinalIgnoreCase) ||
                publisher.Equals("NVIDIACorp", StringComparison.OrdinalIgnoreCase))
                return false;

            return true;
        }

        private static bool HasXboxGameConfig(string installLocation)
        {
            try
            {
                if (File.Exists(Path.Combine(installLocation, "MicrosoftGame.config"))) return true;

                var pending = new Queue<(string Path, int Depth)>();
                pending.Enqueue((installLocation, 0));

                while (pending.Count > 0)
                {
                    var (dir, depth) = pending.Dequeue();
                    if (depth >= 3) continue;

                    foreach (var child in Directory.EnumerateDirectories(dir))
                    {
                        try
                        {
                            if (File.Exists(Path.Combine(child, "MicrosoftGame.config"))) return true;
                            pending.Enqueue((child, depth + 1));
                        }
                        catch { }
                    }
                }
            }
            catch { }

            return false;
        }

        private static string ResolvePackageImagePath(string installLocation, string relativePath)
        {
            if (string.IsNullOrWhiteSpace(installLocation) || string.IsNullOrWhiteSpace(relativePath))
                return "";

            try
            {
                string cleaned = relativePath.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                string directPath = Path.Combine(installLocation, cleaned);
                if (File.Exists(directPath)) return directPath;

                string? dir = Path.GetDirectoryName(directPath);
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return "";

                string ext = Path.GetExtension(directPath);
                string stem = Path.GetFileNameWithoutExtension(directPath);
                if (string.IsNullOrWhiteSpace(ext) || string.IsNullOrWhiteSpace(stem)) return "";

                return Directory.EnumerateFiles(dir, $"{stem}*{ext}", SearchOption.TopDirectoryOnly)
                    .Select(path =>
                    {
                        long size = 0;
                        try { size = new FileInfo(path).Length; } catch { }
                        int score = path.Contains("scale-400", StringComparison.OrdinalIgnoreCase) ? 400 :
                                    path.Contains("scale-200", StringComparison.OrdinalIgnoreCase) ? 200 :
                                    path.Contains("targetsize-256", StringComparison.OrdinalIgnoreCase) ? 256 :
                                    path.Contains("targetsize-128", StringComparison.OrdinalIgnoreCase) ? 128 :
                                    path.Contains("targetsize-64", StringComparison.OrdinalIgnoreCase) ? 64 :
                                    path.Contains("targetsize-48", StringComparison.OrdinalIgnoreCase) ? 48 : 0;
                        return new { Path = path, Score = score, Size = size };
                    })
                    .OrderByDescending(item => item.Score)
                    .ThenByDescending(item => item.Size)
                    .Select(item => item.Path)
                    .FirstOrDefault() ?? "";
            }
            catch
            {
                return "";
            }
        }

        private static bool TryParseXboxManifest(XboxPackageInfo pkg, out string appId, out string displayName, out string logoPath)
        {
            appId = "";
            displayName = "";
            logoPath = "";
            try
            {
                string manifestPath = Path.Combine(pkg.InstallLocation, "AppxManifest.xml");
                if (!File.Exists(manifestPath)) return false;

                var doc = XDocument.Load(manifestPath);
                XNamespace ns = doc.Root?.Name.Namespace ?? XNamespace.None;
                XNamespace uap = "http://schemas.microsoft.com/appx/manifest/uap/windows10";

                var applications = doc.Descendants(ns + "Application")
                    .Where(a =>
                    {
                        string id = a.Attribute("Id")?.Value ?? "";
                        string exe = a.Attribute("Executable")?.Value ?? "";
                        return !string.IsNullOrWhiteSpace(id) &&
                               !id.Contains("GameBar", StringComparison.OrdinalIgnoreCase) &&
                               !exe.Contains("GameBar", StringComparison.OrdinalIgnoreCase);
                    })
                    .ToList();

                var appEl = applications
                    .FirstOrDefault(a =>
                    {
                        string? exe = a.Attribute("Executable")?.Value;
                        return !string.IsNullOrWhiteSpace(exe) &&
                               exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                               !exe.Contains("GameBar", StringComparison.OrdinalIgnoreCase);
                    }) ?? applications.FirstOrDefault();

                if (appEl == null) return false;

                appId = appEl.Attribute("Id")?.Value ?? "";
                if (string.IsNullOrEmpty(appId)) return false;

                var visual = appEl.Descendants(uap + "VisualElements").FirstOrDefault()
                          ?? appEl.Descendants(ns + "VisualElements").FirstOrDefault();

                string logo = visual?.Attribute("Square150x150Logo")?.Value
                           ?? visual?.Attribute("Square44x44Logo")?.Value
                           ?? visual?.Attribute("Logo")?.Value
                           ?? "";
                logoPath = ResolvePackageImagePath(pkg.InstallLocation, logo);

                string category = visual?.Attribute("AppListEntry")?.Value ?? visual?.Attribute("Category")?.Value ?? "";
                bool isGameCategory = category.Equals("game", StringComparison.OrdinalIgnoreCase);

                displayName = visual?.Attribute("DisplayName")?.Value ?? "";
                if (string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                    displayName = doc.Descendants(ns + "DisplayName").FirstOrDefault()?.Value ?? "";

                if (string.IsNullOrWhiteSpace(displayName) || displayName.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
                {
                    string friendly = pkg.Name[(pkg.Name.IndexOf('.') + 1)..];
                    displayName = friendly.Replace('_', ' ').Trim();
                }
                
                if (!isGameCategory)
                {
                    // Fallback: pasta típica de título Xbox (contém Content ou executável de jogo)
                    bool hasGameLayout = HasXboxGameConfig(pkg.InstallLocation);
                    if (!hasGameLayout) return false;
                }

                return !string.IsNullOrWhiteSpace(displayName);
            }
            catch { return false; }
        }

        private static string? RunPowerShell(string script)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "powershell.exe",
                    Arguments = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{script.Replace("\"", "\\\"")}\"",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return null;
                string output = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit(15000);
                return string.IsNullOrWhiteSpace(output) ? null : output.Trim();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[PowerShell] " + ex.Message);
                return null;
            }
        }
    }
}
