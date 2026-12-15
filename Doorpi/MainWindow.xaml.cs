using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Doorpi
{
    // ========================= MODELS =========================
    public class MediaAppModel
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Url { get; set; } = "";
        public string LaunchCommand { get; set; } = "";
        public string Type { get; set; } = "browser"; // "browser" | "webview"
        public bool MultiUser { get; set; } = true;
        public string OwnerUserId { get; set; } = "";
        public string ShareMode { get; set; } = "private"; // "private" | "all" | "user"
        public string SharedWithUserId { get; set; } = "";
        public List<string> SharedWithUserIds { get; set; } = new();
        public string SharedWithUserName { get; set; } = "";
        public List<string> SharedWithUserNames { get; set; } = new();
        public bool IsSharedFromOtherUser { get; set; }
        public bool DisableGamepadControl { get; set; } = false;
        public string MediaHistoryCategory { get; set; } = "auto"; // auto | music | video-live | film-series | disabled
        public string SharedFromUserName { get; set; } = "";
        public string GridImage { get; set; } = "";
        public string GridStaticImage { get; set; } = "";
        public string GridHorizontalImage { get; set; } = "";
        public string GridHorizontalStaticImage { get; set; } = "";
        public string HeroImage { get; set; } = "";
        public string HeroStaticImage { get; set; } = "";
        public string LogoImage { get; set; } = "";
        public string LogoStaticImage { get; set; } = "";
        public string AssetQuery { get; set; } = "";
        public string IconBase64 { get; set; } = "";
        public bool DisableGamepadControlConfigured { get; set; } = false;

        public DateTime LastPlayed { get; set; } = DateTime.MinValue;
        public DateTime DateAdded { get; set; } = DateTime.Now;
    }

    public class InstalledApp
    {
        public string Name { get; set; } = "";
        public string Path { get; set; } = "";
        public string LaunchUrl { get; set; } = "";
        public string Date { get; set; } = "";
        public int Size { get; set; }
        public string IconBase64 { get; set; } = "";
        public bool IsAdded { get; set; }
        public string AddedTo { get; set; } = "";
        public string AddState { get; set; } = "";
        public string Source { get; set; } = "";
        public bool IsAdminLocked { get; set; } = false;
        public string AdminLockReason { get; set; } = "";
        public string EmulatorId { get; set; } = "";
        public string RomPath { get; set; } = "";
        public List<string> EmulatorDiscPaths { get; set; } = new();
        public string LaunchCommand { get; set; } = "";
        public string EmulatorDetectedName { get; set; } = "";
    }

    public class SteamGridArtworkResult
    {
        // A URL original é a que será salva ao escolher a arte. Thumb é somente
        // para o seletor: no caso de animações, o SteamGridDB entrega WebM menor.
        public string Url { get; set; } = "";
        public string Thumb { get; set; } = "";
        public int Width { get; set; }
        public int Height { get; set; }
        public bool IsAnimated { get; set; }
    }

    public class UserProfile
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string PhotoBase64 { get; set; } = "";
        public string CoverBase64 { get; set; } = "";
        public string CoverSource { get; set; } = "";
        public string CoverSourceUrl { get; set; } = "";
        public int CoverSteamGridAssetId { get; set; }
        public string CoverContentHash { get; set; } = "";
        public bool? CoverUsesMostPlayedGame { get; set; }
        public bool AvatarFromGame { get; set; }
        public string GameAvatarUrl { get; set; } = "";
        public string PhotoSource { get; set; } = "";
        public string PhotoSourceUrl { get; set; } = "";
        public int PhotoSteamGridAssetId { get; set; }
        public double PhotoCropX { get; set; }
        public double PhotoCropY { get; set; }
        public double PhotoZoom { get; set; } = 1;
        public string SocialConnectionName { get; set; } = "";
        public string? ArtworkProvider { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public string PreferredArtworkProvider => ArtworkProvider == "igdb" || string.IsNullOrWhiteSpace(SteamGridApiKey) ? "igdb" : "steamgrid";
        public string SteamGridApiKey { get; set; } = "";
        public string PinCode { get; set; } = "";
        public bool IsAdmin { get; set; } = false;
        public List<string> AdminBlockedStoreIds { get; set; } = new();
        public bool SteamForceAccountSelection { get; set; } = false;
        public bool ApplicationHistoryEnabled { get; set; } = true;
        public DateTime DateCreated { get; set; } = DateTime.Now;
        public DateTime LastUsed { get; set; } = DateTime.MinValue;

        [JsonPropertyName("storeAutoAdd")]
        public Dictionary<string, bool>? StoreAutoAdd { get; set; }
    }

    public class BrowserExtensionModel
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string SourceUrl { get; set; } = "";
        public string InstalledPath { get; set; } = "";
        public DateTime DateInstalled { get; set; } = DateTime.Now;
    }

    public class AppCacheModel
    {
        public HashSet<string> WindowsFingerprint { get; set; } = new();
        public Dictionary<string, long> FolderTimestamps { get; set; } = new(StringComparer.OrdinalIgnoreCase);


        public HashSet<string> SteamFingerprint { get; set; } = new();
        public HashSet<string> EpicFingerprint { get; set; } = new();
        public HashSet<string> GogFingerprint { get; set; } = new();
        public HashSet<string> RiotFingerprint { get; set; } = new();
        public HashSet<string> XboxFingerprint { get; set; } = new();
#if false
        // Fora do beta: Microsoft Store serÃ¡ retomada depois com fluxo dedicado.
        public HashSet<string> MicrosoftStoreFingerprint { get; set; } = new();
#endif
        public int XboxFilterVersion { get; set; }
        public List<AutoAddSuppression> AutoAddSuppressions { get; set; } = new();
        public List<InstalledApp> WindowsApps { get; set; } = new();
        public List<InstalledApp> FolderApps { get; set; } = new();
        public List<InstalledApp> SteamApps { get; set; } = new();
        public List<InstalledApp> EpicApps { get; set; } = new();
        public List<InstalledApp> GogApps { get; set; } = new();
        public List<InstalledApp> RiotApps { get; set; } = new();
        public List<InstalledApp> XboxApps { get; set; } = new();
#if false
        // Fora do beta: Microsoft Store serÃ¡ retomada depois com fluxo dedicado.
        public List<InstalledApp> MicrosoftStoreApps { get; set; } = new();
#endif
    }

    public class AutoAddSuppression
    {
        public string Key { get; set; } = "";
        public string Source { get; set; } = "";
        public string Name { get; set; } = "";
        public bool MissingSinceDeletion { get; set; }
        public DateTime DeletedAt { get; set; } = DateTime.Now;
    }

    public class FolderStats
    {
        public string Path { get; set; } = "";
        public int SubfolderCount { get; set; }
        public int ExeCount { get; set; }
        public long EstimatedMs { get; set; }
    }

    public class LibraryBootstrapState
    {
        public bool PlatformAutoAddCompleted { get; set; }
        public DateTime LastRun { get; set; } = DateTime.MinValue;
        public DateTime CompletedAt { get; set; } = DateTime.MinValue;
    }

    // ========================= MAIN WINDOW =========================

    public partial class MainWindow : Window
    {
        private static readonly HttpClient httpClient = new HttpClient();
        private static readonly HttpClient downloadClient = new HttpClient();
        private static readonly JsonSerializerOptions IndentedJsonOptions = new()
        {
            WriteIndented = true
        };

        private readonly string dataFolder;
        private readonly string gridFolder;
        private readonly string heroFolder;
        private readonly string gridHorizontalFolder;
        private readonly string logoFolder;
        private readonly string iconCacheFolder;
        private readonly string profilesFile;
        private readonly string currentUserFile;
        private string currentUserId = "";
        private string currentUserDataFolder = "";
        private string userFile;
        private string mediaFile;
        private readonly object _gamesFileLock = new();
        private readonly object _gameHistoryFileLock = new();
        private readonly object _mediaHistoryFileLock = new();
        private readonly object _artworkReplacementLock = new();
        private readonly Dictionary<string, HashSet<string>> _pendingArtworkCleanup =
            new(StringComparer.OrdinalIgnoreCase);
        private string gameHistoryFile = "";
        private string mediaHistoryFile = "";

        private bool _useNativeBootIntro = false;
        private readonly bool _requiresConsoleShellStartupGate;
        private BootIntroWindow? _nativeBootIntroWindow;
        private int _nativeBootIntroVisualComplete = 0;
        private int _nativeBootIntroHandoffComplete = 0;
        private int _nativeBootIntroPreparingShown = 0;
        private int _homeNavigationCompleted = 0;
        private bool _homeFrontendReady;
        private int _homeWebViewHealthy = 0;
        private int _initialUserGateReleased = 0;
        private readonly DateTime _processStartedUtc = DateTime.UtcNow;
        private readonly LatestStartupProbe _homeWebViewHealthProbes = new();
        private int _homeWebViewSelfRestartStarted = 0;

        private string _vkbStrBackspace = "Apagar";
        private string _vkbStrEnter = "Enter";
        private string _vkbStrClose = "Fechar";
        private string _vkbStrShift = "MaiÃºsc";
        private string _vkbStrSpace = "EspaÃ§o";
        private string _vkbStrSym = "&123";
        private string _vkbStrAbc = "ABC";

        private string _extBtnTitle = "Adicionar extensÃ£o ao Doorpi";
        private string _extBtnSub = "Instalar via Doorpi Browser";
        private string _extToastTitle = "Doorpi";
        private string _extToastSub = "ExtensÃ£o enviada ao Doorpi!";
        private string _extInstalledTitle = "JÃ¡ instalada no Doorpi";
        private string _extInstalledSub = "Em uso no seu navegador";

        private readonly ExtensionUpdateChecker _extensionUpdates = new(httpClient, TimeSpan.FromSeconds(10));
        private IReadOnlyDictionary<string, string> _latestUpdatesCache => _extensionUpdates.Latest;
        private string GetStr(JsonElement root, string propName, string fallback = "")
        {
            return root.TryGetProperty(propName, out var prop) ? (prop.GetString() ?? fallback) : fallback;
        }

        private string gamesFile;
        private string foldersFile;
        private string appCacheFile;
        private string displaySettingsFile;

        private volatile bool _pollingActive = false;
        private int _userSwitchInProgress = 0;
        private bool _interactiveUserSessionStarted = false;
        private IntPtr _lastExternalForegroundAttachmentHwnd = IntPtr.Zero;
        private volatile bool _gameLaunchStoreMouseModeActive = false;
        private int _gameLaunchStoreMouseModeSessionId = 0;
        private string _gameLaunchStoreMouseModeStoreId = "";
        private IntPtr _gameLaunchStoreMouseModeHwnd = IntPtr.Zero;
        private int _gameLaunchStoreMouseModeProcessId = 0;
        private Thread? _gameLaunchStoreMouseModeThread;

        private readonly SemaphoreSlim _cacheLock = new SemaphoreSlim(1, 1);
        private DateTime _lastCacheBuilt = DateTime.MinValue;
        private string _lastPlatformIconHydrationCacheFile = "";
        private readonly object _watchedFolderRefreshScheduleLock = new();
        private CancellationTokenSource? _watchedFolderRefreshScheduleCts;
        private bool _watchedFolderRefreshRunning;
        private sealed record FolderRefresh(string Owner, long Generation, string Reason, int DelayMs);
        private FolderRefresh? _pendingFolderRefresh;
        private DateTime _lastWatchedFolderRefreshCompletedUtc = DateTime.MinValue;

        private bool _mainScreenMouseVisible = false;
        private POINT _lastKnownCursorPos;
        private System.Threading.Timer? _mouseIdleTimer;
        private System.Threading.Timer? _mousePollTimer;
        private const int MOUSE_IDLE_MS = 3000;
        private static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern void SwitchToThisWindow(IntPtr hWnd, bool fUnknown);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);

        private const uint WM_SYSCOMMAND = 0x0112;
        private const uint WM_CLOSE = 0x0010;
        private const int SC_MINIMIZE = 0xF020;
        private const int SC_RESTORE = 0xF120;
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool IsZoomed(IntPtr hWnd);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }
        [DllImport("user32.dll", SetLastError = true)]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        private const int GWL_STYLE = -16;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_THICKFRAME = 0x00040000;
        private const int WS_MAXIMIZEBOX = 0x00010000;
        private const uint GW_OWNER = 4;
        private const int DWMWA_CLOAKED = 14;
        [DllImport("Powrprof.dll", CharSet = CharSet.Auto, ExactSpelling = true)]
        private static extern bool SetSuspendState(bool hiberate, bool forceCritical, bool disableWakeEvent);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
    int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOP = new IntPtr(0);
        private static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOACTIVATE = 0x0010;
        [DllImport("winmm.dll")]
        private static extern uint timeBeginPeriod(uint uPeriod);

        [DllImport("winmm.dll")]
        private static extern uint timeEndPeriod(uint uPeriod);

        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private static uint GetWindowProcessId(IntPtr hWnd, out uint processId) =>
            GetWindowThreadProcessId(hWnd, out processId);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsHungAppWindow(IntPtr hWnd);

        // Windows already waits before flagging a window as unresponsive. Keep a
        // second grace period so slow games and installers are never terminated on a brief stall.
        private static readonly TimeSpan HUNG_WINDOW_RECOVERY_GRACE = TimeSpan.FromSeconds(7);

        private static bool IsWindowMarkedNotResponding(IntPtr hwnd)
        {
            try
            {
                return hwnd != IntPtr.Zero && IsWindow(hwnd) && IsHungAppWindow(hwnd);
            }
            catch
            {
                return false;
            }
        }

        // ========================= DETECÃ‡ÃƒO DO CURSOR (I-BEAM) =========================
        [StructLayout(LayoutKind.Sequential)]
        private struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorInfo(ref CURSORINFO pci);

        [DllImport("user32.dll")]
        private static extern IntPtr LoadCursor(IntPtr hInstance, int lpCursorName);

        private const int IDC_IBEAM = 32513; // CÃ³digo oficial da "barrinha de texto" no Windows
        private const int CURSOR_SHOWING = 0x00000001;

        // ========================= TECLADO TOUCH (COM INTEROP) =========================

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT lpPoint);

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        // ========================= WIN32 SENDINPUT (NOVO MOUSE/TECLADO) =========================
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT { public uint type; public InputUnion U; public static int Size => Marshal.SizeOf(typeof(INPUT)); }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT { public int dx; public int dy; public uint mouseData; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT { public uint uMsg; public ushort wParamL; public ushort wParamH; }

        private const uint INPUT_MOUSE = 0;
        private const uint INPUT_KEYBOARD = 1;
        private const uint KEYEVENTF_KEYUP = 0x0002;
        private const ushort VK_MENU = 0x12;
        private const ushort VK_TAB = 0x09;
        private const uint MOUSEEVENTF_LEFTUP_SHARED = 0x0004;
        private const uint MOUSEEVENTF_RIGHTUP_SHARED = 0x0010;
        private const uint MOUSEEVENTF_XUP_SHARED = 0x0100;




        // ========================= CONSTRUTOR =========================
        private void ResetCursorForMainScreen()
        {
            // Nunca sequestre o mouse se a janela do Doorpi nÃ£o estiver realmente ativa
            if (!IsDoorpiMainWindowForeground()) return;

            EnsureCursorVisible();  // Normaliza o contador do Windows
            EnsureCursorHidden();   // Oculta o cursor visualmente
            _mainScreenMouseVisible = false;
            _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
            SetCursorPos(0, 0);     // Estaciona no topo
        }
        public MainWindow() : this(false) { }

        internal MainWindow(bool deferRuntime)
        {
            using var constructorPhase = BootStartupTrace.Measure("main-constructor");
            _requiresConsoleShellStartupGate = BootLaunchPolicy.RequiresInProcessPreparation(
                GetBootMode() == 2, BootSessionClient.IsPresentationManaged || WasStartedByShellBootstrap(), WindowsShellEnvironment.IsExplorerRunning());
            _useNativeBootIntro = ShouldUseNativeBootIntro();
            StartNativeBootIntroIfNeeded();
            DoorpiBootDiagnostics.Log("mainwindow-constructor-start");
            RegisterProtocolAndAppId();
            DiscordRpcManager.Instance.Initialize();
            DiscordRpcManager.Instance.RegisterNativeApps(
    _nativeApps.Select(a => (a.Id, a.Name, a.Url)).ToList());

            this.Closing += (s, e) =>
            {
                CleanupAndExit();
                Application.Current.Shutdown();
                Environment.Exit(0);
            };
            InitializeComponent();


            this.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString("#020309"));
            webView.DefaultBackgroundColor = System.Drawing.Color.Transparent;
            SourceInitialized += (_, _) =>
            {
                _mainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                DoorpiBootDiagnostics.Log("mainwindow-source-initialized", $"hwnd=0x{_mainWindowHandle.ToInt64():X}");
                InitializeSmtc();
            };
            this.Activated += (s, e) =>
            {
                // The close handler restores focus once the old WebView session is gone.
                if (_ytClosing) return;
                if (IsSteamGridBrowserVisible())
                {
                    webView.Visibility = Visibility.Collapsed;
                    if (_popupWindow == null) _ytWebView?.Focus();
                    return;
                }

                ResumeGameplayBackgroundMode();
                if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _returnFromExternalModeSuppressUntil))
                    return;

                // Se o usuário clicar no Doorpi enquanto um desinstalador estiver
                // aberto, preserve a tela e devolva o foco ao botão Retornar.
                if (TryFocusStorageUninstallerReturnOnDoorpiActivation())
                    return;

                // O Alt+Tab aberto pelo controle decide a transição depois que o
                // Windows confirma a janela escolhida. Não reconstrua "Em execução"
                // no intervalo entre a ativação do Doorpi e essa confirmação.
                if (Volatile.Read(ref _nativeTaskSwitcherActive) == 1 ||
                    DateTime.UtcNow.Ticks <
                    Interlocked.Read(ref _nativeTaskSwitcherActivationSuppressUntilUtcTicks))
                {
                    return;
                }

                bool hasBlockingSession = HasAnyBlockingExternalSession();
                bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();

                if (IsMediaAppAlive())
                {
                    MonitorBackgroundAppDeath();
                }
                else
                {
                    _backgroundAppMonitorCts?.Cancel();
                }

                if (_executionLockWatchSuspended)
                {
                    webView?.Focus();
                    Keyboard.Focus(webView);
                    if (webView?.CoreWebView2 != null)
                        webView.CoreWebView2.PostWebMessageAsString(
                            JsonSerializer.Serialize(new
                            {
                                type = "windowFocused",
                                focusCarousel = true,
                                appAlive = shouldMuteDoorpiAudio,
                                hasBlockingSession,
                                hasLiveExternalSession = shouldMuteDoorpiAudio,
                                shouldMuteDoorpiAudio
                            }));
                    SendRuntimeSessionsToUI();
                    return;
                }

                if (TryStartPendingInstalledStoreAutoOpen())
                    return;

                if (IsGpuUpdaterSessionActive())
                {
                    webView?.Focus();
                    Keyboard.Focus(webView);
                    webView?.CoreWebView2?.PostWebMessageAsString(
                        "{\"type\":\"gpuUpdaterDoorpiActivated\"}");
                    ShowGpuUpdaterExecutionLock(focusActions: true);
                    SendRuntimeSessionsToUI();
                    return;
                }

                if (IsStoreInstallFlowActive())
                {
                    ShowExecutionLockForStoreInstall();
                    SendRuntimeSessionsToUI();
                    return;
                }

                if (_gameSessionActive &&
                    !_gameIsMinimized &&
                    !string.IsNullOrWhiteSpace(_activeSessionGameId))
                {
                    ShowExecutionLockForGame();
                    SendRuntimeSessionsToUI();
                    return;
                }

                if (!_executionLockActive && WasWebAppRecentlyDeactivatedToDoorpi())
                {
                    ShowExecutionLockForWebApp();
                    return;
                }

                if (!_executionLockActive &&
                    _isStoreLauncherSession &&
                    !(_gameSessionActive &&
                      string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase)) &&
                    !_storePausedByDoorpi &&
                    !IsStoreChildGameBlockingStoreControls() &&
                    IsActiveStoreLauncherProcessAlive())
                {
                    if (IsActiveXboxStoreSession())
                    {
                        FocusDoorpiForXboxStoreReturn(hasBlockingSession, shouldMuteDoorpiAudio);
                        ShowExecutionLockForStore();
                        SendRuntimeSessionsToUI();
                        return;
                    }

                    ScheduleStoreExecutionLockIfDoorpiStillForeground();
                    return;
                }

                if (!_executionLockActive &&
                    !string.IsNullOrWhiteSpace(_mediaExeCurrentUrl) &&
                    !_doorpiSuspendedForMedia &&
                    FindAliveMediaExeProcess(_mediaExeCurrentUrl, _mediaExeProcess) != null)
                {
                    ShowExecutionLockForMediaExe();
                    return;
                }

                if (!_executionLockActive && HasActiveWebAppWindow())
                {
                    ShowExecutionLockForWebApp();
                    return;
                }

                webView?.Focus();
                Keyboard.Focus(webView);
                if (webView?.CoreWebView2 != null)
                    webView.CoreWebView2.PostWebMessageAsString(
                        JsonSerializer.Serialize(new
                        {
                            type = "windowFocused",
                            focusCarousel = true,
                            appAlive = shouldMuteDoorpiAudio,
                            hasBlockingSession,
                            hasLiveExternalSession = shouldMuteDoorpiAudio,
                            shouldMuteDoorpiAudio
                        }));
                SendRuntimeSessionsToUI();
            };
            this.Deactivated += (s, e) =>
            {

                if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _returnFromExternalModeSuppressUntil))
                    return;
                try
                {
                    var core = webView?.CoreWebView2;
                    if (core != null)
                        core.PostWebMessageAsString("{\"type\":\"windowLostFocus\"}");
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException) { }
            };

            dataFolder = DoorpiPaths.DataFolder;
            MigrateLegacyDataFolderIfNeeded();
            gridFolder = Path.Combine(dataFolder, "images", "grid");
            heroFolder = Path.Combine(dataFolder, "images", "hero");
            gridHorizontalFolder = Path.Combine(dataFolder, "images", "grid-horizontal");
            logoFolder = Path.Combine(dataFolder, "images", "logo");
            iconCacheFolder = Path.Combine(dataFolder, "iconcache");

            profilesFile = Path.Combine(dataFolder, "users.json");
            currentUserFile = Path.Combine(dataFolder, "current-user.json");
            userFile = Path.Combine(dataFolder, "user.json");
            gamesFile = Path.Combine(dataFolder, "games.json");
            gameHistoryFile = Path.Combine(dataFolder, "game-history.json");
            mediaHistoryFile = Path.Combine(dataFolder, "media-history.json");
            foldersFile = Path.Combine(dataFolder, "folders.json");
            appCacheFile = Path.Combine(dataFolder, "appcache.json");
            mediaFile = Path.Combine(dataFolder, "media.json");
            displaySettingsFile = Path.Combine(dataFolder, "display-settings.json");

            Directory.CreateDirectory(Path.Combine(dataFolder, "extensions"));
            Directory.CreateDirectory(Path.Combine(dataFolder, "intros"));
            Directory.CreateDirectory(Path.Combine(dataFolder, "users"));
            Directory.CreateDirectory(dataFolder);
            Directory.CreateDirectory(gridFolder);
            Directory.CreateDirectory(heroFolder);
            Directory.CreateDirectory(gridHorizontalFolder);
            Directory.CreateDirectory(logoFolder);
            Directory.CreateDirectory(iconCacheFolder);

            using (BootStartupTrace.Measure("user-storage")) InitializeUserStorage();
            DoorpiBootDiagnostics.Log("mainwindow-constructor-ready", $"bootMode={GetBootMode()} locked={DoorpiBootDiagnostics.IsWorkstationLocked()}");
            if (!deferRuntime) StartDoorpiRuntimeWhenSessionUnlocked();
            this.PreviewMouseDown += (s, e) =>
            {
                if (_systemControllerActive) ExitDesktopMode();
            };
            this.StateChanged += (s, e) =>
            {
                if (_systemControllerActive && this.WindowState != WindowState.Minimized)
                {
                    ExitDesktopMode();
                }
            };

        }
        private bool ShouldUseNativeBootIntro()
        {
            return RequiresConsoleShellStartupGate();
        }

        private static bool WasStartedByShellBootstrap()
            => Environment.GetCommandLineArgs().Any(arg =>
                string.Equals(arg, "--doorpi-main", StringComparison.OrdinalIgnoreCase));

        private bool RequiresConsoleShellStartupGate()
            => _requiresConsoleShellStartupGate;

        private void StartNativeBootIntroIfNeeded()
        {
            if (!_useNativeBootIntro)
                return;

            try
            {
                _nativeBootIntroWindow = BootIntroWindow.CreateOnDedicatedThread();
                _ = RunNativeBootIntroAsync();
            }
            catch (Exception ex)
            {
                DoorpiBootDiagnostics.Log("native-intro-start-error", ex.Message);
                _useNativeBootIntro = false;
            }
        }

        private async Task RunNativeBootIntroAsync()
        {
            try
            {
                if (_nativeBootIntroWindow == null)
                    return;

                await _nativeBootIntroWindow.RunIntroAsync();
            }
            catch (Exception ex)
            {
                DoorpiBootDiagnostics.Log("native-intro-run-error", ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _nativeBootIntroVisualComplete, 1);
                TryCompleteNativeBootIntroHandoff();
            }
        }

        private void TryCompleteNativeBootIntroHandoff()
        {
            if (Volatile.Read(ref _bootReadinessObservationStarted) == 1) return;
            if (!_useNativeBootIntro)
                return;

            if (Volatile.Read(ref _nativeBootIntroHandoffComplete) == 1)
                return;

            if (Volatile.Read(ref _nativeBootIntroVisualComplete) == 0)
                return;

            bool homeReady = Volatile.Read(ref _homeNavigationCompleted) == 1;
            bool webViewReady = Volatile.Read(ref _homeWebViewHealthy) == 1;
            bool shellReady = !RequiresConsoleShellStartupGate() || Volatile.Read(ref _consoleShellExplorerReady) == 1;

            if (!homeReady || !webViewReady || !shellReady)
            {
                if (Interlocked.Exchange(ref _nativeBootIntroPreparingShown, 1) == 0)
                {
                    Dispatcher.InvokeAsync(() => _nativeBootIntroWindow?.ShowPreparingSystem());
                }
                DoorpiBootDiagnostics.Log("native-intro-waiting", $"homeReady={homeReady} webViewReady={webViewReady} shellReady={shellReady}");
                return;
            }

            if (Interlocked.Exchange(ref _nativeBootIntroHandoffComplete, 1) == 1)
                return;

            _ = Dispatcher.InvokeAsync(async () =>
            {
                DoorpiBootDiagnostics.Log("native-intro-handoff-complete");
                try
                {
                    if (_nativeBootIntroWindow != null)
                    {
                        await _nativeBootIntroWindow.PlayReleaseAsync();
                        await _nativeBootIntroWindow.ClosePresentationAsync();
                        _nativeBootIntroWindow = null;
                    }
                }
                catch (Exception ex)
                {
                    DoorpiBootDiagnostics.Log("native-intro-close-error", ex.Message);
                }

                FocusDoorpiMainWebView(onlyIfFocusLost: false);
            });
        }

        private void TryReleaseInitialUserGate(string reason)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.InvokeAsync(() => TryReleaseInitialUserGate(reason));
                return;
            }

            bool homeReady = Volatile.Read(ref _homeNavigationCompleted) == 1;
            bool webViewReady = Volatile.Read(ref _homeWebViewHealthy) == 1;
            bool shellReady = !RequiresConsoleShellStartupGate() || Volatile.Read(ref _consoleShellExplorerReady) == 1;

            if (!BootLaunchPolicy.CanSendInitialProfiles(shellReady, _homeFrontendReady, homeReady,
                    webViewReady, Volatile.Read(ref _startupRecoveryActive) == 1))
            {
                DoorpiBootDiagnostics.Log("initial-user-gate-waiting", $"reason={reason} homeReady={homeReady} webViewReady={webViewReady} shellReady={shellReady}");
                return;
            }

            if (Interlocked.Exchange(ref _initialUserGateReleased, 1) == 1)
                return;

            DoorpiBootDiagnostics.Log("initial-user-gate-release", reason);
            var profiles = LoadUserProfiles();
            if (NeedsSetup(profiles))
            {
                webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"showSetup\"}");
            }
            else
            {
                // O ultimo perfil salvo serve apenas para localizar arquivos neste
                // ponto; ainda nao existe uma sessao interativa escolhida.
                ClearHomeUi();
                SendUsersToUI(requireSelection: true, profiles);
            }
        }

        private void RequestNativeBootIntroSkip()
        {
            if (!_useNativeBootIntro)
                return;

            DoorpiBootDiagnostics.Log("native-intro-skip");
            _nativeBootIntroWindow?.RequestSkip();
            Interlocked.Exchange(ref _nativeBootIntroVisualComplete, 1);
            TryCompleteNativeBootIntroHandoff();
        }

        private void NotifyNativeBootIntroCompleteToWeb()
        {
            const string message = "{\"type\":\"nativeBootIntroComplete\"}";
            try { webView?.CoreWebView2?.PostWebMessageAsString(message); } catch { }
            try
            {
                webView?.CoreWebView2?.ExecuteScriptAsync(
                    "window.__doorpiNativeIntroComplete=true; window.postMessage({type:'nativeBootIntroComplete'}, '*');");
            }
            catch { }
        }

        private void SendDoorpiNotification(string category, string name = "", string title = "", string message = "", bool persistent = false)
        {
            try
            {
                Dispatcher.BeginInvoke(() =>
                {
                    try
                    {
                        webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "doorpiNotification",
                            category,
                            name,
                            title,
                            message,
                            persistent
                        }));
                    }
                    catch { }
                });
            }
            catch { }
        }

        private double LoadLayoutScale()
        {
            try
            {
                if (!File.Exists(displaySettingsFile)) return 1.0;
                using var doc = JsonDocument.Parse(File.ReadAllText(displaySettingsFile));
                if (doc.RootElement.TryGetProperty("layoutScale", out var scaleEl) &&
                    scaleEl.TryGetDouble(out var scale))
                {
                    return Math.Clamp(scale, 0.25, 1.80);
                }
            }
            catch { }
            return 1.0;
        }

        private void SaveLayoutScale(double scale)
        {
            try
            {
                Directory.CreateDirectory(dataFolder);
                var safe = Math.Clamp(scale, 0.25, 1.80);
                File.WriteAllText(displaySettingsFile, JsonSerializer.Serialize(new
                {
                    layoutScale = safe
                }, IndentedJsonOptions));
                ApplyLayoutScaleToWebView(safe);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DisplaySettings] Falha ao salvar: " + ex.Message);
            }
        }

        private void ApplyLayoutScaleToWebView(double scale)
        {
            try
            {
                var safe = Math.Clamp(scale, 0.25, 1.80);
                if (Dispatcher.CheckAccess())
                {
                    webView.ZoomFactor = safe;
                }
                else
                {
                    Dispatcher.Invoke(() => webView.ZoomFactor = safe);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DisplaySettings] Falha ao aplicar zoom: " + ex.Message);
            }
        }

        private void SendDisplaySettingsToUI()
        {
            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "displaySettings",
                    layoutScale = LoadLayoutScale(),
                    systemDpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX
                }));
            }
            catch { }
        }

        private void NotifySteamGridArtworkFallback(string appName, bool foundArtworkUrl, bool downloadedMainArtwork)
        {
            if (!foundArtworkUrl)
            {
                SendDoorpiNotification("steamgrid-art-not-found", appName);
                return;
            }

            if (!downloadedMainArtwork)
                SendDoorpiNotification("steamgrid-download-failed", appName);
        }

        internal void StartDoorpiRuntimeWhenSessionUnlocked()
        {
            if (!DoorpiBootDiagnostics.IsWorkstationLocked())
            {
                StartDoorpiRuntimeOnce("session-unlocked");
                return;
            }

            DoorpiBootDiagnostics.Log("initialize-delayed-session-locked");
            _ = Task.Run(async () =>
            {
                while (DoorpiBootDiagnostics.IsWorkstationLocked())
                    await Task.Delay(500).ConfigureAwait(false);

                await Dispatcher.InvokeAsync(() =>
                {
                    DoorpiBootDiagnostics.Log("initialize-resuming-after-unlock");
                    StartDoorpiRuntimeOnce("session-unlock-detected");
                });
            });
        }

        private void StartDoorpiRuntimeOnce(string reason)
        {
            if (Interlocked.Exchange(ref _initializeStarted, 1) == 1)
                return;

            DoorpiBootDiagnostics.Log("initialize-runtime-start", reason);
            InitializeAsync();
            StartGlobalControllerShortcutMonitor();
            StartMainUiGamepadNavigation();
            EnsureCursorHidden();
            StartMainScreenMouseWatch();
        }

        private bool IsForegroundWindowNativeWindows()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
                if (hwnd == IntPtr.Zero) return false;

                GetWindowProcessId(hwnd, out uint pid);
                var proc = Process.GetProcessById((int)pid);
                string name = proc.ProcessName.ToLowerInvariant();

                var nativeProcesses = new HashSet<string>
        {
            "explorer",                   // File Explorer, Desktop, Barra de Tarefas
            "shellexperiencehost",         // Menu Iniciar, Central de AÃ§Ã£o
            "startmenuexperiencehost",     // Menu Iniciar (Win11)
            "searchhost",                 // Pesquisa do Windows (Win11)
            "searchapp",                  // Pesquisa do Windows (Win10)
            "systemsettings",             // ConfiguraÃ§Ãµes
            "textinputhost",              // Hospedeiro de entrada de texto nativo
            "applicationframehost",       // Wrapper de apps UWP
            "lockapp",                    // Tela de bloqueio
            "cortana",
        };

                return nativeProcesses.Contains(name);
            }
            catch { return false; }
        }
        private void OpenNativeTouchKeyboard()
        {
            try
            {
                string textInputHost = Path.Combine(Environment.SystemDirectory, "TextInputHost.exe");
                string tabTip = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                    "microsoft shared", "ink", "TabTip.exe");

                string? toLaunch = File.Exists(textInputHost) ? textInputHost
                                 : File.Exists(tabTip) ? tabTip
                                 : null;

                if (toLaunch != null)
                {
                    Process.Start(new ProcessStartInfo(toLaunch) { UseShellExecute = true });
                    Debug.WriteLine($"[TipTab] Teclado nativo aberto: {Path.GetFileName(toLaunch)}");
                }
                else
                {
                    Debug.WriteLine("[TipTab] Nenhum executÃ¡vel de teclado nativo encontrado.");
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[TipTab] Falha: {ex.Message}");
            }
        }
        private bool IsCursorOnTextField(out POINT location)
        {
            location = default;
            try
            {
                var pci = new CURSORINFO();
                pci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));

                if (GetCursorInfo(ref pci))
                {
                    // Carrega a "barrinha de texto" do sistema
                    location = pci.ptScreenPos;
                    IntPtr textCursorHandle = LoadCursor(IntPtr.Zero, IDC_IBEAM);

                    // Em sessÃµes externas o ShowCursor pode oscilar durante foco/click.
                    // O handle do cursor continua sendo a fonte mais estÃ¡vel para IBEAM.
                    return pci.hCursor != IntPtr.Zero && pci.hCursor == textCursorHandle;
                }
            }
            catch { }
            return false;
        }

        private bool IsSystemCursorHidden()
        {
            try
            {
                var pci = new CURSORINFO();
                pci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));
                return GetCursorInfo(ref pci) && (pci.flags & CURSOR_SHOWING) == 0;
            }
            catch { return false; }
        }

        private void EnsureCursorHidden()
        {
            while (ShowCursor(false) >= 0) { }
        }

        private void EnsureCursorVisible()
        {
            while (ShowCursor(true) < 0) { }
        }

        private static void ApplyProductionWebViewSettings(CoreWebView2 core, bool allowDefaultContextMenus = false)
        {
            var settings = core.Settings;
            settings.AreHostObjectsAllowed = false;
            settings.AreDevToolsEnabled = false;
            settings.AreDefaultContextMenusEnabled = allowDefaultContextMenus;
            settings.AreBrowserAcceleratorKeysEnabled = false;
            settings.IsStatusBarEnabled = false;
            settings.IsZoomControlEnabled = false;
        }

        private void ReleaseMouseButtons()
        {
            try
            {
                SendMouse(0, 0, MOUSEEVENTF_LEFTUP_SHARED);
            }
            catch { }
        }

        private void StartMainScreenMouseWatch()
        {
            GetCursorPos(out _lastKnownCursorPos);

            _mouseIdleTimer = new System.Threading.Timer(_ =>
            {
                Dispatcher.Invoke(() =>
                {
                    if (ShouldMainScreenMouseWatchYield()) return;

                    // A REGRA DE OURO: SÃ³ mexe no mouse se o Doorpi estiver em primeiro plano!
                    if (!IsDoorpiMainWindowForeground()) return;

                    if (!_mainScreenMouseVisible) return;
                    _mainScreenMouseVisible = false;

                    // 1. Oculta o cursor visualmente no Windows
                    EnsureCursorHidden();

                    // 2. Estaciona o ponteiro invisÃ­vel no canto (0, 0)
                    _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                    SetCursorPos(0, 0);
                });
            }, null, Timeout.Infinite, Timeout.Infinite);

            _mousePollTimer = new System.Threading.Timer(_ =>
            {
                if (!GetCursorPos(out var pt)) return;

                // Compara se o usuÃ¡rio mexeu o mouse fisicamente
                if (pt.X == _lastKnownCursorPos.X && pt.Y == _lastKnownCursorPos.Y) return;

                _lastKnownCursorPos = pt;
                Dispatcher.Invoke(() =>
                {
                    if (ShouldMainScreenMouseWatchYield()) return;

                    // SÃ³ reage ao movimento se o Doorpi estiver em foco
                    if (!IsDoorpiMainWindowForeground()) return;

                    if (!_mainScreenMouseVisible)
                    {
                        // Exibe o cursor novamente quando movido fÃ­sico
                        EnsureCursorVisible();
                        _mainScreenMouseVisible = true;
                    }
                });
                _mouseIdleTimer?.Change(MOUSE_IDLE_MS, Timeout.Infinite);
            }, null, 0, 100);
        }

        private bool ShouldMainScreenMouseWatchYield()
        {
            return IsAnyControllerMouseKeyboardSessionActive() ||
                   _launcherMouseActive ||
                   _dialogModeActive ||
                   _systemControllerActive ||
                   _mediaExeModeActive ||
                   _isStoreLauncherSession ||
                   _ytWebView != null ||
                   _webAppWindow != null ||
                   _popupWindow != null ||
                   _gameSessionActive ||
                   IsGpuUpdaterSessionActive();
        }

        private void StopMainScreenMouseWatch()
        {
            _mousePollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            _mouseIdleTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            _mousePollTimer?.Dispose(); _mousePollTimer = null;
            _mouseIdleTimer?.Dispose(); _mouseIdleTimer = null;
        }
        // ========================= INICIALIZAÃ‡ÃƒO =========================

        async void InitializeAsync()

        {

            // Configura o navegador para permitir Ã¡udio automÃ¡tico (autoplay) sem interaÃ§Ã£o do usuÃ¡rio
            DoorpiBootDiagnostics.Log("initialize-start", $"bootMode={GetBootMode()}");
            if (RequiresConsoleShellStartupGate())
            {
                StartConsoleShellExplorerStartupForIntro();
                await WaitForConsoleShellReadyBeforeHomeWebViewAsync();
            }
            else if (GetBootMode() == 2)
            {
                Interlocked.Exchange(ref _consoleShellExplorerReady, 1);
                Interlocked.Exchange(ref _consoleShellIntroSkippable, 1);
                DoorpiBootDiagnostics.Log("console-shell-main-after-bootstrap");
            }

            string homeRenderMode = "hardware";
            string homeBrowserArgs = WebViewRuntimeArguments.Build(
                "DOORPI_HOME_WEBVIEW_RENDER_MODE",
                homeRenderMode,
                "DOORPI_HOME_WEBVIEW_EXTRA_ARGS");
            DoorpiBootDiagnostics.Log("home-webview-args", homeBrowserArgs);
            string homeTrailerExtensionPath = GetBundledHomeTrailerExtensionPath();
            var environmentStartedAt = Stopwatch.StartNew();
            var options = new CoreWebView2EnvironmentOptions(homeBrowserArgs)
            {
                AreBrowserExtensionsEnabled = true
            };
            CoreWebView2Environment environment;
            using (BootStartupTrace.Measure("webview-environment"))
                environment = await CoreWebView2Environment.CreateAsync(null, null, options);
            DoorpiBootDiagnostics.Log("home-webview-loaded-runtime", environment.BrowserVersionString);
            DoorpiBootDiagnostics.Log("home-webview-environment-created", $"elapsedMs={environmentStartedAt.ElapsedMilliseconds}");

            // Inicializa o WebView2 usando essas opÃ§Ãµes
            var ensureStartedAt = Stopwatch.StartNew();
            using (BootStartupTrace.Measure("webview-controller")) await webView.EnsureCoreWebView2Async(environment);
            DoorpiBootDiagnostics.Log("home-webview-core-created", $"elapsedMs={ensureStartedAt.ElapsedMilliseconds}");
            DoorpiBootDiagnostics.Log("webview-ready", $"bootMode={GetBootMode()}");
            ApplyLayoutScaleToWebView(LoadLayoutScale());
            int bootMode = GetBootMode();
            bool consoleShellExplorerReadyForUi =
                !RequiresConsoleShellStartupGate() ||
                Volatile.Read(ref _consoleShellExplorerReady) == 1;
            bool consoleShellIntroSkippableForUi =
                !RequiresConsoleShellStartupGate() ||
                Volatile.Read(ref _consoleShellIntroSkippable) == 1;
            await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(BootPresentationScript());
            await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                $"window.__doorpiBootMode = {bootMode}; window.__doorpiUseNativeIntro = false; window.__doorpiNativeIntroComplete = true; window.__doorpiConsoleShellExplorerReady = {(consoleShellExplorerReadyForUi ? "true" : "false")}; window.__doorpiConsoleShellIntroSkippable = {(consoleShellIntroSkippableForUi ? "true" : "false")};");
            bool homeTrailerExtensionReady;
            using (BootStartupTrace.Measure("home-trailer-extension"))
                homeTrailerExtensionReady = await InstallHomeTrailerExtensionAsync(webView.CoreWebView2, homeTrailerExtensionPath);
            await webView.CoreWebView2.AddScriptToExecuteOnDocumentCreatedAsync(
                $"window.__doorpiHomeTrailerExtensionReady = {(homeTrailerExtensionReady ? "true" : "false")};");
            ApplyProductionWebViewSettings(webView.CoreWebView2);
            await ConfigureWebPermissionsAsync(webView.CoreWebView2);
            webView.CoreWebView2.ProcessFailed += OnMainWebViewProcessFailed;
            string folderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");

            webView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "app.local", folderPath, CoreWebView2HostResourceAccessKind.Allow);
            AttachStateResourceHost(webView.CoreWebView2, trustedHome: true);

            DoorpiBootDiagnostics.Log("home-navigation-requested");
            webView.CoreWebView2.Navigate("https://app.local/index.html");
            webView.CoreWebView2.WebMessageReceived += WebView_WebMessageReceived;
            webView.CoreWebView2.NavigationCompleted += (s, e) =>

            {
                bool reload = Interlocked.Exchange(ref _homeNavigationCompleted, 1) == 1;
                ReleasePresentationOnHomeReload();
                DoorpiBootDiagnostics.Log("home-navigation-completed", $"success={e.IsSuccess} status={e.WebErrorStatus}");
                StartHomeWebViewHealthWatch("navigation-completed", 2200);
                TryCompleteNativeBootIntroHandoff();
                UpdateHoverStateInWebView();
                SendBootModeToUI();
                SendDisplaySettingsToUI();
                if (consoleShellExplorerReadyForUi || Volatile.Read(ref _consoleShellExplorerReady) == 1)
                {
                    try { webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"consoleShellExplorerReady\"}"); } catch { }
                    try { _ = webView.CoreWebView2.ExecuteScriptAsync("window.__doorpiConsoleShellExplorerReady=true; window.dispatchEvent(new CustomEvent('doorpi:console-shell-ready'));"); } catch { }
                }
                if (consoleShellIntroSkippableForUi || Volatile.Read(ref _consoleShellIntroSkippable) == 1)
                {
                    try { webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"consoleShellIntroSkippable\"}"); } catch { }
                }

                TryReleaseInitialUserGate("navigation-completed");
                Dispatcher.InvokeAsync(() =>
                {
                    // The picker may have been usable while subresources were still loading.
                    if (Volatile.Read(ref _startupRecoveryActive) == 1) return;
                    ReleaseDoorpiTopmost();
                    if (!reload && (_interactiveUserSessionStarted || _ytWebView != null)) return;
                    Activate();
                    webView.Focus();
                });

                // A tela de perfis ja esta interativa neste ponto. Reconciliação
                // de bibliotecas, updates e criacao de controladores WebView sao
                // tarefas da sessao escolhida e nao podem competir com ela.
                if (reload && _interactiveUserSessionStarted)
                {
                    ScheduleEmulatorLibraryReconcile();
                    BeginStartupUpdateCheck();
                }
            };

            // ConfiguraÃ§Ãµes de ProduÃ§Ã£o

            _ = timeBeginPeriod(1);
            StartHomeWebViewHealthWatch("initialize-complete", RequiresConsoleShellStartupGate() ? 9000 : 4500);
            ObserveBootReadiness();
        }

        private void StartHomeWebViewHealthWatch(string reason, int delayMs)
        {
            if (Volatile.Read(ref _startupRecoveryActive) == 1) return;
            _ = RunWatchAsync();
            async Task RunWatchAsync()
            {
                try
                {
                    await _homeWebViewHealthProbes.ScheduleAsync(delayMs,
                        () => ProbeHomeWebViewAsync(reason), async current =>
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (!current() || Volatile.Read(ref _startupRecoveryActive) == 1) return;
                            Interlocked.Exchange(ref _homeWebViewHealthy, 1);
                            TryCompleteNativeBootIntroHandoff();
                            TryReleaseInitialUserGate("webview-healthy:" + reason);
                        });
                    }, current => RequestHomeWebViewSelfRestartAsync(reason, current)).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    DoorpiBootDiagnostics.Log("home-webview-health-error", $"{reason} {ex.GetType().Name}:{ex.Message}");
                }
            }
        }

        private async Task<bool> ProbeHomeWebViewAsync(string reason)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                var probeTask = Dispatcher.InvokeAsync(async () =>
                {
                    if (webView?.CoreWebView2 == null)
                        return "no-core";

                    return await webView.CoreWebView2.ExecuteScriptAsync(
                        "JSON.stringify({ready:document.readyState,href:location.href,body:!!document.body,app:!!document.getElementById('doorpi-app-ui'),ts:Date.now()})");
                }).Task.Unwrap();

                var completed = await Task.WhenAny(probeTask, Task.Delay(RequiresConsoleShellStartupGate() ? 5500 : 3500)).ConfigureAwait(false);
                if (completed != probeTask)
                {
                    DoorpiBootDiagnostics.Log("home-webview-health-timeout", $"reason={reason} elapsedMs={sw.ElapsedMilliseconds}");
                    return false;
                }

                string result = await probeTask.ConfigureAwait(false);
                bool healthy =
                    !string.IsNullOrWhiteSpace(result) &&
                    !result.Contains("no-core", StringComparison.OrdinalIgnoreCase) &&
                    result.Contains("https://app.local/index.html", StringComparison.OrdinalIgnoreCase) &&
                    result.Contains("\\\"body\\\":true", StringComparison.OrdinalIgnoreCase);
                DoorpiBootDiagnostics.Log("home-webview-health", $"reason={reason} healthy={healthy} elapsedMs={sw.ElapsedMilliseconds} result={result}");
                return healthy;
            }
            catch (Exception ex)
            {
                DoorpiBootDiagnostics.Log("home-webview-health-failed", $"reason={reason} elapsedMs={sw.ElapsedMilliseconds} {ex.GetType().Name}:{ex.Message}");
                return false;
            }
        }

        private async Task RequestHomeWebViewSelfRestartAsync(string reason, Func<bool> current)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                if (!current() || Volatile.Read(ref _startupRecoveryActive) == 1 || (GetBootMode() != 2 && !BootSessionClient.IsManaged)) return;
                if (Environment.GetCommandLineArgs().Any(arg => string.Equals(arg, "--doorpi-webview-recovery", StringComparison.OrdinalIgnoreCase)))
                {
                    DoorpiBootDiagnostics.Log("home-webview-restart-skip", $"reason={reason} alreadyRecovery=true");
                    return;
                }
                if (DoorpiBootDiagnostics.IsWorkstationLocked())
                {
                    StartHomeWebViewHealthWatch("restart-after-unlock:" + reason, 1000);
                    return;
                }
                if (Volatile.Read(ref _consoleShellExplorerReady) == 0)
                {
                    DoorpiBootDiagnostics.Log("home-webview-restart-wait-shell", reason);
                    StartHomeWebViewHealthWatch("restart-after-shell:" + reason, 4000);
                    return;
                }
                if (((DateTime.UtcNow - _processStartedUtc).TotalMinutes > 3 && !BootSessionClient.IsManaged) ||
                    _gameSessionActive || _mediaExeModeActive || _isStoreLauncherSession || _ytWebView != null || _webAppWindow != null)
                {
                    DoorpiBootDiagnostics.Log("home-webview-restart-skip", $"reason={reason} activeSession=true");
                    return;
                }
                if (Interlocked.Exchange(ref _homeWebViewSelfRestartStarted, 1) == 1) return;
                if (BootSessionClient.RequestRestart())
                {
                    DoorpiBootDiagnostics.Log("home-webview-supervised-restart", reason);
                    Application.Current.Shutdown();
                    return;
                }
                DoorpiBootDiagnostics.Log("home-webview-self-restart", reason);
                try
                {
                    string exe = Environment.ProcessPath ?? "";
                    if (string.IsNullOrWhiteSpace(exe))
                    {
                        Interlocked.Exchange(ref _homeWebViewSelfRestartStarted, 0);
                        return;
                    }
                    var restart = new ProcessStartInfo(exe)
                    {
                        UseShellExecute = false,
                        WorkingDirectory = AppDomain.CurrentDomain.BaseDirectory
                    };
                    restart.ArgumentList.Add("--doorpi-webview-recovery");
                    restart.ArgumentList.Add(BootProcessHandoff.ArgumentPrefix + Environment.ProcessId);
                    BootStartupTrace.ConfigureChild(restart);
                    Process.Start(restart)?.Dispose();
                }
                catch (Exception ex)
                {
                    Interlocked.Exchange(ref _homeWebViewSelfRestartStarted, 0);
                    DoorpiBootDiagnostics.Log("home-webview-self-restart-error", ex.Message);
                    return;
                }
                try { Application.Current.Shutdown(); } catch { }
                Environment.Exit(0);
            });
        }

        private HashSet<string> GetSteamFingerprint()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string library in GetSteamLibraries(GetSteamInstallPath()))
                {
                    string appsPath = Path.Combine(library, "steamapps");

                    if (!Directory.Exists(appsPath)) continue;

                    foreach (var acf in Directory.GetFiles(appsPath, "appmanifest_*.acf"))
                    {
                        var fi = new FileInfo(acf);
                        keys.Add($"{fi.FullName}|{fi.LastWriteTimeUtc.Ticks}");
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine("SteamFingerprint: " + ex.Message); }
            return keys;
        }

        private HashSet<string> GetEpicFingerprint()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var inventory = new FileInfo(EpicInstallations.Inventory);
            if (inventory.Exists)
            {
                keys.Add($"eglv2-journal|{inventory.Length}|{inventory.LastWriteTimeUtc.Ticks}");
            }
            try
            {
                string manifestPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "Epic", "EpicGamesLauncher", "Data", "Manifests");

                if (!Directory.Exists(manifestPath)) return keys;

                foreach (var file in Directory.GetFiles(manifestPath, "*.item"))
                {
                    var fi = new FileInfo(file);
                    keys.Add($"{fi.Name}|{fi.LastWriteTimeUtc.Ticks}");
                }
            }
            catch (Exception ex) { Debug.WriteLine("EpicFingerprint: " + ex.Message); }
            return keys;
        }

        private HashSet<string> GetGogFingerprint()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
                if (key == null) return keys;
                foreach (var sub in key.GetSubKeyNames()) keys.Add(sub);
            }
            catch (Exception ex) { Debug.WriteLine("GogFingerprint: " + ex.Message); }
            return keys;
        }
        // ========================= WATCHERS =========================
        private void MigrateLegacyDataFolderIfNeeded()
        {
            try
            {
                string legacy = Path.GetFullPath(DoorpiPaths.LegacyDataFolder);
                string target = Path.GetFullPath(dataFolder);
                if (string.Equals(legacy.TrimEnd('\\'), target.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                    return;
                if (!Directory.Exists(legacy))
                    return;

                Directory.CreateDirectory(target);
                CopyDirectoryContentIfMissing(legacy, target);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DataMigration] Falha ao migrar dados locais: " + ex.Message);
            }
        }

        private static void CopyDirectoryContentIfMissing(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, directory);
                Directory.CreateDirectory(Path.Combine(destination, relative));
            }

            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(source, file);
                string dest = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (!File.Exists(dest))
                    File.Copy(file, dest);
            }
        }

        private void InitializeUserStorage()
        {
            Directory.CreateDirectory(dataFolder);
            Directory.CreateDirectory(Path.Combine(dataFolder, "users"));

            var users = LoadUserProfiles(repairIndex: true);
            if (users.Count == 0 && File.Exists(userFile))
            {
                try
                {
                    var legacy = JsonSerializer.Deserialize<UserProfile>(File.ReadAllText(userFile));
                    if (legacy != null && !string.IsNullOrWhiteSpace(legacy.Name))
                    {
                        UnprotectUserProfile(legacy);
                        legacy.Id = MakeUserId(legacy.Name);
                        legacy.IsAdmin = true;
                        legacy.DateCreated = DateTime.Now;
                        legacy.LastUsed = DateTime.Now;
                        users.Add(legacy);
                        SaveUserProfiles(users);
                        currentUserId = legacy.Id;
                        DurableFileStore.WriteAllText(currentUserFile, legacy.Id, keepBackup: true);
                        SetActiveUser(legacy, migrateLegacyFiles: true, startSessionTasks: false);
                        return;
                    }
                }
                catch { }
            }

            currentUserId = ReadCurrentUserId();
            var current = users.FirstOrDefault(u => string.Equals(u.Id, currentUserId, StringComparison.OrdinalIgnoreCase))
                          ?? users.OrderByDescending(u => u.LastUsed).FirstOrDefault();
            if (current != null) SetActiveUser(current, migrateLegacyFiles: false, startSessionTasks: false);
            else SetActiveUser(new UserProfile { Id = "default", Name = "" }, migrateLegacyFiles: false, startSessionTasks: false);
        }

        private List<UserProfile> LoadUserProfiles(bool repairIndex = false)
        {
            if (TryLoadUserProfilesFile(profilesFile, out List<UserProfile> users, out bool normalized))
            {
                if (repairIndex && normalized) SaveUserProfiles(users);
                return users;
            }

            string backupFile = profilesFile + ".bak";
            if (TryLoadUserProfilesFile(backupFile, out users, out _))
            {
                if (repairIndex) SaveUserProfiles(users);
                DoorpiBootDiagnostics.Log(
                    "user-index-recovered",
                    $"primary={profilesFile}; backup={backupFile}; users={users.Count}");
                return users;
            }

            if (File.Exists(profilesFile) || File.Exists(backupFile))
            {
                DoorpiBootDiagnostics.Log(
                    "user-index-unreadable",
                    $"primaryExists={File.Exists(profilesFile)}; backupExists={File.Exists(backupFile)}");
            }

            users = RecoverUserProfilesFromDirectories();
            if (users.Count > 0)
            {
                if (repairIndex) SaveUserProfiles(users);
                DoorpiBootDiagnostics.Log(
                    "user-index-rebuilt",
                    $"users={users.Count}; source=per-user-metadata");
                return users;
            }
            if (File.Exists(profilesFile) || File.Exists(backupFile))
                throw new InvalidDataException("Não foi possível recuperar o índice de perfis.");
            return new List<UserProfile>();
        }

        private List<UserProfile> RecoverUserProfilesFromDirectories()
        {
            string usersDirectory = Path.Combine(dataFolder, "users");
            if (!Directory.Exists(usersDirectory)) return new List<UserProfile>();

            var recovered = new Dictionary<string, UserProfile>(StringComparer.OrdinalIgnoreCase);
            foreach (string directory in Directory.EnumerateDirectories(usersDirectory))
            {
                string directoryId = Path.GetFileName(directory);
                UserProfile? profile = TryLoadSingleUserProfile(Path.Combine(directory, "user.json"))
                    ?? TryLoadSingleUserProfile(Path.Combine(directory, "user.json.bak"));
                if (profile == null || string.IsNullOrWhiteSpace(profile.Name)) continue;

                profile.Id = string.IsNullOrWhiteSpace(profile.Id) ? directoryId : profile.Id.Trim();
                if (!string.Equals(profile.Id, directoryId, StringComparison.OrdinalIgnoreCase))
                {
                    DoorpiBootDiagnostics.Log(
                        "user-profile-directory-mismatch",
                        $"directory={directoryId}; profile={profile.Id}");
                    continue;
                }

                if (!recovered.TryGetValue(profile.Id, out UserProfile? existing) ||
                    profile.LastUsed > existing.LastUsed)
                {
                    recovered[profile.Id] = profile;
                }
            }

            var users = recovered.Values
                .OrderBy(user => user.DateCreated == DateTime.MinValue ? DateTime.MaxValue : user.DateCreated)
                .ThenBy(user => user.Id, StringComparer.OrdinalIgnoreCase)
                .ToList();
            EnsureOneAdmin(users);
            return users;
        }

        private static UserProfile? TryLoadSingleUserProfile(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                string json = SafeReadAllText(path);
                if (string.IsNullOrWhiteSpace(json) || json.IndexOf('\0') >= 0) return null;
                UserProfile? profile = JsonSerializer.Deserialize<UserProfile>(json);
                if (profile == null) return null;
                UnprotectUserProfile(profile);
                profile.PinCode = NormalizePinCode(profile.PinCode);
                profile.AdminBlockedStoreIds ??= new List<string>();
                return profile;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                DoorpiBootDiagnostics.Log("user-profile-read-failed", $"path={path}; error={ex.Message}");
                return null;
            }
        }

        private static bool TryLoadUserProfilesFile(string path, out List<UserProfile> users, out bool normalized)
        {
            normalized = false;
            users = new List<UserProfile>();
            if (!File.Exists(path)) return false;
            try
            {
                string json = SafeReadAllText(path);
                if (string.IsNullOrWhiteSpace(json) || json.IndexOf('\0') >= 0) return false;
                users = JsonSerializer.Deserialize<List<UserProfile>>(json) ?? throw new JsonException("Índice de perfis inválido.");
                normalized = users.Any(user => string.IsNullOrWhiteSpace(user.Id)) ||
                    (users.Count > 0 && !users.Any(user => user.IsAdmin));
                foreach (var user in users.Where(user => string.IsNullOrWhiteSpace(user.Id)))
                    user.Id = MakeUserId(user.Name);
                foreach (var user in users)
                {
                    UnprotectUserProfile(user);
                    user.PinCode = NormalizePinCode(user.PinCode);
                    user.AdminBlockedStoreIds ??= new List<string>();
                }
                EnsureOneAdmin(users);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                DoorpiBootDiagnostics.Log("user-index-read-failed", $"path={path}; error={ex.Message}");
                users = new List<UserProfile>();
                return false;
            }
        }

        private string ReadCurrentUserId()
        {
            foreach (string path in new[] { currentUserFile, currentUserFile + ".bak" })
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    string id = SafeReadAllText(path).Trim();
                    if (!string.IsNullOrWhiteSpace(id) && id.IndexOf('\0') < 0)
                        return id;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    DoorpiBootDiagnostics.Log("current-user-read-failed", $"path={path}; error={ex.Message}");
                }
            }
            return "";
        }

        private static void EnsureOneAdmin(List<UserProfile> users)
        {
            if (users.Count == 0) return;
            if (users.Any(u => u.IsAdmin)) return;

            var first = users
                .Where(u => !string.IsNullOrWhiteSpace(u.Name))
                .OrderBy(u => u.DateCreated == DateTime.MinValue ? DateTime.MaxValue : u.DateCreated)
                .ThenBy(u => u.LastUsed == DateTime.MinValue ? DateTime.MaxValue : u.LastUsed)
                .FirstOrDefault()
                ?? users.First();
            first.IsAdmin = true;
        }

        private sealed record ProfilePolicy(string Stamp, HashSet<string> AdminIds, string[] BlockedStores, bool ForceSteamSelection);
        private ProfilePolicy? _profilePolicy;

        private ProfilePolicy ReadProfilePolicy()
        {
            string stamp = Doorpi.Storage.StateStorage.ReadChangeStamp([profilesFile]);
            var cached = Volatile.Read(ref _profilePolicy);
            if (cached?.Stamp == stamp) return cached;

            // Use the normal recovery path when the primary index is unavailable.
            bool primary = TryLoadUserProfilesFile(profilesFile, out var users, out _);
            if (!primary) users = LoadUserProfiles();
            var admin = users.FirstOrDefault(u => u.IsAdmin) ?? users.OrderBy(u => u.DateCreated).FirstOrDefault();
            var policy = new ProfilePolicy(stamp,
                users.Where(u => u.IsAdmin).Select(u => u.Id).ToHashSet(StringComparer.OrdinalIgnoreCase),
                (admin?.AdminBlockedStoreIds ?? []).Select(NormalizeStorePolicyKey).Where(key => key.Length > 0)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToArray(), admin?.SteamForceAccountSelection == true);
            if (primary && stamp == Doorpi.Storage.StateStorage.ReadChangeStamp([profilesFile]))
                Volatile.Write(ref _profilePolicy, policy);
            return policy;
        }

        private bool IsCurrentUserAdmin() => ReadProfilePolicy().AdminIds.Contains(currentUserId);

        private static string NormalizeStorePolicyKey(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return "";
            value = value.Trim();
            return value switch
            {
                "Epic Games" => "Epic",
                "GOG Galaxy" => "GOG",
                "Riot Games" => "Riot",
                _ => value
            };
        }

        private HashSet<string> GetAdminBlockedStoreIds()
            => ReadProfilePolicy().BlockedStores.ToHashSet(StringComparer.OrdinalIgnoreCase);

        private HashSet<string> GetEffectiveBlockedStores()
        {
            var policy = ReadProfilePolicy();
            return policy.AdminIds.Contains(currentUserId) ? new(StringComparer.OrdinalIgnoreCase)
                : policy.BlockedStores.ToHashSet(StringComparer.OrdinalIgnoreCase);
        }

        private bool IsStoreBlockedForCurrentUser(string storeIdOrSource)
        {
            var policy = ReadProfilePolicy();
            return !policy.AdminIds.Contains(currentUserId) &&
                policy.BlockedStores.Contains(NormalizeStorePolicyKey(storeIdOrSource), StringComparer.OrdinalIgnoreCase);
        }

        private bool IsSteamAccountSelectionForced() => ReadProfilePolicy().ForceSteamSelection;

        private void SaveAdminStorePolicy(string storeId, bool blockedForNonAdmins, bool? forceSteamAccountSelection = null)
        {
            if (!IsCurrentUserAdmin()) return;

            var users = LoadUserProfiles();
            var admin = users.FirstOrDefault(u => u.IsAdmin)
                        ?? users.OrderBy(u => u.DateCreated).FirstOrDefault();
            if (admin == null) return;

            admin.AdminBlockedStoreIds ??= new List<string>();
            string key = NormalizeStorePolicyKey(storeId);
            admin.AdminBlockedStoreIds.RemoveAll(s => string.Equals(NormalizeStorePolicyKey(s), key, StringComparison.OrdinalIgnoreCase));
            if (blockedForNonAdmins && !string.IsNullOrWhiteSpace(key))
                admin.AdminBlockedStoreIds.Add(key);

            if (forceSteamAccountSelection.HasValue)
                admin.SteamForceAccountSelection = forceSteamAccountSelection.Value;

            SaveUserProfiles(users);
            if (string.Equals(admin.Id, currentUserId, StringComparison.OrdinalIgnoreCase))
                SaveUserProfile(admin);
        }

        private void SaveUserProfiles(List<UserProfile> users)
        {
            EnsureOneAdmin(users);
            var storageUsers = users.Select(CloneUserProfileForStorage).ToList();
            var writes = new Dictionary<string, string?>
            {
                [profilesFile] = JsonSerializer.Serialize(storageUsers, IndentedJsonOptions)
            };
            foreach (var user in storageUsers.Where(item => !string.IsNullOrWhiteSpace(item.Id)))
            {
                if (user.Id.IndexOfAny(new[] { '/', '\\', ':', '.' }) >= 0)
                    throw new InvalidDataException("Identidade de perfil inválida.");
                writes[Path.Combine(dataFolder, "users", user.Id, "user.json")] = JsonSerializer.Serialize(user, IndentedJsonOptions);
            }
            Doorpi.Storage.StateStorage.WriteBatch(writes);
        }

        private static string MakeUserId(string name)
        {
            var clean = new string((name ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(clean)) clean = "user";
            string suffix = Convert.ToHexString(Guid.NewGuid().ToByteArray())[..8].ToLowerInvariant();
            return $"{clean}-{suffix}";
        }

        private static string SafePathSegment(string value)
        {
            var clean = string.Concat((value ?? "").Where(c => !Path.GetInvalidFileNameChars().Contains(c))).Trim();
            return string.IsNullOrWhiteSpace(clean) ? "default" : clean;
        }

        private static string SafeIntroId(string value)
        {
            var clean = Regex.Replace(value ?? "", @"[^\p{L}\p{Nd}_-]+", "-").Trim('-').ToLowerInvariant();
            return string.IsNullOrWhiteSpace(clean) ? "intro" : clean;
        }

        private static string SafeBrowserProfileToken(string value)
        {
            var clean = Regex.Replace(value ?? "", @"[^\p{L}\p{Nd}]+", "_").Trim('_').ToLowerInvariant();
            return string.IsNullOrWhiteSpace(clean) ? "default" : clean;
        }

        private const string ProtectedValuePrefix = "dpapi:";
        private static readonly byte[] ProtectedValueEntropy =
            System.Text.Encoding.UTF8.GetBytes("Doorpi.LocalUserSecret.v1");

        private static string ProtectLocalUserSecret(string value)
        {
            if (string.IsNullOrEmpty(value) || value.StartsWith(ProtectedValuePrefix, StringComparison.Ordinal))
                return value ?? "";

            try
            {
                var bytes = System.Text.Encoding.UTF8.GetBytes(value);
                var protectedBytes = ProtectedData.Protect(bytes, ProtectedValueEntropy, DataProtectionScope.CurrentUser);
                return ProtectedValuePrefix + Convert.ToBase64String(protectedBytes);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Secrets] Falha ao proteger segredo local: " + ex.Message);
                return value;
            }
        }

        private static string UnprotectLocalUserSecret(string value)
        {
            if (string.IsNullOrEmpty(value) || !value.StartsWith(ProtectedValuePrefix, StringComparison.Ordinal))
                return value ?? "";

            try
            {
                var payload = Convert.FromBase64String(value[ProtectedValuePrefix.Length..]);
                var bytes = ProtectedData.Unprotect(payload, ProtectedValueEntropy, DataProtectionScope.CurrentUser);
                return System.Text.Encoding.UTF8.GetString(bytes);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Secrets] Falha ao descriptografar segredo local: " + ex.Message);
                return "";
            }
        }

        private static string NormalizePinCode(string value)
        {
            var pin = new string((value ?? "").Where(char.IsDigit).Take(4).ToArray());
            return pin.Length == 0 || pin.Length == 4 ? pin : "";
        }

        private static UserProfile CloneUserProfileForStorage(UserProfile profile)
        {
            var json = JsonSerializer.Serialize(profile);
            var clone = JsonSerializer.Deserialize<UserProfile>(json) ?? new UserProfile();
            clone.SteamGridApiKey = ProtectLocalUserSecret(clone.SteamGridApiKey);
            clone.PinCode = ProtectLocalUserSecret(clone.PinCode);
            return clone;
        }

        private static void UnprotectUserProfile(UserProfile profile)
        {
            profile.SteamGridApiKey = UnprotectLocalUserSecret(profile.SteamGridApiKey);
            profile.PinCode = UnprotectLocalUserSecret(profile.PinCode);
        }

        private static void WriteUserProfileFile(string path, UserProfile profile)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            DurableFileStore.WriteAllText(
                path,
                JsonSerializer.Serialize(CloneUserProfileForStorage(profile), IndentedJsonOptions),
                keepBackup: true);
        }

        private static string GetMediaAppKey(MediaAppModel app)
        {
            if (!string.IsNullOrWhiteSpace(app.Id)) return SafeBrowserProfileToken(app.Id);
            var source = !string.IsNullOrWhiteSpace(app.Url) ? app.Url : app.Name;
            if (string.IsNullOrWhiteSpace(source)) return "app";
            return Convert.ToHexString(System.Security.Cryptography.MD5.HashData(
                System.Text.Encoding.UTF8.GetBytes(source)))[..10].ToLowerInvariant();
        }

        private List<string> NormalizeSharedUserIds(MediaAppModel app)
        {
            var ids = new List<string>();
            if (app.SharedWithUserIds != null) ids.AddRange(app.SharedWithUserIds);
            if (!string.IsNullOrWhiteSpace(app.SharedWithUserId)) ids.Add(app.SharedWithUserId);
            return ids
                .Where(id => !string.IsNullOrWhiteSpace(id) && !string.Equals(id, app.OwnerUserId, StringComparison.OrdinalIgnoreCase))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private void ApplySharedUserNames(MediaAppModel app, IReadOnlyList<UserProfile>? users = null)
        {
            users ??= LoadUserProfiles();
            var ids = NormalizeSharedUserIds(app);
            app.SharedWithUserIds = ids;
            app.SharedWithUserId = ids.FirstOrDefault() ?? "";
            app.SharedWithUserNames = ids
                .Select(id => users.FirstOrDefault(u => string.Equals(u.Id, id, StringComparison.OrdinalIgnoreCase))?.Name ?? "")
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .ToList();
            app.SharedWithUserName = app.SharedWithUserNames.FirstOrDefault() ?? "";
        }

        private void SetActiveUser(
            UserProfile profile,
            bool migrateLegacyFiles,
            bool startSessionTasks = true)
        {
            if (!string.IsNullOrWhiteSpace(currentUserId) &&
                !string.Equals(currentUserId, profile.Id, StringComparison.OrdinalIgnoreCase))
            {
                FinalizeMediaHistorySession(saveEligibleActivity: true);
            }
            if (string.IsNullOrWhiteSpace(profile.Id)) profile.Id = MakeUserId(profile.Name);
            ResetCatalogReview();
            CancelScheduledCredentialSync();
            _socialSignIn?.Cancel();
            currentUserId = profile.Id;
            Interlocked.Increment(ref _themeProfileGeneration);
            ResetRetroSession();
            ResetSteamProfileSession();
            _lastCacheBuilt = DateTime.MinValue;
            currentUserDataFolder = Path.Combine(dataFolder, "users", currentUserId);
            Directory.CreateDirectory(currentUserDataFolder);
            ResetControlConfigurationForActiveUser();

            userFile = Path.Combine(currentUserDataFolder, "user.json");
            gamesFile = Path.Combine(currentUserDataFolder, "games.json");
            gameHistoryFile = Path.Combine(currentUserDataFolder, "game-history.json");
            mediaHistoryFile = Path.Combine(currentUserDataFolder, "media-history.json");
            foldersFile = Path.Combine(currentUserDataFolder, "folders.json");
            appCacheFile = Path.Combine(currentUserDataFolder, "appcache.json");
            mediaFile = Path.Combine(currentUserDataFolder, "media.json");
            storesFile = Path.Combine(currentUserDataFolder, "stores.json");

            if (migrateLegacyFiles)
            {
                CopyLegacyFile("games.json", gamesFile);
                CopyLegacyFile("game-history.json", gameHistoryFile);
                CopyLegacyFile("media-history.json", mediaHistoryFile);
                CopyLegacyFile("folders.json", foldersFile);
                CopyLegacyFile("appcache.json", appCacheFile);
                CopyLegacyFile("media.json", mediaFile);
            }

            // Until selection only the paths are needed by the picker.
            if (!startSessionTasks && !migrateLegacyFiles) return;

            if (!File.Exists(gamesFile)) SafeWriteAllText(gamesFile, "[]");
            InitializeGameHistoryForActiveUser();
            if (!File.Exists(mediaHistoryFile)) SafeWriteAllText(mediaHistoryFile, "[]");
            SanitizeMediaHistoryForActiveUser();
            if (!File.Exists(foldersFile)) SafeWriteAllText(foldersFile, "[]");
            if (!File.Exists(mediaFile)) SafeWriteAllText(mediaFile, "[]");
            if (!File.Exists(storesFile)) SafeWriteAllText(storesFile, "[]");

            if (startSessionTasks)
            {
                ScheduleProfileSync(profile.Id, notifyFailure: true, delayMs: 150);
                ScheduleCredentialSync(profile.Id, delayMs: 250, forcePull: true);
            }
            DurableFileStore.WriteAllText(currentUserFile, currentUserId, keepBackup: true);
        }

        private void CopyLegacyFile(string fileName, string target)
        {
            try
            {
                string source = Path.Combine(dataFolder, fileName);
                if (File.Exists(source) && !File.Exists(target)) File.Copy(source, target);
            }
            catch (Exception ex) { Debug.WriteLine($"[Users] Falha ao migrar {fileName}: {ex.Message}"); }
        }

        private void SendUsersToUI(bool requireSelection, List<UserProfile>? profiles = null)
        {
            var users = (profiles ?? LoadUserProfiles()).OrderByDescending(u => u.LastUsed)
                .Select(UserProfilePickerPayload).ToList();
            bool sessionActive = _interactiveUserSessionStarted;
            bool effectiveRequireSelection = requireSelection || !sessionActive;
            string activeUserId = sessionActive ? currentUserId : "";
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "usersList",
                    users,
                    currentUserId = activeUserId,
                    sessionActive,
                    requireSelection = effectiveRequireSelection
                })));
        }

        private void SendUsersDataToUI()
        {
            var users = LoadUserProfiles().OrderByDescending(u => u.LastUsed).Select(UserProfilePickerPayload).ToList();
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "usersData",
                    users,
                    currentUserId
                })));
        }

        private static object UserProfilePickerPayload(UserProfile user) => new
        {
            user.Id,
            user.Name,
            PhotoBase64 = user.AvatarFromGame && user.GameAvatarUrl.Length > 0 ? user.GameAvatarUrl : user.PhotoBase64,
            user.AvatarFromGame,
            user.GameAvatarUrl,
            user.PhotoSource,
            user.PhotoSourceUrl,
            user.PhotoSteamGridAssetId,
            user.PhotoCropX,
            user.PhotoCropY,
            user.PhotoZoom,
            user.IsAdmin,
            HasPin = !string.IsNullOrWhiteSpace(user.PinCode)
        };

        private void PostUserTransitionStart(string mode, UserProfile user, bool showTransition = true)
        {
            void Send() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "userSwitchStart",
                    mode,
                    showTransition,
                    user = UserProfilePickerPayload(user)
                }));

            if (Dispatcher.CheckAccess()) Send();
            else Dispatcher.Invoke(Send);
        }

        private void PostUserTransitionComplete(string mode, bool showTransition, bool restartAudio, bool waitForHomeReady = true)
        {
            void Send() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "userSwitchComplete",
                    mode,
                    showTransition,
                    restartAudio,
                    waitForHomeReady
                }));

            if (Dispatcher.CheckAccess()) Send();
            else Dispatcher.Invoke(Send);
        }

        private int _consoleShellExplorerStartupStarted = 0;
        private int _consoleShellIntroSkippable = 0;
        private int _consoleShellExplorerReady = 0;
        private int _consoleShellPostIntroFocusRunning = 0;
        private int _initializeStarted = 0;

        private void StartConsoleShellExplorerStartupForIntro()
        {
            if (!RequiresConsoleShellStartupGate())
                return;

            if (Interlocked.Exchange(ref _consoleShellExplorerStartupStarted, 1) == 1)
                return;

            DoorpiBootDiagnostics.Log("console-shell-start");
            _ = Task.Run(async () =>
            {
                try
                {
                    bool explorerAlreadyRunning = await WaitForExplorerAlreadyRunningInFirstSecondAsync().ConfigureAwait(false);
                    DoorpiBootDiagnostics.Log("console-shell-first-second", $"explorerAlreadyRunning={explorerAlreadyRunning}");

                    if (explorerAlreadyRunning)
                    {
                        await Dispatcher.InvokeAsync(MarkConsoleShellIntroSkippable);
                    }
                    else
                    {
                        await Dispatcher.InvokeAsync(EnsureExplorerIsRunningInBackstage);
                    }

                    bool ready = await WaitForExplorerProcessReadyAsync().ConfigureAwait(false);
                    DoorpiBootDiagnostics.Log("console-shell-explorer-process-ready", $"ready={ready}");
                    if (!ready)
                    {
                        DoorpiBootDiagnostics.Log("console-shell-explorer-ready-fallback");
                    }

                    await Dispatcher.InvokeAsync(() =>
                    {
                        ReleaseDoorpiTopmost();
                        FocusDoorpiMainWebView(onlyIfFocusLost: false);
                        MarkConsoleShellExplorerReady();
                    });
                }
                catch (Exception ex)
                {
                    DoorpiBootDiagnostics.Log("console-shell-error", ex.Message);
                    Debug.WriteLine("[Boot] Falha ao preparar explorer para intro: " + ex.Message);
                }
            });
        }

        private async Task<bool> WaitForExplorerAlreadyRunningInFirstSecondAsync()
        {
            for (int i = 0; i < 10; i++)
            {
                if (IsExplorerProcessRunning())
                    return true;

                await Task.Delay(100).ConfigureAwait(false);
            }

            return IsExplorerProcessRunning();
        }

        private bool IsExplorerProcessRunning()
        {
            try { return WindowsShellEnvironment.IsExplorerRunning(); }
            catch { return false; }
        }

        private async Task<bool> WaitForConsoleShellPassiveStabilizationAsync(int settleMs)
        {
            var startedAt = DateTime.UtcNow;
            bool sawExplorer = false;
            while ((DateTime.UtcNow - startedAt).TotalMilliseconds < 12000)
            {
                if (IsExplorerProcessRunning())
                {
                    sawExplorer = true;
                    _ = Dispatcher.BeginInvoke(new Action(MarkConsoleShellIntroSkippable));
                    break;
                }
                await Task.Delay(100).ConfigureAwait(false);
            }

            if (!sawExplorer)
                return false;

            await Task.Delay(settleMs).ConfigureAwait(false);
            return true;
        }

        private void MarkConsoleShellExplorerReady()
        {
            if (Interlocked.Exchange(ref _consoleShellExplorerReady, 1) == 1)
                return;

            DoorpiBootDiagnostics.Log("console-shell-explorer-ready");
            TryCompleteNativeBootIntroHandoff();
            TryReleaseInitialUserGate("console-shell-ready");
            if (webView?.CoreWebView2 != null)
            {
                StartHomeWebViewHealthWatch("console-shell-ready", 2500);
            }
            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(
                    "{\"type\":\"consoleShellExplorerReady\"}");
            }
            catch { }
            try
            {
                webView?.CoreWebView2?.ExecuteScriptAsync(
                    "window.__doorpiConsoleShellExplorerReady=true; window.dispatchEvent(new CustomEvent('doorpi:console-shell-ready'));");
            }
            catch { }
        }

        private async Task WaitForConsoleShellReadyBeforeHomeWebViewAsync()
        {
            if (!RequiresConsoleShellStartupGate())
                return;

            if (Volatile.Read(ref _consoleShellExplorerReady) == 1)
                return;

            DoorpiBootDiagnostics.Log("home-webview-wait-shell-start");
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 22000)
            {
                if (Volatile.Read(ref _consoleShellExplorerReady) == 1)
                {
                    DoorpiBootDiagnostics.Log("home-webview-wait-shell-ready", $"elapsedMs={sw.ElapsedMilliseconds}");
                    return;
                }

                await Task.Delay(100);
            }

            DoorpiBootDiagnostics.Log("home-webview-wait-shell-timeout", $"elapsedMs={sw.ElapsedMilliseconds}");
        }

        private void MarkConsoleShellIntroSkippable()
        {
            if (Interlocked.Exchange(ref _consoleShellIntroSkippable, 1) == 1)
                return;

            DoorpiBootDiagnostics.Log("console-shell-intro-skippable");
            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(
                    "{\"type\":\"consoleShellIntroSkippable\"}");
            }
            catch { }
        }

        private async Task<bool> WaitForExplorerProcessReadyAsync()
        {
            bool sawExplorerProcess = false;
            int shellReadySamples = 0;

            for (int i = 0; i < 70; i++)
            {
                try
                {
                    if (WindowsShellEnvironment.IsExplorerRunning())
                    {
                        sawExplorerProcess = true;
                        if (IsExplorerShellSurfaceReady())
                        {
                            shellReadySamples++;
                            if (shellReadySamples >= 3)
                            {
                                await Task.Delay(700).ConfigureAwait(false);
                                return true;
                            }
                        }
                        else
                        {
                            shellReadySamples = 0;
                        }
                    }
                }
                catch { }

                await Task.Delay(100).ConfigureAwait(false);
            }

            if (sawExplorerProcess)
            {
                await Task.Delay(2200).ConfigureAwait(false);
                return true;
            }

            return false;
        }

        private bool IsExplorerShellSurfaceReady()
        {
            try
            {
                if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero)
                    return true;

                var shell = GetShellWindow();
                return shell != IntPtr.Zero && shell != _mainWindowHandle;
            }
            catch
            {
                return false;
            }
        }

        private async Task WaitForConsoleShellReadyForUserTransitionAsync()
        {
            if (!RequiresConsoleShellStartupGate())
                return;

            if (Volatile.Read(ref _consoleShellExplorerReady) == 1)
                return;

            await WaitForExplorerProcessReadyAsync().ConfigureAwait(false);

            await Dispatcher.InvokeAsync(() =>
            {
                ReleaseDoorpiTopmost();
                FocusDoorpiMainWebView(onlyIfFocusLost: false);
            });
        }

        private void RestoreDoorpiFocusAfterIntroHandoff()
        {
            if (!RequiresConsoleShellStartupGate())
                return;

            if (Interlocked.Exchange(ref _consoleShellPostIntroFocusRunning, 1) == 1)
                return;

            _ = Task.Run(async () =>
            {
                try
                {
                    int[] delays = { 0, 180, 420 };
                    foreach (int delay in delays)
                    {
                        if (delay > 0)
                            await Task.Delay(delay).ConfigureAwait(false);

                        await Dispatcher.InvokeAsync(() =>
                        {
                            ReleaseDoorpiTopmost();
                            FocusDoorpiMainWebView(onlyIfFocusLost: false);
                        });
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _consoleShellPostIntroFocusRunning, 0);
                }
            });
        }

        private void FocusDoorpiMainWebView(bool onlyIfFocusLost)
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Maximized;

            this.Show();
            var hwnd = _mainWindowHandle != IntPtr.Zero
                ? _mainWindowHandle
                : new System.Windows.Interop.WindowInteropHelper(this).Handle;

            if (onlyIfFocusLost && GetForegroundWindow() == hwnd)
                return;

            if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
            else ShowWindow(hwnd, 5);

            SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
            BringWindowToTop(hwnd);
            SwitchToThisWindow(hwnd, true);
            SetForegroundWindow(hwnd);
            Activate();
            webView?.Focus();
            Keyboard.Focus(webView);
            NotifyDoorpiWebFocusRestored();
        }

        private void NotifyDoorpiWebFocusRestored()
        {
            try
            {
                webView?.CoreWebView2?.ExecuteScriptAsync(@"
                    (() => {
                        window._isDoorpiFocused = true;
                        window.isDoorpiFocused = true;
                        try { window.dispatchEvent(new Event('doorpi:native-focus-restored')); } catch {}
                        try {
                            if (window._isIntroComplete) {
                                window._startSystemAudio?.(true);
                            }
                        } catch {}
                    })();
                ");
            }
            catch { }
        }

        private object BuildCurrentUserPayload(UserProfile user)
        {
            var policy = ReadProfilePolicy();
            return new
            {
                type = "currentUserUpdated",
                user = new
                {
                    user.Id,
                    user.Name,
                    user.PhotoBase64,
                    user.CoverBase64,
                    user.CoverSource,
                    user.CoverSourceUrl,
                    user.CoverSteamGridAssetId,
                    user.CoverContentHash,
                    user.CoverUsesMostPlayedGame,
                    user.AvatarFromGame,
                    user.GameAvatarUrl,
                    user.PhotoSource,
                    user.PhotoSourceUrl,
                    user.PhotoSteamGridAssetId,
                    user.PhotoCropX,
                    user.PhotoCropY,
                    user.PhotoZoom,
                    user.IsAdmin,
                    user.DateCreated,
                    user.LastUsed,
                    user.ApplicationHistoryEnabled,
                    SocialConnectionName = SocialEnabled ? user.SocialConnectionName : "",
                    ArtworkProvider = user.PreferredArtworkProvider,
                    HasSteamGridApiKey = !string.IsNullOrWhiteSpace(user.SteamGridApiKey),
                    HasPin = !string.IsNullOrWhiteSpace(user.PinCode)
                },
                currentUserId,
                isAdmin = policy.AdminIds.Contains(currentUserId),
                blockedStoreIds = policy.BlockedStores,
                steamForceAccountSelection = policy.ForceSteamSelection
            };
        }

        private void ClearHomeUi()
        {
            Dispatcher.Invoke(() =>
            {
                webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"clearGamesGrid\"}");
                webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"clearMediaGrid\"}");
                webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"nativeAppsLoaded\",\"apps\":[]}");
            });
        }
        private void LoadCurrentUserIntoUI()
        {
            BootStartupTrace.Record("profile-ui-data-send-start");
            BootStartupTrace.RecordProcess(Environment.ProcessId, "DoorpiMain", "profile-host-process-metrics");
            _interactiveUserSessionStarted = true;
            if (!_trophyServicesStarted)
            {
                _trophyServicesStarted = true;
                StartLibraryTrophies();
                StartSteamCacheMonitor();
                StartEpicLibraryMonitor();
            }
            RecoverProfileGameSaves();
            RecoverInterruptedGameplaySession();
            ScheduleSocialSync(currentUserId,verifyConnection:true);
            if (Doorpi.Storage.StateStorage.Exists(RetroLocalPath(currentUserId)))
                ScheduleRetroRefresh(currentUserId, _themeProfileGeneration, true);
            ArmMainUiGamepadStartupGrace(RequiresConsoleShellStartupGate() ? 8000 : 2000);
            StartHomeWebViewHealthWatch("user-session-loaded", RequiresConsoleShellStartupGate() ? 5000 : 2500);
            ClearHomeUi();

            var user = LoadUserProfile();
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(BuildCurrentUserPayload(user))));

            var iconCatalog = new Lazy<AppCacheModel?>(LoadAppCache);
            using (BootStartupTrace.Measure("profile-games")) LoadGamesIntoUI(iconCatalog);
            using (BootStartupTrace.Measure("profile-media"))
            {
                var apps = LoadMediaApps();
                if (apps.Count > 0) SendMediaAppsToUI(apps, iconCatalog);
            }
            if (BootStartupTrace.Enabled) _ = TraceSettledProfileMemoryAsync(currentUserId, _themeProfileGeneration);
            _ = RunSessionMaintenanceAsync(currentUserId, _themeProfileGeneration);
        }

        private bool IsCurrentSession(string owner, long generation)
            => _interactiveUserSessionStarted && owner == currentUserId &&
               generation == Interlocked.Read(ref _themeProfileGeneration) && _cleanupAndExitStarted == 0;

        private async Task RunSessionMaintenanceAsync(string owner, long generation)
        {
            try
            {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ContextIdle);
                if (!IsCurrentSession(owner, generation)) return;
                ResumePendingSteamImport(owner);
                ScheduleEmulatorLibraryReconcile(force: true);
                BeginStartupUpdateCheck();
                try
                {
                    await Task.Run(async () =>
                    {
                        await WaitForGameSessionIdleAsync().ConfigureAwait(false);
                        if (!IsCurrentSession(owner, generation)) return;
                        BackfillSteamHistoryArtwork(owner, generation);
                        await RefreshSessionLibraryAsync(owner, generation).ConfigureAwait(false);
                        if (IsCurrentSession(owner, generation))
                            _ = ProcessImportArtworkAsync(owner, generation, backfill: true);
                        if (IsCurrentSession(owner, generation) && LoadGames().Any(game => game.AutoAddedByBootstrap &&
                            (game.IsPendingArtwork || game.ArtworkSource == "steam-cdn")))
                            StartStoreArtworkRefresh();
                    });
                }
                catch (Exception ex) { DoorpiBootDiagnostics.Log("session-library-maintenance-failed", ex.GetType().Name); }
                if (!IsCurrentSession(owner, generation)) return;
                await Task.Run(() => InitializeStoreLaunchersAsync(owner, generation));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { DoorpiBootDiagnostics.Log("session-maintenance-failed", ex.GetType().Name); }
        }

        private void SwitchToUser(UserProfile user)
        {
            if (Interlocked.Exchange(ref _userSwitchInProgress, 1) == 1)
                return;

            bool isRealAccountSwitch =
                _interactiveUserSessionStarted &&
                !string.Equals(currentUserId, user.Id, StringComparison.OrdinalIgnoreCase);

            bool isInitialLogin = !_interactiveUserSessionStarted;
            bool shouldShowTransition = isInitialLogin || isRealAccountSwitch;
            string transitionMode = isRealAccountSwitch ? "switch" : "initial";

            if (shouldShowTransition)
                PostUserTransitionStart(transitionMode, user);

            _ = Task.Run(async () =>
            {
                try
                {
                    TouchSelectedUser(user);
                    if (isRealAccountSwitch)
                        await Task.Delay(150).ConfigureAwait(false);

                    List<Task> closeTasks = new();
                    if (isRealAccountSwitch)
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            closeTasks = BeginLogoutCurrentSessionsForUserSwitch();
                        });

                        await WaitForUserLogoutSessionsToCloseAsync(closeTasks).ConfigureAwait(false);
                        await Task.Delay(350).ConfigureAwait(false);
                    }

                    SetActiveUser(user, migrateLegacyFiles: false);

                    await Dispatcher.InvokeAsync(LoadCurrentUserIntoUI);
                    await WaitForConsoleShellReadyForUserTransitionAsync().ConfigureAwait(false);

                    PostUserTransitionComplete(
                        transitionMode,
                        showTransition: shouldShowTransition,
                        restartAudio: shouldShowTransition,
                        waitForHomeReady: shouldShowTransition);
                    string mediaPath = Path.Combine(dataFolder, "users", user.Id, "media.json");
                    long generation = Interlocked.Read(ref _themeProfileGeneration);
                    _ = Task.Run(async () =>
                    {
                        if (!IsCurrentSession(user.Id, generation)) return;
                        try { await SynchronizeNativeAppsAsync(user.Id, mediaPath, addMissingApps: false).ConfigureAwait(false); }
                        catch (Exception ex) { DoorpiBootDiagnostics.Log("native-media-refresh-deferred", ex.GetType().Name); }
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[Users] Falha ao trocar usuario: " + ex.Message);
                    try
                    {
                        PostUserTransitionComplete(
                            transitionMode,
                            showTransition: shouldShowTransition,
                            restartAudio: false,
                            waitForHomeReady: false);
                    }
                    catch { }
                }
                finally
                {
                    Interlocked.Exchange(ref _userSwitchInProgress, 0);
                }
            });
        }

        private void TouchSelectedUser(UserProfile user)
        {
            if (user.Id.IndexOfAny(new[] { '/', '\\', ':', '.' }) >= 0)
                throw new InvalidDataException("Identidade de perfil inválida.");
            string path = Path.Combine(dataFolder, "users", user.Id, "user.json");
            user.LastUsed = DateTime.Now;
            string patch = JsonSerializer.Serialize(new { user.LastUsed });
            Doorpi.Storage.StateStorage.ExecuteTransaction(() =>
            {
                var syncStore = new ProfileSync.ProfileSyncLocalStore(Path.GetDirectoryName(path)!);
                var proof = syncStore.ReadVerification();
                bool onlyUpdatingLastUsed = proof != null && proof.Stamp == syncStore.SourceStamp()
                    && Doorpi.Storage.StateStorage.Exists(path);
                foreach (string target in new[] { profilesFile, path })
                {
                    long revision = Doorpi.Storage.StateStorage.GetRevision(target);
                    if (revision == 0 && target == path) WriteUserProfileFile(path, user);
                    else Doorpi.Storage.StateStorage.UpdateCollectionItem(target, user.Id, patch, revision);
                }
                if (onlyUpdatingLastUsed) syncStore.WriteVerification(proof! with { Stamp = syncStore.SourceStamp() });
            });
        }

        private List<Task> BeginLogoutCurrentSessionsForUserSwitch()
        {
            var closeTasks = new List<Task>();

            try { _backgroundAppMonitorCts?.Cancel(); } catch { }
            try { _desktopVkb?.Close(); _desktopVkb = null; } catch { }
            try { ClearExecutionLock(); } catch { }

            CloseCurrentGameForUserSwitch();
            closeTasks.AddRange(CloseCurrentStoreForUserSwitch());
            CloseCurrentWebAppForUserSwitch();
            CloseExecutableAppsForUserSwitch();

            try { ClearExecutionLock(); } catch { }
            try { SendGameLaunchStatus("gameLaunchDone"); } catch { }
            try { SendRuntimeSessionsToUI(); } catch { }
            try { ForceFocus(); } catch { }

            return closeTasks;
        }

        private void CloseCurrentGameForUserSwitch()
        {
            bool hadGameSession = _gameSession != null;
            if (!hadGameSession) return;

            var killed = new HashSet<int>();

            void Kill(Process? process)
            {
                if (process == null) return;
                try
                {
                    if (SafeHasExited(process)) return;
                    if (!killed.Add(process.Id)) return;
                    process.Kill(true);
                    process.WaitForExit(1800);
                }
                catch
                {
                    try
                    {
                        if (!SafeHasExited(process))
                            process.Kill();
                    }
                    catch { }
                }
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(_lockedGameProcessName))
                {
                    foreach (var process in Process.GetProcessesByName(_lockedGameProcessName))
                        Kill(process);
                }
            }
            catch { }

            try { Kill(_pendingLaunchProcess); } catch { }

            try
            {
                if (_currentGameHwnd != IntPtr.Zero)
                {
                    GetWindowProcessId(_currentGameHwnd, out uint pidRaw);
                    if (pidRaw != 0)
                        Kill(Process.GetProcessById((int)pidRaw));
                }
            }
            catch { }

            try
            {
                if (_gameSessionActive || !string.IsNullOrWhiteSpace(_activeSessionGameId))
                    CommitActiveSession();
            }
            catch { }

            ClearGameWindowSession();
            _storeChildGameActive = false;
            _storeChildGameStoreId = "";
            _storeChildGameId = "";
        }

        private List<Task> CloseCurrentStoreForUserSwitch()
        {
            var closeTasks = new List<Task>();
            if (!_isStoreLauncherSession) return closeTasks;

            string? launcherExe = _storeLauncherExe;
            bool closingEpic = IsEpicStoreId(_activeStoreId);
            HashSet<int> processIds = new();
            try { processIds = GetStoreLauncherProcessIdsForClose(); } catch { }

            try { CloseStoreSessionCompletely(); } catch { }

            if (!closingEpic && !string.IsNullOrWhiteSpace(launcherExe))
            {
                closeTasks.Add(Task.Run(() =>
                {
                    try { KillLauncherProcessTree(launcherExe, processIds); } catch { }
                }));
            }

            return closeTasks;
        }

        private void CloseCurrentWebAppForUserSwitch()
        {
            try
            {
                if (_ytWebView != null || _webAppWindow != null || _popupWindow != null)
                    CloseYouTubeInline(skipStoreCompletion: true);
            }
            catch
            {
                try { _popupWindow?.Close(); } catch { }
                try { _webAppWindow?.Close(); } catch { }
                try { _ytWebView?.Dispose(); } catch { }
                try { _popupWebView?.Dispose(); } catch { }
                ClearWebAppSession();
            }
        }

        private void CloseExecutableAppsForUserSwitch()
        {
            var sessions = _executableAppSessions.Values.ToList();

            foreach (var session in sessions)
            {
                try { session.WatcherCts?.Cancel(); } catch { }
                try
                {
                    if (!string.IsNullOrWhiteSpace(session.Url))
                    {
                        var process = FindAliveMediaExeProcess(session.Url, session.Process);
                        KillMediaExeProcessTree(session.Url, process ?? session.Process);
                    }
                }
                catch { }
            }

            _executableAppSessions.Clear();
            _activeExecutableAppSessionKey = "";
        }

        private async Task WaitForUserLogoutSessionsToCloseAsync(List<Task> closeTasks)
        {
            if (closeTasks.Count > 0)
            {
                var allCloseTasks = Task.WhenAll(closeTasks);
                await Task.WhenAny(allCloseTasks, Task.Delay(5000)).ConfigureAwait(false);
            }

            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                bool hasPendingSession = false;
                try
                {
                    hasPendingSession = Dispatcher.Invoke(HasAnyPendingSession);
                }
                catch { }

                if (!hasPendingSession) break;
                await Task.Delay(150).ConfigureAwait(false);
            }
        }

        private void ResetCurrentUserContext()
        {
            ResetCatalogReview();
            CancelScheduledCredentialSync();
            _socialSignIn?.Cancel();
            Interlocked.Increment(ref _themeProfileGeneration);
            ResetRetroSession();
            ResetSteamProfileSession();
            _lastCacheBuilt = DateTime.MinValue;
            currentUserId = "";
            currentUserDataFolder = "";
            userFile = Path.Combine(dataFolder, "user.json");
            gamesFile = Path.Combine(dataFolder, "games.json");
            gameHistoryFile = Path.Combine(dataFolder, "game-history.json");
            mediaHistoryFile = Path.Combine(dataFolder, "media-history.json");
            foldersFile = Path.Combine(dataFolder, "folders.json");
            appCacheFile = Path.Combine(dataFolder, "appcache.json");
            mediaFile = Path.Combine(dataFolder, "media.json");
            displaySettingsFile = Path.Combine(dataFolder, "display-settings.json");
            storesFile = Path.Combine(dataFolder, "stores.json");
        }

        private void DeleteCurrentUserRootFiles()
        {
            try
            {
                if (File.Exists(currentUserFile)) File.Delete(currentUserFile);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Users] Falha ao limpar current-user.json: {ex.Message}");
            }

            string[] ghostFiles = { "user.json", "games.json", "game-history.json", "media-history.json", "media-metadata-probe.json", "folders.json", "appcache.json", "media.json" };
            foreach (var file in ghostFiles)
            {
                try
                {
                    string fp = Path.Combine(dataFolder, file);
                    if (File.Exists(fp)) File.Delete(fp);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Users] Falha ao limpar {file}: {ex.Message}");
                }
            }
        }

        private async Task HandleDeleteCurrentUserAsync()
        {
            if (Interlocked.Exchange(ref _userSwitchInProgress, 1) == 1)
                return;

            try
            {
                var users = LoadUserProfiles();
                var userToRemove = users.FirstOrDefault(u => string.Equals(u.Id, currentUserId, StringComparison.OrdinalIgnoreCase));
                if (userToRemove == null) return;
                if (userToRemove.IsAdmin)
                {
                    Dispatcher.Invoke(() =>
                        webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "adminPolicyBlocked",
                            kind = "admin-delete",
                            name = userToRemove.Name,
                            storeId = ""
                        })));
                    return;
                }

                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "userSwitchStart",
                        mode = "delete"
                    })));

                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"closeNavMenu\"}"));

                await Task.Delay(150).ConfigureAwait(false);

                List<Task> closeTasks = new();
                await Dispatcher.InvokeAsync(() =>
                {
                    closeTasks = BeginLogoutCurrentSessionsForUserSwitch();
                });

                await WaitForUserLogoutSessionsToCloseAsync(closeTasks).ConfigureAwait(false);
                await Task.Delay(350).ConfigureAwait(false);
                FinalizeMediaHistorySession(saveEligibleActivity: true);

                users = LoadUserProfiles();
                userToRemove = users.FirstOrDefault(u => string.Equals(u.Id, currentUserId, StringComparison.OrdinalIgnoreCase));

                if (userToRemove != null)
                {
                    CancelScheduledCredentialSync();
                    await _credentialSyncGate.WaitAsync().ConfigureAwait(false);
                    try
                    {
                        await DeleteWebViewProfilesForOwnerAsync(userToRemove.Id).ConfigureAwait(false);
                        users.RemoveAll(u => string.Equals(u.Id, userToRemove.Id, StringComparison.OrdinalIgnoreCase));
                        SaveUserProfiles(users);

                        try
                        {
                            ForceDeleteDirectory(Path.Combine(dataFolder, "users", userToRemove.Id));
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"Erro ao deletar pasta do usuÃ¡rio: {ex.Message}");
                        }
                    }
                    finally
                    {
                        _credentialSyncGate.Release();
                    }
                }

                ResetCurrentUserContext();
                DeleteCurrentUserRootFiles();
                _interactiveUserSessionStarted = false;

                if (users.Count > 0)
                {
                    ClearHomeUi();
                    SendUsersToUI(requireSelection: true);
                }
                else
                {
                    ClearHomeUi();
                    Dispatcher.Invoke(() =>
                        webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"showSetup\"}"));
                }

                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "userSwitchComplete",
                        mode = "delete",
                        showTransition = true,
                        restartAudio = true
                    })));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Users] Falha ao excluir usuario: " + ex.Message);
                try
                {
                    Dispatcher.Invoke(() =>
                        webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "userSwitchComplete",
                            mode = "delete",
                            showTransition = true,
                            restartAudio = false
                        })));
                }
                catch { }
            }
            finally
            {
                Interlocked.Exchange(ref _userSwitchInProgress, 0);
            }
        }
        private const uint KEYEVENTF_UNICODE = 0x0004;
        private DesktopVkbWindow? _desktopVkb;

        private const int MINIMUM_LAUNCH_ANIMATION_MS = 3000;
        private const int GAME_WINDOW_DETECTION_TIMEOUT_MS = 4 * 60 * 1000;
        private const int EXTERNAL_SESSION_MINIMIZE_GRACE_MS = 2500;
        private const int STORE_SUSPICIOUS_WINDOW_CLOSED_GRACE_MS = 6000;
        private DateTime _launchAnimationStartedUtc = DateTime.MinValue;
        private long _gameMinimizeAllowedAfterUtcTicks;
        private volatile bool _dialogModeActive = false;
        private int _dialogControllerGeneration;

        // ========================= FOCUS GUARD DE TRANSIÃ‡ÃƒO =========================


        /// <summary>
        /// Aguarda atÃ© que o tempo mÃ­nimo de animaÃ§Ã£o de seguranÃ§a tenha passado desde "gameLaunching".
        /// Garante que a tela de carregamento sempre seja exibida por pelo menos MINIMUM_LAUNCH_ANIMATION_MS.
        /// </summary>
        private async Task EnsureMinimumAnimationTimeAsync(CancellationToken token)
        {
            var elapsed = (DateTime.UtcNow - _launchAnimationStartedUtc).TotalMilliseconds;
            int remaining = MINIMUM_LAUNCH_ANIMATION_MS - (int)elapsed;
            if (remaining > 0)
            {
                try { await Task.Delay(remaining, token).ConfigureAwait(false); }
                catch (OperationCanceledException) { }
            }
        }
        // ========================= CONTROLE COMPARTILHADO (APP EXE & DIALOGS) =========================
        private const double CONTROLLER_MOUSE_BASE_SPEED = 700.0;
        private const double CONTROLLER_NATIVE_MOUSE_BASE_SPEED = 900.0;
        private const double CONTROLLER_MOUSE_SENSITIVITY_SCALE = 0.92;
        private long _mediaExeMouseModeShortcutSuppressUntilTicks = 0;

        private struct AggregatedGamepadState
        {
            public bool Connected;
            public ushort Buttons;
            public bool LeftTrigger;
            public double ThumbLX, ThumbLY, ThumbRX, ThumbRY;
            public XInputSnapshot? Source;
        }

        private AggregatedGamepadState GetAggregatedGamepadState()
        {
            return GetUnifiedControllerInput();
        }

        // All controller-facing modes consume the same XInput-only snapshot. Physical
        // slots remain available in Source solely for per-controller edges/chords.
        private AggregatedGamepadState GetUnifiedControllerInput()
        {
            var snapshot = XInputControllerHub.Read();
            return new AggregatedGamepadState
            {
                Connected = snapshot.Connected,
                Buttons = snapshot.Buttons,
                LeftTrigger = snapshot.LeftTrigger,
                ThumbLX = snapshot.ThumbLX,
                ThumbLY = snapshot.ThumbLY,
                ThumbRX = snapshot.ThumbRX,
                ThumbRY = snapshot.ThumbRY,
                Source = snapshot
            };
        }

        private AggregatedGamepadState GetNativeDialogControllerInput()
        {
            return GetUnifiedControllerInput();
        }

        private async Task WaitForPrimaryControllerReleaseAsync()
        {
            const int timeoutMs = 2500;
            const int pollMs = 10;

            for (int elapsed = 0; elapsed < timeoutMs; elapsed += pollMs)
            {
                if ((GetUnifiedControllerInput().Buttons & XI_A) == 0)
                    return;

                await Task.Delay(pollMs).ConfigureAwait(true);
            }
        }

        private void SharedGamepadControllerLoop(
              Func<bool> isActive,
              Action onExitCombo,
              bool handleXboxButton = true,
              Func<bool>? shouldAcceptInput = null,
              Func<bool>? shouldAcceptMouseModeShortcut = null,
              Action? onMouseModeShortcut = null,
              Func<ushort, bool>? mouseModeShortcutPredicate = null,
              bool instantPrimaryClick = false,
              Func<AggregatedGamepadState>? inputProvider = null,
              Func<bool>? requiredForeground = null)
        {
            var sw = Stopwatch.StartNew();
            var buttonTracker = new XInputButtonTracker();
            var initialInput = inputProvider?.Invoke() ?? GetUnifiedControllerInput();
            buttonTracker.Update(initialInput.Source ?? XInputControllerHub.Read());

            double remainderX = 0, remainderY = 0;
            bool isClicking = false, aWasOnTextField = false, aDragOccurred = false;
            double clickAccumX = 0, clickAccumY = 0;
            bool dragBrokeThreshold = false;
            bool ignoreNextBRelease = false;
            POINT textClick = default;
            bool aDoubleClickPending = false;
            DateTime lastAReleaseTime = DateTime.MinValue;

            bool isHoldingX = false;
            DateTime xPressTime = DateTime.MinValue, lastBackspaceFired = DateTime.MinValue;
            bool ownsDesktopVkb = false;

            var prevAnalogActive = new Dictionary<VkbHoldAction, bool> {
                { VkbHoldAction.MoveUp, false }, { VkbHoldAction.MoveDown, false },
                { VkbHoldAction.MoveLeft, false }, { VkbHoldAction.MoveRight, false },
                { VkbHoldAction.CursorLeft, false }, { VkbHoldAction.CursorRight, false },
                { VkbHoldAction.ToggleLayer, false }
            };

            while (isActive())
            {
                if (requiredForeground?.Invoke() == false)
                {
                    if (ownsDesktopVkb)
                    {
                        Dispatcher.Invoke(() => { _desktopVkb?.Close(); _desktopVkb = null; });
                        ownsDesktopVkb = false;
                    }
                    buttonTracker.Update(XInputControllerHub.Read());
                    Thread.Sleep(16);
                    continue;
                }
                if (BrowserPermissionDialog.InputCaptured)
                {
                    aDoubleClickPending = false;
                    buttonTracker.Update(XInputControllerHub.Read());
                    Thread.Sleep(16);
                    continue;
                }
                if (ownsDesktopVkb && _desktopVkb == null)
                    ownsDesktopVkb = false;

                // A session that opened the C# VKB keeps exclusive controller
                // ownership while it is visible, even if the overlay temporarily
                // changes the underlying store/app mouse or focus state.
                bool acceptsInputNow = ownsDesktopVkb || (shouldAcceptInput?.Invoke() ?? true);
                if (aDoubleClickPending && (DateTime.Now - lastAReleaseTime).TotalMilliseconds > 300)
                    aDoubleClickPending = false;

                try
                {
                    double dt = sw.Elapsed.TotalSeconds;
                    sw.Restart();
                    // Preserve elapsed time when a slow launcher stalls this thread.
                    // Replacing a long frame with 16 ms made the pointer appear to
                    // freeze exactly while stores were doing their heaviest work.
                    dt = Math.Clamp(dt, 0, 0.05);

                    bool anyMouseShortcut = false;
                    bool anyReturnShortcut = false;

                    bool vkbIsOpen = _desktopVkb != null;
                    bool customProfileOwnsDefaultButtons = !vkbIsOpen &&
                        GetCustomAssignedRuntimeControlProfile(GetActiveControlTargetKey()) != null;
                    bool configuredRuntimeOwnsAnalog = !vkbIsOpen &&
                        ConfiguredControlRuntimeOwnsAnalog(GetActiveControlTargetKey());
                    bool anyVkbUp = false, anyVkbDown = false, anyVkbLeft = false, anyVkbRight = false, anyVkbToggleLayer = false;

                    bool anyAPressed = false, anyAReleased = false;
                    bool anyBPressed = false, anyBReleased = false;
                    bool anyXPressed = false, anyXReleased = false;
                    bool anyYPressed = false;
                    bool anyStartPressed = false, anyL3Pressed = false;
                    bool anyLBPressed = false, anyRBPressed = false;

                    double totalMlx = 0, totalMly = 0, totalScrollY = 0;

                    var input = inputProvider?.Invoke() ?? GetUnifiedControllerInput();
                    ushort btn = input.Buttons;
                    buttonTracker.Update(input.Source ?? XInputControllerHub.Read());
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    if (buttonTracker.TaskSwitcherShortcutJustPressed ||
                        Volatile.Read(ref _nativeTaskSwitcherActive) == 1)
                    {
                        if (isClicking)
                        {
                            SendMouse(0, 0, 0x0004);
                            isClicking = false;
                        }
                        Thread.Sleep(8);
                        continue;
                    }
                    bool Pressed(ushort m) => buttonTracker.AnyPressed(m);
                    bool Released(ushort m) => buttonTracker.ReleasedGlobally(m);

                    anyMouseShortcut = mouseModeShortcutPredicate != null
                        ? buttonTracker.AnyPredicateJustPressed(mouseModeShortcutPredicate)
                        : buttonTracker.MouseModeShortcutJustPressed;
                    anyReturnShortcut = handleXboxButton && buttonTracker.ReturnShortcutJustPressed;

                    anyAPressed = Pressed(XI_A);
                    anyAReleased = Released(XI_A);
                    anyBPressed = Pressed(XI_B);
                    anyBReleased = Released(XI_B);
                    anyXPressed = Pressed(XI_X);
                    anyXReleased = Released(XI_X);
                    anyYPressed = Pressed(XI_Y);
                    anyStartPressed = Pressed(XI_START);
                    anyL3Pressed = Pressed(XI_L3);
                    anyLBPressed = Pressed(XI_L1);
                    anyRBPressed = Pressed(XI_R1);

                    if (vkbIsOpen)
                    {
                        // Keep enough margin for stick drift, but accept virtual/remote
                        // controllers (Steam Input, Parsec, etc.) that may not expose
                        // the full [-1, 1] axis range.
                        const double DEAD = 0.45;
                        if ((btn & XI_DPAD_UP) != 0) anyVkbUp = true;
                        else if ((btn & XI_DPAD_DOWN) != 0) anyVkbDown = true;
                        else if ((btn & XI_DPAD_LEFT) != 0) anyVkbLeft = true;
                        else if ((btn & XI_DPAD_RIGHT) != 0) anyVkbRight = true;
                        else if (input.ThumbLY > DEAD) anyVkbUp = true;
                        else if (input.ThumbLY < -DEAD) anyVkbDown = true;
                        else if (input.ThumbLX < -DEAD) anyVkbLeft = true;
                        else if (input.ThumbLX > DEAD) anyVkbRight = true;
                        anyVkbToggleLayer = input.LeftTrigger;

                        bool curX = (btn & XI_X) != 0;
                        if (anyXPressed)
                        {
                            isHoldingX = true; xPressTime = DateTime.Now;
                            SendVirtualKey(0x08); lastBackspaceFired = DateTime.Now;
                        }
                        else if (curX && isHoldingX && (DateTime.Now - xPressTime).TotalMilliseconds > 450 && (DateTime.Now - lastBackspaceFired).TotalMilliseconds > 40)
                        {
                            SendVirtualKey(0x08); lastBackspaceFired = DateTime.Now;
                        }
                        else if (!curX && isHoldingX) isHoldingX = false;
                    }
                    else
                    {
                        if (!configuredRuntimeOwnsAnalog)
                        {
                            double configuredMouseDeadZone = GetActiveControlMouseDeadZone(0.15);
                            if (Math.Sqrt(input.ThumbLX * input.ThumbLX + input.ThumbLY * input.ThumbLY) > configuredMouseDeadZone)
                            {
                                totalMlx = input.ThumbLX;
                                totalMly = input.ThumbLY;
                            }
                            if (Math.Abs(input.ThumbRY) > configuredMouseDeadZone) totalScrollY = input.ThumbRY;
                        }
                    }

                    if (!isActive()) break;

                    bool acceptsMouseShortcut = shouldAcceptMouseModeShortcut?.Invoke() ?? acceptsInputNow;
                    if (onMouseModeShortcut != null && anyMouseShortcut && acceptsMouseShortcut)
                    {
                        onMouseModeShortcut.Invoke();
                        Thread.Sleep(120);
                        continue;
                    }

                    if (anyReturnShortcut)
                    {
                        onExitCombo?.Invoke();
                        if (!isActive()) break;
                        Thread.Sleep(10);
                        continue;
                    }

                    if (!acceptsInputNow)
                    {
                        if (isClicking)
                        {
                            SendMouse(0, 0, 0x0004);
                            isClicking = false;
                        }
                        aDoubleClickPending = false;
                        Thread.Sleep(8);
                        continue;
                    }

                    if (vkbIsOpen)
                    {
                        void HandleHold(bool isDown, VkbHoldAction action)
                        {
                            bool wasDown = prevAnalogActive[action];
                            if (isDown && !wasDown) Dispatcher.Invoke(() => _desktopVkb?.BeginHold(action));
                            else if (!isDown && wasDown) Dispatcher.Invoke(() => _desktopVkb?.EndHold(action));
                            prevAnalogActive[action] = isDown;
                        }

                        HandleHold(anyVkbUp, VkbHoldAction.MoveUp);
                        HandleHold(anyVkbDown, VkbHoldAction.MoveDown);
                        HandleHold(anyVkbLeft, VkbHoldAction.MoveLeft);
                        HandleHold(anyVkbRight, VkbHoldAction.MoveRight);
                        HandleHold((btn & XI_L1) != 0, VkbHoldAction.CursorLeft);
                        HandleHold((btn & XI_R1) != 0, VkbHoldAction.CursorRight);
                        HandleHold(anyVkbToggleLayer, VkbHoldAction.ToggleLayer);

                        if (anyAPressed) Dispatcher.Invoke(() => _desktopVkb?.BeginHold(VkbHoldAction.Press));
                        if (anyAReleased) Dispatcher.Invoke(() => _desktopVkb?.EndHold(VkbHoldAction.Press));

                        if (anyBPressed)
                        {
                            Dispatcher.Invoke(() => { _desktopVkb?.Close(); _desktopVkb = null; });
                            ignoreNextBRelease = true;
                        }

                        if (anyYPressed) SendUnicodeString(" ");
                        if (anyStartPressed) SendVirtualKey(0x0D);
                        if (anyL3Pressed) Dispatcher.Invoke(() => _desktopVkb?.ToggleShift());
                    }
                    else
                    {
                        if (totalScrollY != 0)
                        {
                            int scroll = (int)(totalScrollY * 3000 * GetActiveControlScrollSensitivity() * dt);
                            if (scroll != 0) SendMouse(0, 0, 0x0800, (uint)scroll);
                        }

                        if (anyAPressed)
                        {
                            // Capture the I-beam state for the A click even when a
                            // custom profile owns the button's normal output.
                            aWasOnTextField = IsCursorOnTextField(out textClick);
                            aDragOccurred = false;
                            if (!customProfileOwnsDefaultButtons)
                            {
                                isClicking = true;
                                clickAccumX = 0; clickAccumY = 0; dragBrokeThreshold = false;
                                SendMouse(0, 0, 0x0002);
                                if (instantPrimaryClick)
                                {
                                    SendMouse(0, 0, 0x0004);
                                    isClicking = false;
                                    if (aWasOnTextField && IsCursorOnTextField(out _))
                                    {
                                        bool vkbAlreadyExisted = _desktopVkb != null;
                                        OpenMediaExeVkb(textClick, requiredForeground);
                                        if (!vkbAlreadyExisted && _desktopVkb != null)
                                            ownsDesktopVkb = true;
                                        aWasOnTextField = false;
                                    }
                                }
                            }
                        }

                        double mag = Math.Sqrt(totalMlx * totalMlx + totalMly * totalMly);
                        if (mag > 1.0) { totalMlx /= mag; totalMly /= mag; }

                        if (totalMlx != 0 || totalMly != 0)
                        {
                            double baseSensitivity = CONTROLLER_NATIVE_MOUSE_BASE_SPEED *
                                                     CONTROLLER_MOUSE_SENSITIVITY_SCALE *
                                                     GetActiveControlMouseSensitivity();
                            TryShapeControllerPointerVector(totalMlx, totalMly, 0, out double curvedX, out double curvedY);
                            double mx = curvedX * baseSensitivity * dt + remainderX;
                            double my = -curvedY * baseSensitivity * dt + remainderY;
                            int dx = (int)mx, dy = (int)my;
                            remainderX = mx - dx; remainderY = my - dy;

                            if (dx != 0 || dy != 0)
                            {
                                if (isClicking && !dragBrokeThreshold)
                                {
                                    clickAccumX += dx; clickAccumY += dy;
                                    if (Math.Abs(clickAccumX) > 5 || Math.Abs(clickAccumY) > 5)
                                    {
                                        dragBrokeThreshold = true; aDragOccurred = true;
                                    SendMouse((int)clickAccumX, (int)clickAccumY, MOUSEEVENTF_MOVE | MOUSEEVENTF_MOVE_NOCOALESCE);
                                    }
                                }
                                else
                                {
                                    if (isClicking) aDragOccurred = true;
                                    uint moveFlags = MOUSEEVENTF_MOVE;
                                    if (isClicking)
                                        moveFlags |= MOUSEEVENTF_MOVE_NOCOALESCE;
                                    SendMouse(dx, dy, moveFlags);
                                }
                            }
                        }
                        else { remainderX = 0; remainderY = 0; }

                        if (anyAReleased)
                        {
                            isClicking = false;
                            if (!customProfileOwnsDefaultButtons)
                            {
                                SendMouse(0, 0, 0x0004);
                            }

                            if (aWasOnTextField && !aDragOccurred && IsCursorOnTextField(out _))
                            {
                                if (aDoubleClickPending && (DateTime.Now - lastAReleaseTime).TotalMilliseconds <= 300)
                                {
                                    aDoubleClickPending = false;
                                    Task.Run(async () => {
                                        await Task.Delay(100);
                                        SendMouse(0, 0, 0x0008);
                                        SendMouse(0, 0, 0x0010);
                                    });
                                }
                                else
                                {
                                    // The A click on an I-beam opens the keyboard regardless
                                    // of whether a custom profile owns A's normal output.
                                    bool vkbAlreadyExisted = _desktopVkb != null;
                                    OpenMediaExeVkb(textClick, requiredForeground);
                                    if (!vkbAlreadyExisted && _desktopVkb != null)
                                        ownsDesktopVkb = true;
                                    aDoubleClickPending = true;
                                    lastAReleaseTime = DateTime.Now;
                                }
                            }
                            aWasOnTextField = false; aDragOccurred = false;
                        }

                        if (ignoreNextBRelease)
                        {
                            // The press that closed the C# VKB owns the whole B cycle.
                            // Keep suppressing while B is held and consume its release,
                            // otherwise the release is emitted as MB4 and navigates back.
                            if ((btn & XI_B) == 0)
                                ignoreNextBRelease = false;
                        }
                        else if (!customProfileOwnsDefaultButtons)
                        {
                            if (anyBPressed) SendMouse(0, 0, 0x0080, 0x0001);
                            if (anyBReleased) SendMouse(0, 0, 0x0100, 0x0001);
                        }

                        if (instantPrimaryClick && anyStartPressed) SendVirtualKey(0x0D);
                        if (!customProfileOwnsDefaultButtons && anyXPressed) SendMouse(0, 0, 0x0008);
                        if (!customProfileOwnsDefaultButtons && anyXReleased) SendMouse(0, 0, 0x0010);
                        if (anyYPressed)
                        {
                            bool vkbAlreadyExisted = _desktopVkb != null;
                            OpenMediaExeVkb(null, requiredForeground);
                            if (!vkbAlreadyExisted && _desktopVkb != null)
                                ownsDesktopVkb = true;
                        }
                        if (anyLBPressed) SendVirtualKey(0x25);
                        if (anyRBPressed) SendVirtualKey(0x27);
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[SharedGamepadLoop] {ex.Message}"); }

                // XInputControllerHub publishes a new snapshot every 8 ms. Running
                // this loop at 1 ms only reprocessed the same state and competed
                // with store launchers on slower CPUs.
                Thread.Sleep(8);
            }

            if (isClicking) SendMouse(0, 0, 0x0004);
        }

        private void MediaExeControllerLoop(int sessionId)
        {
            SharedGamepadControllerLoop(
                () => IsMediaExeLogicalSessionActive(sessionId),
                () =>
                {
                    ReturnToDoorpiFromMediaExeSession(sessionId);
                },
                handleXboxButton: false,
                shouldAcceptInput: () =>
                {
                    var current = GetExecutableAppSessionBySessionId(sessionId);
                    return IsActiveExecutableAppSession(current) &&
                           current!.MouseModeActive &&
                           !current.MouseInputTemporarilyDisabled;
                }
            );

            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (session != null)
                session.ControllerActive = false;
        }

        private static bool ShouldStartMouseMode(MediaAppModel? media)
            => media?.DisableGamepadControl != true;

        private void InitializeMediaExeMouseModeForSession(MediaAppModel? media)
        {
            var session = ActiveExecutableAppSession;
            if (session != null)
                InitializeMediaExeMouseModeForSession(session, media);
        }

        private static void InitializeMediaExeMouseModeForSession(ExecutableAppSession session, MediaAppModel? media)
        {
            if (session.MouseModeInitialized) return;

            session.MouseModeRequested = ShouldStartMouseMode(media);
            session.MouseModeInitialized = true;
        }

        private void StartMediaExeMouseModeForSession(int sessionId, bool centerCursor)
        {
            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (!IsActiveExecutableAppSession(session)) return;

            if (!IsMediaExeLogicalSessionActive(sessionId))
                return;

            session!.MouseModeRequested = true;
            session.MouseModeInitialized = true;
            session.GamepadDisabled = false;
            session.MouseInputTemporarilyDisabled = false;

            Dispatcher.Invoke(() =>
            {
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                if (centerCursor) CenterCursorOnScreen();
                UpdateHoverStateInWebView();
            });

            session.MouseModeActive = true;
            EnsureMediaExeControllerThread(sessionId);
            SendRuntimeSessionsToUI();
        }

        private bool IsMediaExeLogicalSessionActive(int sessionId)
        {
            var session = GetExecutableAppSessionBySessionId(sessionId);
            return session != null &&
                   IsActiveExecutableAppSession(session) &&
                   !string.IsNullOrWhiteSpace(session.Url);
        }

        private void EnsureMediaExeControllerThread(int sessionId)
        {
            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (session == null || !IsActiveExecutableAppSession(session))
                return;

            if (session.ControllerThread?.IsAlive == true &&
                session.ControllerThreadSessionId == sessionId)
                return;

            session.ControllerActive = true;
            session.ControllerThreadSessionId = sessionId;
            session.ControllerThread = new Thread(() => MediaExeControllerLoop(sessionId))
            {
                IsBackground = true
            };
            session.ControllerThread.Start();
        }

        private void StopMediaExeMouseModeForSession(int sessionId)
        {
            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (!IsActiveExecutableAppSession(session)) return;

            session!.MouseModeInitialized = true;
            session.MouseInputTemporarilyDisabled = true;

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                try { SetCursorPos(0, 0); } catch { }
            });

            SendRuntimeSessionsToUI();
        }

        private void ToggleMediaExeMouseModeForSession(int sessionId)
        {
            Interlocked.Exchange(ref _mediaExeMouseModeShortcutSuppressUntilTicks,
                DateTime.UtcNow.AddMilliseconds(650).Ticks);

            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (!IsActiveExecutableAppSession(session)) return;

            if (!session!.MouseInputTemporarilyDisabled && session.MouseModeActive)
                StopMediaExeMouseModeForSession(sessionId);
            else
                StartMediaExeMouseModeForSession(sessionId, centerCursor: true);
        }

        private void ReturnToDoorpiFromMediaExeSession(int sessionId)
        {
            var executableSession = GetExecutableAppSessionBySessionId(sessionId);
            if (!IsActiveExecutableAppSession(executableSession)) return;

            bool closeProcessOnReturn = executableSession!.CloseProcessOnReturn;
            string capturedUrl = executableSession.Url;
            var capturedProcess = executableSession.Process;

            bool vkbWasOpen = false;
            Dispatcher.Invoke(() =>
            {
                vkbWasOpen = _desktopVkb?.IsVisible == true;
                if (vkbWasOpen)
                {
                    _desktopVkb?.Close();
                    _desktopVkb = null;
                }
            });

            if (vkbWasOpen && !closeProcessOnReturn)
                return;

            executableSession.MouseModeActive = false;
            executableSession.MouseInputTemporarilyDisabled = false;
            executableSession.ControllerActive = false;
            executableSession.DoorpiSuspended = true;
            executableSession.WatcherCts?.Cancel();
            SuspendExecutionLockWatch();

            if (_isStoreLauncherSession)
            {
                _storePausedByDoorpi = true;
                _storeMouseModeActive = false;
                _storeMouseInputTemporarilyDisabled = false;
            }

            EnsureCursorHidden();
            _mainScreenMouseVisible = false;
            _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
            try { SetCursorPos(0, 0); } catch { }

            Interlocked.Exchange(ref _returnFromExternalModeSuppressUntil, DateTime.UtcNow.AddMilliseconds(350).Ticks);

            var process = FindAliveMediaExeProcess(capturedUrl, capturedProcess);
            if (closeProcessOnReturn)
            {
                try { KillMediaExeProcessTree(capturedUrl, process ?? capturedProcess); } catch { }
                ClearExecutionLock();
                ClearExecutableAppSession(executableSession);
            }
            else if (process != null && !SafeHasExited(process))
            {
                try { MinimizeProcessWindows(process); }
                catch
                {
                    IntPtr hwnd = FindVisibleWindowForProcess(process.Id);
                    if (hwnd != IntPtr.Zero) ShowWindow(hwnd, 6);
                }
            }

            SendGameLaunchStatus("gameLaunchDone");

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                EnsureCursorVisible();
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                SetCursorPos(0, 0);
                FocusDoorpiKeepSession();
            });
        }

        private void MediaExeShortcutLoop(int sessionId)
        {
            var buttonTracker = new XInputButtonTracker();
            var initialInput = GetUnifiedControllerInput();
            buttonTracker.Update(initialInput.Source ?? XInputControllerHub.Read());

            DateTime nextProcessCheckUtc = DateTime.MinValue;

            while (IsMediaExeLogicalSessionActive(sessionId))
            {
                try
                {
                    var input = GetUnifiedControllerInput();
                    buttonTracker.Update(input.Source ?? XInputControllerHub.Read());
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    bool anyReturnShortcut = buttonTracker.ReturnShortcutJustPressed;
                    bool anyMouseShortcut = buttonTracker.MouseModeShortcutJustPressed;

                    if (anyReturnShortcut)
                    {
                        ReturnToDoorpiFromMediaExeSession(sessionId);
                        Thread.Sleep(100);
                        continue;
                    }

                    if (anyMouseShortcut &&
                        GetExecutableAppSessionBySessionId(sessionId)?.AllowControllerInput == true &&
                        DateTime.UtcNow.Ticks >= Interlocked.Read(ref _mediaExeMouseModeShortcutSuppressUntilTicks) &&
                        IsForegroundOwnedByActiveMediaExe())
                    {
                        ToggleMediaExeMouseModeForSession(sessionId);
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[MediaExeShortcutLoop] {ex.Message}"); }

                Thread.Sleep(8);
            }
        }

        private void EnsureMediaExeShortcutThread(int sessionId)
        {
            var session = GetExecutableAppSessionBySessionId(sessionId);
            if (session == null || !IsActiveExecutableAppSession(session))
                return;

            if (session.ShortcutThread?.IsAlive == true &&
                session.ShortcutThreadSessionId == sessionId)
                return;

            session.ShortcutThreadSessionId = sessionId;
            session.ShortcutThread = new Thread(() => MediaExeShortcutLoop(sessionId)) { IsBackground = true };
            session.ShortcutThread.Start();
        }

        private void StoreLauncherShortcutLoop(int sessionId)
        {
            var buttonTracker = new XInputButtonTracker();
            var initialInput = GetUnifiedControllerInput();
            buttonTracker.Update(initialInput.Source ?? XInputControllerHub.Read());

            while (IsStoreShortcutSessionActive(sessionId))
            {
                try
                {
                    var input = GetUnifiedControllerInput();
                    buttonTracker.Update(input.Source ?? XInputControllerHub.Read());
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    bool anyReturnShortcut = buttonTracker.ReturnShortcutJustPressed;
                    bool anyMouseShortcut = buttonTracker.MouseModeShortcutJustPressed;

                    if (anyReturnShortcut)
                    {
                        bool minimized = false;
                        Dispatcher.Invoke(() =>
                        {
                            if (CanMinimizeStoreSession())
                            {
                                MinimizeStoreSessionAndShowMenu();
                                minimized = true;
                            }
                        });
                        if (minimized)
                            break;
                    }

                    if (anyMouseShortcut &&
                        DateTime.UtcNow.Ticks >= Interlocked.Read(ref _storeMouseModeShortcutSuppressUntilTicks) &&
                        IsStoreControllerContextActive(sessionId))
                    {
                        ToggleStoreMouseModeForSession(sessionId);
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[StoreShortcutLoop] {ex.Message}"); }

                Thread.Sleep(10);
            }
        }

        private void EnsureStoreShortcutThread(int sessionId)
        {
            if (!IsStoreShortcutSessionActive(sessionId))
                return;

            if (_storeShortcutThread?.IsAlive == true &&
                _storeShortcutThreadSessionId == sessionId)
                return;

            _storeShortcutThreadSessionId = sessionId;
            _storeShortcutThread = new Thread(() => StoreLauncherShortcutLoop(sessionId)) { IsBackground = true };
            _storeShortcutThread.Start();
        }

        private bool IsStoreShortcutSessionActive(int sessionId)
        {
            return _isStoreLauncherSession &&
                   !_storePausedByDoorpi &&
                   _storeSessionId == sessionId;
        }

        private bool IsStoreLogicalSessionActive(int sessionId)
        {
            return _isStoreLauncherSession &&
                   !_storePausedByDoorpi &&
                   !IsStoreChildGameBlockingStoreControls() &&
                   _storeSessionId == sessionId;
        }

        private bool IsStoreControllerContextActive(int sessionId)
        {
            // Lojas podem abrir autenticação, checkout ou suporte em outro
            // processo. A sessão lógica continua dona do controle nessas janelas;
            // o Doorpi e jogos filhos permanecem fronteiras explícitas.
            return IsStoreLogicalSessionActive(sessionId) && !IsForegroundDoorpi();
        }

        private void EnsureStoreControllerThread(int sessionId)
        {
            if (!IsStoreLogicalSessionActive(sessionId))
                return;

            if (_storeControllerThread?.IsAlive == true &&
                _storeControllerThreadSessionId == sessionId)
                return;

            _storeControllerThreadSessionId = sessionId;
            _storeControllerThread = new Thread(() => StoreExeControllerLoop(sessionId)) { IsBackground = true };
            _storeControllerThread.Start();
        }

        private void StartStoreMouseModeForSession(int sessionId, bool centerCursor)
        {
            if (!IsStoreLogicalSessionActive(sessionId))
            {
                return;
            }

            _mainUiOwnsDirectionalNavigation = false;
            _storeMouseModeRequested = true;
            _storeGamepadDisabled = false;
            _storeMouseModeActive = true;
            _storeMouseInputTemporarilyDisabled = false;
            Dispatcher.Invoke(() =>
            {
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                if (centerCursor) CenterCursorOnScreen();
                UpdateHoverStateInWebView();
            });

            EnsureStoreShortcutThread(sessionId);
            EnsureStoreControllerThread(sessionId);
            SendRuntimeSessionsToUI();
        }

        private void StopStoreMouseModeForSession(int sessionId)
        {
            if (_storeSessionId != sessionId || !_isStoreLauncherSession)
                return;

            _storeMouseInputTemporarilyDisabled = true;

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                try { SetCursorPos(0, 0); } catch { }
            });

            SendRuntimeSessionsToUI();
        }

        private void BeginSteamAccountSelectionInput(string steamExe)
        {
            _steamAccountSelectionWindowGuardActive = true;

            bool canOwnStoreSession =
                !_isStoreLauncherSession ||
                string.Equals(_activeStoreId, "Steam", StringComparison.OrdinalIgnoreCase);
            if (!canOwnStoreSession)
                return;

            if (!_isStoreLauncherSession)
            {
                _steamAccountSelectionStoreSessionActive = true;
                _isStoreLauncherSession = true;
                _storePausedByDoorpi = false;
                _activeStoreId = "Steam";
                _storeSessionKind = "exe";
                _storeLauncherExe = steamExe;
                _storeMouseModeInitialized = true;
                _storeLauncherWindowSeen = true;
                _storeTrayCloseInProgress = false;
                _storeTransitionOverlayActive = false;
                _storeProcessSnapshot = SnapshotProcessIds();
                _storeProcessGroupIds = new();
                _storeAttachedProcessIds = new();
                _storeAttachedWindowHandles = new();
                _storeWindowSnapshot = SnapshotVisibleWindows();
            }
            else
            {
                _steamAccountSelectionStoreSessionActive = false;
                if (string.IsNullOrWhiteSpace(_storeLauncherExe))
                    _storeLauncherExe = steamExe;
            }

            try
            {
                _storeLauncherProcess = FindSteamClientProcess(steamExe);
                if (_storeLauncherProcess != null)
                    InitializeStoreLauncherProcessGroup(_storeLauncherProcess);
            }
            catch { }

            int sessionId = Interlocked.Increment(ref _storeSessionId);
            _steamAccountSelectionControlsActive = true;
            _storeMouseModeRequested = true;
            _storeMouseModeActive = true;
            _storeGamepadDisabled = false;
            _storeMouseInputTemporarilyDisabled = false;

            Dispatcher.Invoke(() =>
            {
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                CenterCursorOnScreen();
                UpdateHoverStateInWebView();
            });

            EnsureStoreShortcutThread(sessionId);
            EnsureStoreControllerThread(sessionId);
            SendRuntimeSessionsToUI();
        }

        private void StopSteamAccountSelectionControlsForGame()
        {
            if (!_steamAccountSelectionControlsActive && !_steamAccountSelectionStoreSessionActive)
                return;

            _steamAccountSelectionControlsActive = false;
            _storeMouseModeRequested = false;
            _storeMouseModeActive = false;
            _storeGamepadDisabled = true;
            _storeMouseInputTemporarilyDisabled = false;
            Interlocked.Increment(ref _storeSessionId);

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                try { SetCursorPos(0, 0); } catch { }
            });

            if (_steamAccountSelectionStoreSessionActive)
            {
                _steamAccountSelectionStoreSessionActive = false;
                _isStoreLauncherSession = false;
                _storePausedByDoorpi = false;
                _storeLauncherExe = null;
                _storeSessionKind = "";
                _activeStoreId = null;
                _storeLauncherProcess = null;
                _storeMouseModeInitialized = false;
                _storeMinimizeState = StoreMinimizeState.Opening;
                _storeLauncherWindowSeen = false;
                _storeProcessSnapshot = new();
                _storeProcessGroupIds = new();
                _storeAttachedProcessIds = new();
                _storeAttachedWindowHandles = new();
                ClearStorePendingChildWindows();
                _storeWindowSnapshot = new();
            }

            SendRuntimeSessionsToUI();
        }

        private void ResetSteamAccountSelectionInputState()
        {
            _steamAccountSelectionWindowGuardActive = false;
            StopSteamAccountSelectionControlsForGame();
        }

        private void ToggleStoreMouseModeForSession(int sessionId)
        {
            Interlocked.Exchange(ref _storeMouseModeShortcutSuppressUntilTicks,
                DateTime.UtcNow.AddMilliseconds(650).Ticks);

            if (!_storeMouseInputTemporarilyDisabled && _storeMouseModeActive)
                StopStoreMouseModeForSession(sessionId);
            else
                StartStoreMouseModeForSession(sessionId, centerCursor: true);
        }

        private bool ShouldStartMouseModeForStoreLaunch(string storeId)
        {
            try
            {
                var store = LoadStoreLaunchers().FirstOrDefault(s =>
                    string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase));
                return ShouldStartMouseMode(store);
            }
            catch { return false; }
        }

        private bool TryFindLaunchStoreWindow(string storeId, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            if (string.IsNullOrWhiteSpace(storeId))
                return false;

            string? exe = ResolveStoreLauncherExe(storeId);
            if (string.IsNullOrWhiteSpace(exe) && !storeId.Equals("Riot", StringComparison.OrdinalIgnoreCase))
                return false;

            return TryFindStoreWindow(storeId, exe ?? "", out process, out hwnd);
        }

        private bool TryFindLaunchStoreInteractiveWindow(string storeId, out Process process, out IntPtr hwnd)
        {
            process = null!;
            hwnd = IntPtr.Zero;

            if (string.IsNullOrWhiteSpace(storeId))
                return false;

            if (string.Equals(storeId, "Steam", StringComparison.OrdinalIgnoreCase))
                return TryFindSteamInteractiveWindow(out process, out hwnd) ||
                       TryFindSteamWindow(out process, out hwnd);

            if (string.Equals(storeId, "GOG", StringComparison.OrdinalIgnoreCase))
            {
                string exe = ResolveStoreLauncherExe(storeId) ?? "";
                return TryFindGogInteractiveWindow(out process, out hwnd) ||
                       TryFindGogWindow(exe, out process, out hwnd);
            }

            if (IsEpicStoreId(storeId))
            {
                string exe = ResolveStoreLauncherExe(storeId) ?? "";
                return !string.IsNullOrWhiteSpace(exe) &&
                       TryFindEpicWindow(exe, out process, out hwnd);
            }

            if (string.Equals(storeId, "Xbox", StringComparison.OrdinalIgnoreCase))
            {
                string exe = ResolveStoreLauncherExe(storeId) ?? "";
                return TryFindXboxStoreWindow(exe, out process, out hwnd);
            }

            return TryFindLaunchStoreWindow(storeId, out process, out hwnd);
        }

        private bool IsForegroundOwnedByLaunchStoreWindow(string storeId)
        {
            try
            {
                if (!TryFindLaunchStoreWindow(storeId, out var storeProcess, out var storeHwnd))
                    return false;

                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                    return false;

                if (foreground == storeHwnd)
                    return true;

                GetWindowProcessId(foreground, out uint pidRaw);
                return pidRaw != 0 && pidRaw == (uint)storeProcess.Id;
            }
            catch { return false; }
        }

        private bool IsForegroundOwnedByGameLaunchStoreMouseTarget()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                    return false;

                if (_gameLaunchStoreMouseModeHwnd != IntPtr.Zero &&
                    foreground == _gameLaunchStoreMouseModeHwnd)
                {
                    return true;
                }

                if (_gameLaunchStoreMouseModeProcessId <= 0)
                    return false;

                GetWindowProcessId(foreground, out uint pidRaw);
                return pidRaw != 0 && (int)pidRaw == _gameLaunchStoreMouseModeProcessId;
            }
            catch { return false; }
        }

        private void StartGameLaunchStoreMouseMode(string storeId, IntPtr hwnd, bool force = false)
        {
            if (!force && !ShouldStartMouseModeForStoreLaunch(storeId))
                return;

            if (_gameLaunchStoreMouseModeActive &&
                string.Equals(_gameLaunchStoreMouseModeStoreId, storeId, StringComparison.OrdinalIgnoreCase))
            {
                SetGameLaunchStoreMouseModeTarget(hwnd);
                return;
            }

            StopGameLaunchStoreMouseMode(hideCursor: false);

            int sessionId = Interlocked.Increment(ref _gameLaunchStoreMouseModeSessionId);
            _gameLaunchStoreMouseModeStoreId = storeId;
            _gameLaunchStoreMouseModeActive = true;
            SetGameLaunchStoreMouseModeTarget(hwnd);

            Dispatcher.Invoke(() =>
            {
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                if (hwnd != IntPtr.Zero) CenterCursorOnScreen();
                UpdateHoverStateInWebView();
            });

            _gameLaunchStoreMouseModeThread = new Thread(() =>
                SharedGamepadControllerLoop(
                    () => _gameLaunchStoreMouseModeActive &&
                          _gameLaunchStoreMouseModeSessionId == sessionId &&
                          _gameSessionActive &&
                          string.IsNullOrWhiteSpace(_lockedGameProcessName),
                    () => { },
                    handleXboxButton: false,
                    shouldAcceptInput: IsForegroundOwnedByGameLaunchStoreMouseTarget))
            {
                IsBackground = true
            };
            _gameLaunchStoreMouseModeThread.Start();
        }

        private void SetGameLaunchStoreMouseModeTarget(IntPtr hwnd)
        {
            _gameLaunchStoreMouseModeHwnd = hwnd;
            _gameLaunchStoreMouseModeProcessId = 0;

            if (hwnd == IntPtr.Zero)
                return;

            try
            {
                GetWindowProcessId(hwnd, out uint pidRaw);
                if (pidRaw != 0)
                    _gameLaunchStoreMouseModeProcessId = (int)pidRaw;
            }
            catch { }
        }

        private void StopGameLaunchStoreMouseMode(bool hideCursor = true)
        {
            if (!_gameLaunchStoreMouseModeActive && string.IsNullOrWhiteSpace(_gameLaunchStoreMouseModeStoreId))
                return;

            _gameLaunchStoreMouseModeActive = false;
            _gameLaunchStoreMouseModeStoreId = "";
            _gameLaunchStoreMouseModeHwnd = IntPtr.Zero;
            _gameLaunchStoreMouseModeProcessId = 0;
            Interlocked.Increment(ref _gameLaunchStoreMouseModeSessionId);

            if (!hideCursor)
                return;

            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                try { SetCursorPos(0, 0); } catch { }
            });
        }

        private bool TryActivateLaunchStoreMouseModeForGame(GameModel game)
        {
            string storeId = StorePolicyKeyForGame(game);
            if (string.IsNullOrWhiteSpace(storeId))
                return false;

            if (!TryFindLaunchStoreInteractiveWindow(storeId, out _, out var hwnd))
                return false;

            RestoreAndCenterInteractiveLauncherWindow(hwnd);
            StartGameLaunchStoreMouseMode(storeId, hwnd, force: true);
            return true;
        }

        private void RestoreAndCenterInteractiveLauncherWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero)
                return;

            ShowWindow(hwnd, 1);

            try
            {
                if (GetWindowRect(hwnd, out RECT rect))
                {
                    int width = Math.Max(320, rect.Width);
                    int height = Math.Max(240, rect.Height);
                    int screenW = (int)SystemParameters.PrimaryScreenWidth;
                    int screenH = (int)SystemParameters.PrimaryScreenHeight;
                    int x = Math.Max(0, (screenW - width) / 2);
                    int y = Math.Max(0, (screenH - height) / 2);
                    SetWindowPos(hwnd, HWND_TOP, x, y, 0, 0, SWP_NOSIZE);
                }
            }
            catch { }

            FocusExternalWindow(hwnd);
        }

        private bool TryActivateDirectRiotClientInputForGame(GameModel game)
        {
            if (!IsDirectRiotGameLaunch(game) ||
                !string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (_gameLaunchStoreMouseModeActive &&
                string.Equals(_gameLaunchStoreMouseModeStoreId, "Riot", StringComparison.OrdinalIgnoreCase))
            {
                if (_gameLaunchStoreMouseModeHwnd != IntPtr.Zero &&
                    IsWindow(_gameLaunchStoreMouseModeHwnd))
                {
                    return true;
                }

                StopGameLaunchStoreMouseMode(hideCursor: false);
            }

            if (!TryFindRiotWindow(out _, out var hwnd))
                return false;

            RestoreAndCenterInteractiveLauncherWindow(hwnd);
            StartGameLaunchStoreMouseMode("Riot", hwnd, force: true);
            return true;
        }

        private void StoreExeControllerLoop(int sessionId)
        {
            bool StoreCanReceiveMouseInput()
            {
                return _storeMouseModeActive &&
                       !_storeMouseInputTemporarilyDisabled &&
                       IsStoreControllerContextActive(sessionId);
            }

            SharedGamepadControllerLoop(
                () => IsStoreLogicalSessionActive(sessionId),
                () =>
                {
                    if (_storeSessionId != sessionId) return;

                    bool vkbWasOpen = false;
                    Dispatcher.Invoke(() =>
                    {
                        vkbWasOpen = _desktopVkb?.IsVisible == true;
                        if (vkbWasOpen)
                        {
                            _desktopVkb?.Close();
                            _desktopVkb = null;
                        }
                    });
                    if (vkbWasOpen) return;

                    Dispatcher.Invoke(MinimizeStoreSessionAndShowMenu);
                },
                handleXboxButton: false,
                shouldAcceptInput: StoreCanReceiveMouseInput
            );

        }

        private void StartDialogControllerMode(Func<bool>? targetActive = null)
        {
            if (_dialogModeActive) return;
            int generation = Interlocked.Increment(ref _dialogControllerGeneration);
            _dialogModeActive = true;

            // Garante que o cursor apareÃ§a para o usuÃ¡rio interagir com o dialog
            EnsureCursorVisible();
            _mainScreenMouseVisible = true;

            new Thread(() =>
            {
                SharedGamepadControllerLoop(
                    () => _dialogModeActive &&
                          Volatile.Read(ref _dialogControllerGeneration) == generation,
                    () => { if (targetActive?.Invoke() != false) SendVirtualKey(0x1B); },
                    instantPrimaryClick: true,
                    requiredForeground: targetActive,
                    inputProvider: GetNativeDialogControllerInput
                );
            })
            { IsBackground = true }.Start();
        }

        private long _nativeDialogInputShieldToken;

        private void SetNativeDialogInputShield(bool enabled)
        {
            try { if (webView != null) webView.IsHitTestVisible = !enabled; } catch { }
            try { if (_ytWebView != null) _ytWebView.IsHitTestVisible = !enabled; } catch { }
        }

        private void NotifyNativeDialogReturned(string source = "nativeDialog")
        {
            try
            {
                string payload = JsonSerializer.Serialize(new
                {
                    type = "nativeDialogReturned",
                    source
                });
                webView?.CoreWebView2?.PostWebMessageAsString(payload);
                _ytWebView?.CoreWebView2?.PostWebMessageAsString(payload);
            }
            catch { }
        }

        private void NotifyNativeDialogOpened(string source = "nativeDialog")
        {
            try
            {
                string payload = JsonSerializer.Serialize(new
                {
                    type = "nativeDialogOpened",
                    source
                });
                webView?.CoreWebView2?.PostWebMessageAsString(payload);
                _ytWebView?.CoreWebView2?.PostWebMessageAsString(payload);
            }
            catch { }
        }

        private void BeginNativeDialogInputShield(string source)
        {
            Interlocked.Increment(ref _nativeDialogInputShieldToken);
            SetNativeDialogInputShield(true);
            NotifyNativeDialogOpened(source);
            try
            {
                webView?.CoreWebView2?.ExecuteScriptAsync("try{window._doorpiNativeDialogActive=true;window._doorpiSuppressNativeDialogPointer?.(6000);}catch(e){}");
                _ytWebView?.CoreWebView2?.ExecuteScriptAsync("try{window._doorpiNativeDialogActive=true;window._doorpiSuppressNativeDialogPointer?.(6000);}catch(e){}");
            }
            catch { }
        }

        private void EndNativeDialogInputShield(string source = "nativeDialog")
        {
            long token = Interlocked.Read(ref _nativeDialogInputShieldToken);
            try
            {
                webView?.CoreWebView2?.ExecuteScriptAsync("try{window._doorpiNativeDialogActive=false;}catch(e){}");
                _ytWebView?.CoreWebView2?.ExecuteScriptAsync("try{window._doorpiNativeDialogActive=false;}catch(e){}");
            }
            catch { }
            NotifyNativeDialogReturned(source);

            try
            {
                webView?.Focus();
                if (webView != null) Keyboard.Focus(webView);
            }
            catch { }

            _ = Task.Run(async () =>
            {
                await Task.Delay(650).ConfigureAwait(false);
                Dispatcher.Invoke(() =>
                {
                    if (Interlocked.Read(ref _nativeDialogInputShieldToken) != token)
                        return;
                    SetNativeDialogInputShield(false);
                });
            });
        }

        private void CenterOwnedDialogSoon()
        {
            Task.Run(async () =>
            {
                for (int i = 0; i < 12 && _dialogModeActive; i++)
                {
                    await Task.Delay(80).ConfigureAwait(false);
                    if (!_dialogModeActive) return;
                    if (TryCenterOwnedCommonDialog())
                        return;
                }
            });
        }

        private bool TryCenterOwnedCommonDialog()
        {
            IntPtr dialogHwnd = FindOwnedCommonDialogWindow();
            if (dialogHwnd == IntPtr.Zero || !GetWindowRect(dialogHwnd, out RECT rect))
                return false;

            int width = Math.Max(420, rect.Width);
            int height = Math.Max(260, rect.Height);

            int ownerLeft;
            int ownerTop;
            int ownerWidth;
            int ownerHeight;

            try
            {
                var ownerTopLeft = PointToScreen(new Point(0, 0));
                ownerLeft = (int)ownerTopLeft.X;
                ownerTop = (int)ownerTopLeft.Y;
                ownerWidth = (int)(ActualWidth > 0 ? ActualWidth : SystemParameters.PrimaryScreenWidth);
                ownerHeight = (int)(ActualHeight > 0 ? ActualHeight : SystemParameters.PrimaryScreenHeight);
            }
            catch
            {
                ownerLeft = 0;
                ownerTop = 0;
                ownerWidth = (int)SystemParameters.PrimaryScreenWidth;
                ownerHeight = (int)SystemParameters.PrimaryScreenHeight;
            }

            int x = ownerLeft + Math.Max(0, (ownerWidth - width) / 2);
            int y = ownerTop + Math.Max(0, (ownerHeight - height) / 2);

            SetWindowPos(dialogHwnd, HWND_TOP, x, y, 0, 0, SWP_NOSIZE);
            SetCursorPos(x + Math.Min(width - 40, Math.Max(40, width / 2)), y + Math.Min(height - 40, Math.Max(40, height / 2)));
            return true;
        }

        private IntPtr FindOwnedCommonDialogWindow()
        {
            int currentPid = Environment.ProcessId;
            IntPtr found = IntPtr.Zero;

            EnumWindows((hWnd, _) =>
            {
                if (!IsWindowVisible(hWnd)) return true;

                GetWindowProcessId(hWnd, out uint windowPid);
                if ((int)windowPid != currentPid) return true;

                var className = new StringBuilder(128);
                if (GetClassName(hWnd, className, className.Capacity) <= 0) return true;
                if (!string.Equals(className.ToString(), "#32770", StringComparison.Ordinal)) return true;

                if (!GetWindowRect(hWnd, out RECT dialogRect) || dialogRect.Width < 300 || dialogRect.Height < 180)
                    return true;

                found = hWnd;
                return false;
            }, IntPtr.Zero);

            return found;
        }

        private void StopDialogControllerMode()
        {
            if (!_dialogModeActive) return;
            _dialogModeActive = false;
            Interlocked.Increment(ref _dialogControllerGeneration);
            ReleaseMouseButtons();
            Interlocked.Exchange(ref _returnFromExternalModeSuppressUntil,
                DateTime.UtcNow.AddMilliseconds(220).Ticks);

            Dispatcher.Invoke(() => {
                _desktopVkb?.Close();
                _desktopVkb = null;
            });

            // Reesconde o cursor ao voltar pro Doorpi
            ResetCursorForMainScreen();
        }

        // Helper para abrir o VKB sem duplicar cÃ³digo
        private void OpenMediaExeVkb(POINT? textClick, Func<bool>? targetActive = null)
        {
            Dispatcher.Invoke(() =>
            {
                if (_desktopVkb != null) return;

                _desktopVkb = new DesktopVkbWindow();
                _desktopVkb.SetLocalization(_vkbStrBackspace, _vkbStrEnter, _vkbStrClose,
                                            _vkbStrShift, _vkbStrSpace, _vkbStrSym, _vkbStrAbc);
                _desktopVkb.OnKeyPressed += txt =>
                {
                    if (targetActive?.Invoke() == false) return;
                    if (txt == "BKSP") SendVirtualKey(0x08);
                    else if (txt == "ENTER") SendVirtualKey(0x0D);
                    else if (txt == "CURSOR_LEFT") SendVirtualKey(0x25);
                    else if (txt == "CURSOR_RIGHT") SendVirtualKey(0x27);
                    else SendUnicodeString(txt);
                };
                _desktopVkb.OnCloseRequested += () => { _desktopVkb?.Close(); _desktopVkb = null; };

                if (textClick == null && IsCursorOnTextField(out var current)) textClick = current;
                if (textClick is POINT click)
                    _desktopVkb.PositionAt(new Rect(click.X, click.Y, 0, 0));
                else if (GetCursorPos(out var pointer))
                    _desktopVkb.PositionAt(new Rect(pointer.X, pointer.Y, 0, 0), nearField: false);
                _desktopVkb.Show();
            });
        }
        // Retorna a primeira janela visÃ­vel de um processo por PID
        private IntPtr FindVisibleWindowForProcess(int pid)
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows((hWnd, _) =>
            {
                GetWindowProcessId(hWnd, out uint wpid);
                if ((int)wpid == pid && IsWindowVisible(hWnd))
                {
                    // Verifica se a janela tem um tÃ­tulo (janelas de sistema/renderizaÃ§Ã£o Electron geralmente nÃ£o tÃªm)
                    int length = GetWindowTextLength(hWnd);
                    if (length > 0)
                    {
                        result = hWnd;
                        return false; // Achamos a janela real, para a busca
                    }
                }
                return true;
            }, IntPtr.Zero);
            return result;
        }

        private static readonly string[] _transitionalAppWindowMarkers =
        ["update", "updater", "install", "installer", "setup", "launcher", "bootstrap", "patcher", "splash", "crash reporter", "error report"];

        private bool IsConfidentExecutableAppWindow(IntPtr hwnd, ExecutableAppSession session, out RECT rect)
        {
            rect = default;
            if (hwnd == IntPtr.Zero || !IsWindow(hwnd) || !IsWindowVisible(hwnd) ||
                IsIconic(hwnd) || IsWindowCloaked(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero)
                return false;

            GetWindowProcessId(hwnd, out uint pidRaw);
            int pid = (int)pidRaw;
            if (pid <= 0 || !session.ContainsProcessGroupId(pid))
                return false;

            int extendedStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((extendedStyle & WS_EX_TOOLWINDOW) != 0 ||
                (style & WS_MAXIMIZEBOX) == 0 || !GetWindowRect(hwnd, out rect) ||
                rect.Width < 520 || rect.Height < 320)
                return false;

            var className = new StringBuilder(128);
            if (GetClassName(hwnd, className, className.Capacity) <= 0 ||
                string.Equals(className.ToString(), "#32770", StringComparison.Ordinal))
                return false;

            string title = GetWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title))
                return false;

            string processName;
            try
            {
                using Process process = Process.GetProcessById(pid);
                processName = SafeProcessName(process);
            }
            catch { return false; }

            string transitionText = $"{processName} {title}";
            return !_transitionalAppWindowMarkers.Any(marker =>
                transitionText.Contains(marker, StringComparison.OrdinalIgnoreCase));
        }

        private bool TryMaximizeConfirmedExecutableAppWindow(IntPtr preferredHwnd, ExecutableAppSession session)
        {
            if (session.AppWindowMaximized)
                return false;

            var candidates = new List<(IntPtr Hwnd, long Area, bool Foreground, bool Preferred)>();
            IntPtr foreground = GetForegroundWindow();
            GetWindowProcessId(foreground, out uint foregroundPidRaw);
            if (foreground == IntPtr.Zero || !session.ContainsProcessGroupId((int)foregroundPidRaw))
                return false;

            foreach (IntPtr hwnd in EnumerateTopLevelWindows())
            {
                if (!IsConfidentExecutableAppWindow(hwnd, session, out RECT rect))
                    continue;

                candidates.Add((
                    hwnd,
                    (long)rect.Width * rect.Height,
                    hwnd == foreground,
                    hwnd == preferredHwnd));
            }

            if (candidates.Count == 0)
                return false;

            IntPtr selected = candidates
                .OrderByDescending(candidate => candidate.Foreground)
                .ThenByDescending(candidate => candidate.Preferred)
                .ThenByDescending(candidate => candidate.Area)
                .First().Hwnd;

            // Never steal focus from Doorpi or another app while this background
            // watch is waiting for the executable's real window.
            if (GetForegroundWindow() != selected)
                return false;

            if (!IsConfidentExecutableAppWindow(selected, session, out _))
                return false;

            ShowWindow(selected, 3); // SW_MAXIMIZE
            if (!IsZoomed(selected)) return false;

            session.AppWindowMaximized = true;
            return true;
        }

        private bool IsValidExternalAppWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return false;
            if ((!IsWindowVisible(hWnd) && !IsIconic(hWnd)) || IsWindowCloaked(hWnd)) return false;
            if (!GetWindowRect(hWnd, out RECT rect)) return false;
            if (rect.Width < 240 || rect.Height < 160) return false;

            GetWindowProcessId(hWnd, out uint pidRaw);
            if (pidRaw == 0 || pidRaw == Environment.ProcessId) return false;

            try
            {
                var process = Process.GetProcessById((int)pidRaw);
                string processName = SafeProcessName(process);
                if (_shellProcessNames.Contains(processName)) return false;
                if (_knownLauncherProcessNames.Contains(processName)) return false;
            }
            catch { return false; }

            return true;
        }

        private bool WindowOrProcessMatchesAppName(IntPtr hWnd, Process process, string appName)
        {
            if (string.IsNullOrWhiteSpace(appName)) return false;

            string normalizedAppName = NormalizeGameName(appName);
            if (normalizedAppName.Length < 3) return false;

            string title = GetWindowTitle(hWnd);
            string processName = SafeProcessName(process);
            string processPath = SafeProcessPath(process);
            string fileName = Path.GetFileNameWithoutExtension(processPath);
            string haystack = NormalizeGameName($"{title} {processName} {fileName} {processPath}");

            if (haystack.Contains(normalizedAppName, StringComparison.OrdinalIgnoreCase))
                return true;

            var tokens = appName
                .Split(new[] { ' ', '-', '_', '.', ':', '(', ')', '[', ']' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizeGameName)
                .Where(t => t.Length >= 3)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (tokens.Length == 0) return false;
            int matches = tokens.Count(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));
            return matches >= Math.Min(2, tokens.Length);
        }

        private bool TryFindMediaExeWindowCandidate(
            ExecutableAppSession? session,
            string mediaUrl,
            string appName,
            bool allowNewWindowFallback,
            out Process? process,
            out IntPtr hwnd)
        {
            process = null;
            hwnd = IntPtr.Zero;

            var knownProcess = session?.Process;
            foreach (var p in GetMediaExeProcessGroup(mediaUrl, knownProcess)
                         .Concat(EnumerateMediaExeProcesses(mediaUrl, knownProcess))
                         .GroupBy(p =>
                         {
                             try { return p.Id; } catch { return -1; }
                         })
                         .Where(g => g.Key > 0)
                         .Select(g => g.First()))
            {
                try
                {
                    var h = FindVisibleWindowForProcess(p.Id);
                    if (h != IntPtr.Zero)
                    {
                        process = p;
                        hwnd = h;
                        return true;
                    }
                }
                catch { }
            }

            Process? bestNameProcess = null;
            IntPtr bestNameHwnd = IntPtr.Zero;
            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                if (!IsValidExternalAppWindow(hWnd)) continue;

                GetWindowProcessId(hWnd, out uint pidRaw);
                Process candidate;
                try { candidate = Process.GetProcessById((int)pidRaw); }
                catch { continue; }

                if (!WindowOrProcessMatchesAppName(hWnd, candidate, appName))
                {
                    candidate.Dispose();
                    continue;
                }

                bestNameProcess = candidate;
                bestNameHwnd = hWnd;
                break;
            }

            if (bestNameProcess != null && bestNameHwnd != IntPtr.Zero)
            {
                process = bestNameProcess;
                hwnd = bestNameHwnd;
                return true;
            }

            if (allowNewWindowFallback && session != null && session.BaselineProcessCount > 0)
            {
                foreach (var hWnd in EnumerateTopLevelWindows())
                {
                    if (!IsValidExternalAppWindow(hWnd)) continue;

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    int pid = (int)pidRaw;
                    if (session.IsBaselineProcess(pid)) continue;

                    Process candidate;
                    try { candidate = Process.GetProcessById(pid); }
                    catch { continue; }

                    string processName = SafeProcessName(candidate);
                    if (IsStoreAuxiliaryProcessName(processName) || IsProcessActiveStoreLauncher(candidate))
                    {
                        candidate.Dispose();
                        continue;
                    }

                    process = candidate;
                    hwnd = hWnd;
                    return true;
                }
            }

            return false;
        }

        // Varre os processos em execuÃ§Ã£o e retorna o que corresponde ao exePath
        private Process? FindRunningProcessForExe(string exePath)
        {
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath)) return null;
            try
            {
                string fullPath = Path.GetFullPath(exePath);
                string name = Path.GetFileNameWithoutExtension(exePath);
                var processes = Process.GetProcessesByName(name);

                // Primeiro tenta achar um processo que corresponda ao caminho exato e tenha janela visÃ­vel
                foreach (var p in processes)
                {
                    try
                    {
                        if (PathsEqual(SafeProcessPath(p), fullPath) && FindVisibleWindowForProcess(p.Id) != IntPtr.Zero)
                            return p;
                    }
                    catch { }
                }

                // Se nÃ£o achou com janela visÃ­vel, retorna qualquer um com o caminho exato
                foreach (var p in processes)
                {
                    try { if (PathsEqual(SafeProcessPath(p), fullPath)) return p; }
                    catch { }
                }
            }
            catch { }
            return null;
        }

        private MediaAppModel? FindMediaAppByUrlOrId(string urlOrId)
            => LoadMediaApps().FirstOrDefault(m =>
                string.Equals(m.Url, urlOrId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(m.Id, urlOrId, StringComparison.OrdinalIgnoreCase));

        private static string ResolveMediaExecutableUrl(MediaAppModel? media, string urlOrId)
            => !string.IsNullOrWhiteSpace(media?.Url) ? media!.Url : urlOrId;

        private static string ResolveMediaLaunchCommand(MediaAppModel? media, string urlOrId)
            => !string.IsNullOrWhiteSpace(media?.LaunchCommand)
                ? media!.LaunchCommand.Trim()
                : ResolveMediaExecutableUrl(media, urlOrId);

        private MediaAppModel? FindMediaAppForExecutableSession(string urlOrId)
        {
            var direct = FindMediaAppByUrlOrId(urlOrId);
            if (direct != null) return direct;

            return LoadMediaApps().FirstOrDefault(media =>
            {
                string executable = LaunchCommand.ExecutablePathOrName(media.LaunchCommand);
                return !string.IsNullOrWhiteSpace(executable) &&
                       string.Equals(executable, urlOrId, StringComparison.OrdinalIgnoreCase);
            });
        }

        private static string ResolveMediaExecutablePath(MediaAppModel? media, string urlOrId)
            => LaunchCommand.ExecutablePathOrName(ResolveMediaLaunchCommand(media, urlOrId));

        private Dictionary<int, int> SnapshotParentProcessIds()
        {
            var parents = new Dictionary<int, int>();
            IntPtr snapshot = IntPtr.Zero;

            try
            {
                snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (snapshot == IntPtr.Zero || snapshot == INVALID_HANDLE_VALUE)
                    return parents;

                var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
                if (!Process32FirstW(snapshot, ref entry))
                    return parents;

                do
                {
                    parents[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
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

            return parents;
        }

        private static bool HasAncestorInGroup(int pid, Dictionary<int, int> parentIds, HashSet<int> groupIds)
        {
            var seen = new HashSet<int>();
            int current = pid;

            while (parentIds.TryGetValue(current, out int parentPid) &&
                   parentPid > 0 &&
                   seen.Add(parentPid))
            {
                if (groupIds.Contains(parentPid))
                    return true;

                current = parentPid;
            }

            return false;
        }

        private static bool HasAncestorInExecutableGroup(
            int pid,
            Dictionary<int, int> parentIds,
            ExecutableAppSession session)
        {
            var seen = new HashSet<int>();
            int current = pid;

            while (parentIds.TryGetValue(current, out int parentPid) &&
                   parentPid > 0 &&
                   seen.Add(parentPid))
            {
                if (session.ContainsProcessGroupId(parentPid))
                    return true;

                current = parentPid;
            }

            return false;
        }

        private static bool ProcessPathBelongsToMediaRoot(Process process, string mediaUrl, string rootDirectory)
        {
            try
            {
                string processPath = SafeProcessPath(process);
                if (string.IsNullOrWhiteSpace(processPath)) return false;

                if (File.Exists(mediaUrl) && PathsEqual(processPath, mediaUrl))
                    return true;

                if (!string.IsNullOrWhiteSpace(rootDirectory))
                {
                    string fullProcessPath = Path.GetFullPath(processPath);
                    string fullRoot = Path.GetFullPath(rootDirectory).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    return fullProcessPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { }

            return false;
        }

        private void InitializeMediaExeProcessGroup(
            string mediaUrl,
            Process? rootProcess,
            HashSet<int>? baselineProcessIds = null,
            string? executablePath = null)
        {
            if (string.IsNullOrWhiteSpace(mediaUrl)) return;

            var session = GetOrCreateExecutableAppSession(mediaUrl, activate: false);
            session.ResetProcessTracking(baselineProcessIds ?? SnapshotProcessIds());
            session.ProcessGroupRootDirectory = "";
            session.ProcessGroupExeName = "";
            session.ExecutablePath = executablePath ?? ResolveMediaExecutablePath(FindMediaAppForExecutableSession(mediaUrl), mediaUrl);

            try
            {
                if (File.Exists(session.ExecutablePath))
                {
                    session.ExecutablePath = Path.GetFullPath(session.ExecutablePath);
                    session.ProcessGroupRootDirectory = Path.GetDirectoryName(session.ExecutablePath) ?? "";
                    session.ProcessGroupExeName = Path.GetFileNameWithoutExtension(session.ExecutablePath);
                }
                else if (!string.IsNullOrWhiteSpace(session.ExecutablePath))
                    session.ProcessGroupExeName = Path.GetFileNameWithoutExtension(session.ExecutablePath);
            }
            catch { }

            try
            {
                if (rootProcess != null && !SafeHasExited(rootProcess))
                    session.AddProcessGroupId(rootProcess.Id);
            }
            catch { }

            ExpandMediaExeProcessGroup(session);
        }

        private void ExpandMediaExeProcessGroup(ExecutableAppSession? session)
        {
            if (session == null || string.IsNullOrWhiteSpace(session.Url))
                return;

            if (session.ProcessGroupCount == 0)
            {
                try
                {
                    if (session.Process != null && !SafeHasExited(session.Process))
                        session.AddProcessGroupId(session.Process.Id);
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
                    if (session.ContainsProcessGroupId(pid)) continue;

                    bool isDescendant = HasAncestorInExecutableGroup(pid, parentIds, session);
                    bool isNewRelatedProcess =
                        !session.IsBaselineProcess(pid) &&
                        (ProcessPathBelongsToMediaRoot(process, session.ExecutablePath, session.ProcessGroupRootDirectory) ||
                         (!string.IsNullOrWhiteSpace(session.ProcessGroupExeName) &&
                          string.Equals(SafeProcessName(process), session.ProcessGroupExeName, StringComparison.OrdinalIgnoreCase)));

                    if (isDescendant || isNewRelatedProcess)
                    {
                        changed |= session.AddProcessGroupId(pid);
                    }
                }
            }
            while (changed);

            if (TryFindProtocolLaunchedMediaWindow(session, out var adoptedProcess, out var adoptedHwnd) &&
                adoptedProcess != null)
            {
                try
                {
                    session.AddProcessGroupId(adoptedProcess.Id);
                    session.AddAttachedWindowHandle(adoptedHwnd);
                    session.Process ??= adoptedProcess;
                }
                catch { }
            }
        }

        private bool TryFindProtocolLaunchedMediaWindow(ExecutableAppSession? session, out Process? process, out IntPtr hwnd)
        {
            process = null;
            hwnd = IntPtr.Zero;

            if (session == null || session.BaselineProcessCount == 0)
                return false;

            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                try
                {
                    if (!IsWindowVisible(hWnd) || IsIconic(hWnd))
                        continue;

                    GetWindowProcessId(hWnd, out uint pidRaw);
                    int pid = (int)pidRaw;
                    if (pid <= 0 || pid == Environment.ProcessId)
                        continue;

                    if (session.IsBaselineProcess(pid))
                        continue;

                    Process candidate;
                    try { candidate = Process.GetProcessById(pid); }
                    catch { continue; }

                    if (SafeHasExited(candidate))
                        continue;

                    string processName = SafeProcessName(candidate);
                    if (_knownLauncherProcessNames.Contains(processName) ||
                        IsStoreAuxiliaryProcessName(processName) ||
                        IsProcessActiveStoreLauncher(candidate))
                    {
                        continue;
                    }

                    if (!GetWindowRect(hWnd, out RECT rect) || rect.Width <= 0 || rect.Height <= 0)
                        continue;

                    process = candidate;
                    hwnd = hWnd;
                    return true;
                }
                catch { }
            }

            return false;
        }

        private List<Process> GetMediaExeProcessGroup(string mediaUrl, Process? knownProcess)
        {
            var media = FindMediaAppForExecutableSession(mediaUrl);
            string resolvedUrl = ResolveMediaExecutableUrl(media, mediaUrl);
            var session = GetExecutableAppSession(resolvedUrl) ?? GetExecutableAppSession(mediaUrl);

            if (session == null)
                return new List<Process>();

            if (knownProcess != null)
            {
                try
                {
                    if (!SafeHasExited(knownProcess))
                        session.AddProcessGroupId(knownProcess.Id);
                }
                catch { }
            }

            ExpandMediaExeProcessGroup(session);

            var result = new List<Process>();
            foreach (int pid in session.SnapshotProcessGroupIds())
            {
                try
                {
                    var process = Process.GetProcessById(pid);
                    if (!SafeHasExited(process))
                        result.Add(process);
                }
                catch { }
            }

            return result;
        }

        private List<Process> EnumerateMediaExeProcesses(string mediaUrl, Process? knownProcess)
        {
            var result = new List<Process>();
            var seen = new HashSet<int>();

            bool AddSeen(Process process)
            {
                try { return seen.Add(process.Id); }
                catch { return false; }
            }

            try
            {
                if (knownProcess != null && !SafeHasExited(knownProcess) && AddSeen(knownProcess))
                    result.Add(knownProcess);
            }
            catch { }

            if (string.IsNullOrWhiteSpace(mediaUrl))
                return result;

            string processName = "";
            string fullPath = "";

            try
            {
                var media = FindMediaAppForExecutableSession(mediaUrl);
                string executablePath = ResolveMediaExecutablePath(media, mediaUrl);
                if (File.Exists(executablePath))
                {
                    fullPath = Path.GetFullPath(executablePath);
                    processName = Path.GetFileNameWithoutExtension(executablePath);
                }
                else if (!string.IsNullOrWhiteSpace(executablePath))
                    processName = Path.GetFileNameWithoutExtension(executablePath);
            }
            catch { }

            if (string.IsNullOrWhiteSpace(processName))
                return result;

            Process[] processes;
            try { processes = Process.GetProcessesByName(processName); }
            catch { return result; }

            // Primeiro: correspondÃªncia forte por caminho, quando o Windows permite ler MainModule.
            foreach (var process in processes)
            {
                bool matchesPath = false;
                try
                {
                    string processPath = SafeProcessPath(process);
                    matchesPath = !string.IsNullOrWhiteSpace(processPath) && PathsEqual(processPath, fullPath);
                }
                catch { }

                if (matchesPath && AddSeen(process))
                    result.Add(process);
            }

            // Depois: fallback por nome do exe. Apps em tray podem nÃ£o expor caminho/janela, mas
            // ainda mantÃªm o processo principal com o mesmo nome.
            foreach (var process in processes)
            {
                if (!AddSeen(process)) continue;
                result.Add(process);
            }

            return result;
        }

        private Process? FindAliveMediaExeProcess(string mediaUrl, Process? knownProcess)
        {
            return GetMediaExeProcessGroup(mediaUrl, knownProcess).FirstOrDefault()
                   ?? EnumerateMediaExeProcesses(mediaUrl, knownProcess).FirstOrDefault();
        }

        private static string FirstNonEmpty(params string?[] values)
            => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) ?? "";

        private static string MediaGridVisual(MediaAppModel? media)
            => FirstNonEmpty(media?.GridImage, media?.GridStaticImage, media?.GridHorizontalImage, media?.GridHorizontalStaticImage);

        private static string MediaHeroVisual(MediaAppModel? media)
            => FirstNonEmpty(media?.HeroImage, media?.HeroStaticImage, media?.GridHorizontalImage, media?.GridImage, media?.GridStaticImage);

        private void KillMediaExeProcessTree(string mediaUrl, Process? knownProcess)
        {
            var killed = new HashSet<int>();

            void Kill(Process? process)
            {
                if (process == null) return;
                try
                {
                    if (SafeHasExited(process)) return;
                    int pid = process.Id;
                    if (!killed.Add(pid)) return;
                    process.Kill(true);
                }
                catch { }
            }

            var groupProcesses = GetMediaExeProcessGroup(mediaUrl, knownProcess);
            var targets = groupProcesses.Count > 0
                ? groupProcesses
                : EnumerateMediaExeProcesses(mediaUrl, knownProcess).ToList();

            try
            {
                var media = FindMediaAppByUrlOrId(mediaUrl);
                string resolvedUrl = ResolveMediaExecutableUrl(media, mediaUrl);
                var session = GetExecutableAppSession(resolvedUrl) ?? GetExecutableAppSession(mediaUrl);
                if (session != null)
                    CloseStoreAttachedWindows(session.SnapshotAttachedWindowHandles());
            }
            catch { }

            foreach (var process in targets)
                Kill(process);
        }

        private async Task TryMaximizeExternalWindowAsync(
            Process proc,
            string mediaUrl,
            bool requireControllerActive = true,
            CancellationToken token = default)
        {
            string mediaExecutablePath = ResolveMediaExecutablePath(FindMediaAppForExecutableSession(mediaUrl), mediaUrl);
            var targetSession = GetExecutableAppSession(mediaUrl);
            bool isSteamStoreLaunch =
                _isStoreLauncherSession &&
                IsSteamStoreWindowLookup(_activeStoreId ?? "", mediaUrl);
            bool isGogStoreLaunch =
                _isStoreLauncherSession &&
                IsGogStoreWindowLookup(_activeStoreId ?? "", mediaUrl);
            bool isEpicStoreLaunch = _isStoreLauncherSession && IsEpicStoreId(_activeStoreId) &&
                PathsEqual(_storeLauncherExe ?? "", mediaUrl);
            int maxAttempts = (isSteamStoreLaunch || isGogStoreLaunch) ? 1800 : 600;
            var focusedSteamInteractiveWindows = new HashSet<IntPtr>();
            bool gogInteractiveWindowFocused = false;

            for (int i = 0; i < maxAttempts; i++)
            {
                // CRÃTICO: Para imediatamente se saÃ­mos do modo (botÃ£o Xbox)
                if (token.IsCancellationRequested ||
                    (requireControllerActive &&
                     (!IsActiveExecutableAppSession(targetSession) || targetSession?.MouseModeActive != true))) return;

                await Task.Delay(200, token);
                try
                {
                    Process? targetProc = proc;
                    bool canResolveTargetLater =
                        _isStoreLauncherSession &&
                        (IsSteamStoreWindowLookup(_activeStoreId ?? "", mediaUrl) ||
                         IsGogStoreWindowLookup(_activeStoreId ?? "", mediaUrl));
                    if (!canResolveTargetLater && SafeHasExited(targetProc))
                    {
                        targetProc = FindRunningProcessForExe(mediaExecutablePath);
                        if (targetProc == null) continue;
                    }

                    IntPtr hwnd;
                    if (isEpicStoreLaunch)
                    {
                        if (_storePausedByDoorpi || token.IsCancellationRequested) return;
                        if (!TryFindEpicWindow(mediaUrl, out var epicProc, out hwnd, includeMinimized: true)) continue;
                        epicProc.Dispose();
                    }
                    else if (_isStoreLauncherSession &&
                        IsSteamStoreWindowLookup(_activeStoreId ?? "", mediaUrl))
                    {
                        if (!TryFindSteamWindow(out var steamProc, out var steamHwnd))
                        {
                            if (TryFindNewSteamInteractiveWindow(focusedSteamInteractiveWindows, out var steamInteractiveHwnd))
                            {
                                focusedSteamInteractiveWindows.Add(steamInteractiveHwnd);
                                FocusExternalWindowGracefullyDuringStoreLaunch(steamInteractiveHwnd, token);

                                _ = Dispatcher.BeginInvoke(() =>
                                {
                                    EnsureCursorVisible();
                                    _mainScreenMouseVisible = true;
                                    UpdateHoverStateInWebView();
                                });
                            }
                            continue;
                        }

                        targetProc = steamProc;
                        hwnd = steamHwnd;
                    }
                    else if (_isStoreLauncherSession &&
                             IsGogStoreWindowLookup(_activeStoreId ?? "", mediaUrl))
                    {
                        if (!TryFindGogWindow(mediaUrl, out var gogProc, out var gogHwnd))
                        {
                            if (!gogInteractiveWindowFocused &&
                                TryFindGogInteractiveWindow(out _, out var gogInteractiveHwnd))
                            {
                                FocusExternalWindow(gogInteractiveHwnd);
                                gogInteractiveWindowFocused = true;

                                _ = Dispatcher.BeginInvoke(() =>
                                {
                                    EnsureCursorVisible();
                                    _mainScreenMouseVisible = true;
                                    UpdateHoverStateInWebView();
                                });
                            }
                            continue;
                        }

                        targetProc = gogProc;
                        hwnd = gogHwnd;
                    }
                    else
                    {
                        if (SafeHasExited(targetProc))
                        {
                            targetProc = FindRunningProcessForExe(mediaExecutablePath);
                            if (targetProc == null) continue;
                        }

                        hwnd = targetProc.MainWindowHandle;
                        if (hwnd == IntPtr.Zero) hwnd = FindVisibleWindowForProcess(targetProc.Id);
                    }

                    if (hwnd != IntPtr.Zero)
                    {
                        if (token.IsCancellationRequested ||
                            (requireControllerActive &&
                             (!IsActiveExecutableAppSession(targetSession) || targetSession?.MouseModeActive != true))) return;

                        ShowWindow(hwnd, 3); // SW_MAXIMIZE
                        FocusExternalWindow(hwnd);
                        return;
                    }
                }
                catch { }
            }
        }

        private void FocusExternalWindowGracefullyDuringStoreLaunch(IntPtr hwnd, CancellationToken token)
        {
            if (hwnd == IntPtr.Zero)
                return;

            FocusExternalWindow(hwnd);

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(350, token).ConfigureAwait(false);
                    if (token.IsCancellationRequested)
                        return;

                    if (GetForegroundWindow() == hwnd)
                        return;

                    if (!IsForegroundDoorpi())
                        return;

                    if (!IsWindowVisible(hwnd))
                        return;

                    FocusExternalWindow(hwnd);
                }
                catch { }
            }, token);
        }

        private void StartMediaExeWatcher(Process? proc, string mediaUrl, string appName, CancellationToken token)
        {
            var watchedSession = GetOrCreateExecutableAppSession(mediaUrl, activate: false);
            bool autoMaximizeAppWindow = FindConfiguredEmulatorByExecutablePath(mediaUrl) == null;
            if (watchedSession.ProcessGroupCount == 0)
                InitializeMediaExeProcessGroup(mediaUrl, proc);

            _ = Task.Run(async () =>
            {
                try
                {
                    string executablePath = ResolveMediaExecutablePath(FindMediaAppForExecutableSession(mediaUrl), mediaUrl);
                    string exeName = Path.GetFileNameWithoutExtension(executablePath);
                    bool hasStarted = false;
                    DateTime startTime = DateTime.UtcNow;

                    // ==============================================================
                    // FASE 1: AGUARDANDO O APP ABRIR (Alta TolerÃ¢ncia - AtÃ© 3 Minutos)
                    // ==============================================================
                    while (!hasStarted && !token.IsCancellationRequested)
                    {
                        if (watchedSession.WatcherPaused) { await Task.Delay(100, token); continue; }

                        if ((DateTime.UtcNow - startTime).TotalMinutes > 3)
                        {
                            if (IsActiveExecutableAppSession(watchedSession))
                                SendGameLaunchStatus("gameLaunchFailed", appName, "", "", "timeout");
                            ReturnToDoorpiFromMedia(watchedSession);
                            return;
                        }

                        bool foundWindow = TryFindMediaExeWindowCandidate(
                            watchedSession,
                            mediaUrl,
                            appName,
                            allowNewWindowFallback: true,
                            out var activeProcess,
                            out var activeHwnd);

                        if (foundWindow && activeHwnd != IntPtr.Zero)
                        {
                            if (activeProcess != null)
                            {
                                proc = activeProcess;
                                watchedSession.Process = activeProcess;
                                try { watchedSession.AddProcessGroupId(activeProcess.Id); } catch { }
                            }

                            hasStarted = true;
                            if (IsActiveExecutableAppSession(watchedSession))
                                SendGameLaunchStatus("gameLaunchReady");

                            await EnsureMinimumAnimationTimeAsync(token);
                            if (token.IsCancellationRequested || (!watchedSession.MouseModeActive && !watchedSession.GamepadDisabled)) return;

                            await Task.Delay(300, token);
                            if (token.IsCancellationRequested || (!watchedSession.MouseModeActive && !watchedSession.GamepadDisabled)) return;

                            Dispatcher.Invoke(() =>
                            {
                                if (!IsActiveExecutableAppSession(watchedSession)) return;
                                if (this.Topmost) this.Topmost = false;
                                // Empurra o Doorpi para o fundo da pilha Z-order, atrÃ¡s de todos os apps
                                SetWindowPos(_mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                                FocusExternalWindow(activeHwnd);

                            });

                            if (autoMaximizeAppWindow && IsActiveExecutableAppSession(watchedSession))
                                TryMaximizeConfirmedExecutableAppWindow(activeHwnd, watchedSession);

                            if (IsActiveExecutableAppSession(watchedSession))
                            {
                                SendGameLaunchStatus("gameLaunchDone");
                                DiscordRpcManager.Instance.UpdateState("media", mediaUrl, appName);
                            }

                            break;
                        }

                        await Task.Delay(500, token);
                    }

                    // ==============================================================
                    // FASE 2: APP EM EXECUÃ‡ÃƒO (Retorno Imediato ao Fechar)
                    // ==============================================================
                    int missingCount = 0;
                    DateTime unresponsiveSinceUtc = DateTime.MinValue;
                    while (!token.IsCancellationRequested)
                    {
                        if (_storePausedByDoorpi)
                        {
                            missingCount = 0;
                            await Task.Delay(200, token);
                            continue;
                        }

                        var processList = GetMediaExeProcessGroup(mediaUrl, proc);
                        if (processList.Count == 0)
                        {
                            try { processList = Process.GetProcessesByName(exeName).ToList(); }
                            catch { processList = new List<Process>(); }
                        }
                        bool hasActiveWindow = false;
                        IntPtr activeWindowHwnd = IntPtr.Zero;

                        foreach (var p in processList)
                        {
                            IntPtr h = FindVisibleWindowForProcess(p.Id);

                            // A MÃGICA: A janela precisa existir (h != Zero) E NÃƒO ESTAR MINIMIZADA (!IsIconic)
                            if (h != IntPtr.Zero && !IsIconic(h))
                            {
                                proc = p;
                                watchedSession.Process = p;
                                try
                                {
                                    watchedSession.AddProcessGroupId(p.Id);
                                    watchedSession.AddAttachedWindowHandle(h);
                                }
                                catch { }

                                hasActiveWindow = true;
                                activeWindowHwnd = h;
                                break;
                            }
                        }

                        if (hasActiveWindow && IsWindowMarkedNotResponding(activeWindowHwnd))
                        {
                            if (unresponsiveSinceUtc == DateTime.MinValue)
                            {
                                unresponsiveSinceUtc = DateTime.UtcNow;
                                Debug.WriteLine($"[MediaWatcher] Unresponsive window detected: {appName}");
                            }
                            else if (DateTime.UtcNow - unresponsiveSinceUtc >= HUNG_WINDOW_RECOVERY_GRACE)
                            {
                                Debug.WriteLine($"[MediaWatcher] Recovering unresponsive app: {appName}");
                                KillMediaExeProcessTree(mediaUrl, proc);
                                await Task.Delay(350, token).ConfigureAwait(false);
                                ReturnToDoorpiFromMedia(watchedSession);
                                return;
                            }
                        }
                        else
                        {
                            unresponsiveSinceUtc = DateTime.MinValue;
                        }

                        if (!hasActiveWindow)
                        {
                            if (TryFindMediaExeWindowCandidate(
                                    watchedSession,
                                    mediaUrl,
                                    appName,
                                    allowNewWindowFallback: true,
                                    out var inheritedProcess,
                                    out var inheritedHwnd) &&
                                inheritedProcess != null &&
                                inheritedHwnd != IntPtr.Zero &&
                                !IsIconic(inheritedHwnd))
                            {
                                proc = inheritedProcess;
                                watchedSession.Process = inheritedProcess;
                                try
                                {
                                    watchedSession.AddProcessGroupId(inheritedProcess.Id);
                                    watchedSession.AddAttachedWindowHandle(inheritedHwnd);
                                }
                                catch { }

                                hasActiveWindow = true;
                                activeWindowHwnd = inheritedHwnd;
                                missingCount = 0;
                            }
                        }

                        // DEPOIS â€” 2 checks Ã— 200ms = 400ms mÃ¡ximo, mais tolerante que 1 check
                        if (!hasActiveWindow)
                        {
                            bool mediaProcessStillAlive = processList.Any(p =>
                            {
                                try { return !SafeHasExited(p); } catch { return false; }
                            });
                            if (!mediaProcessStillAlive)
                            {
                                try { mediaProcessStillAlive = FindRunningProcessForExe(executablePath) != null; } catch { }
                            }

                            if (mediaProcessStillAlive)
                            {
                                Dispatcher.Invoke(() => FinalizeMediaExeTraySession(watchedSession));
                                return;
                            }

                            missingCount++;
                            if (missingCount >= 2)
                            {
                                ReturnToDoorpiFromMedia(watchedSession);
                                return;
                            }
                        }
                        else
                        {
                            missingCount = 0;
                        }

                        await Task.Delay(200, token);
                    }
                }
                catch (Exception ex) { Debug.WriteLine($"[Watcher] {ex.Message}"); }
            }, token);
        }

        private void FinalizeMediaExeTraySession(ExecutableAppSession session)
        {
            string mediaUrl = session.Url;
            var media = FindMediaAppByUrlOrId(mediaUrl);
            string resolvedUrl = ResolveMediaExecutableUrl(media, mediaUrl);

            var process = FindAliveMediaExeProcess(resolvedUrl, session.Process);
            session.MouseModeActive = false;
            session.ControllerActive = false;
            session.GamepadDisabled = !session.MouseModeRequested;
            session.MouseInputTemporarilyDisabled = false;
            session.WatcherPaused = false;
            session.DoorpiSuspended = true;

            if (process != null)
                session.Process = process;

            if (!IsActiveExecutableAppSession(session))
            {
                SendRuntimeSessionsToUI();
                return;
            }

            try { _desktopVkb?.Close(); } catch { }
            _desktopVkb = null;

            ClearExecutionLock();
            SendRuntimeSessionsToUI();
            ForceFocus();
        }

        private Process? StartMediaExecutable(string mediaUrl)
        {
            try
            {
                var media = FindMediaAppForExecutableSession(mediaUrl);
                string command = ResolveMediaLaunchCommand(media, mediaUrl);
                return string.IsNullOrWhiteSpace(command)
                    ? null
                    : LaunchCommand.Start(command);
            }
            catch { return null; }
        }

        private async Task<(Process? Process, IntPtr Hwnd)> WaitForMediaExeWindowAsync(
            string mediaUrl,
            string appName,
            int attempts,
            int delayMs,
            bool allowNewWindowFallback,
            CancellationToken token = default)
        {
            for (int i = 0; i < attempts && !token.IsCancellationRequested; i++)
            {
                var session = GetExecutableAppSession(mediaUrl);
                if (TryFindMediaExeWindowCandidate(session, mediaUrl, appName, allowNewWindowFallback, out var candidateProcess, out var candidateHwnd) &&
                    candidateProcess != null &&
                    candidateHwnd != IntPtr.Zero)
                {
                    return (candidateProcess, candidateHwnd);
                }

                var alive = FindAliveMediaExeProcess(mediaUrl, session?.Process);
                if (alive != null)
                {
                    var hwnd = FindAnyWindowForProcess(alive.Id);
                    if (hwnd == IntPtr.Zero) hwnd = alive.MainWindowHandle;
                    if (hwnd != IntPtr.Zero)
                        return (alive, hwnd);
                }

                await Task.Delay(delayMs, token).ConfigureAwait(false);
            }

            return (null, IntPtr.Zero);
        }

        private async Task<(Process? Process, IntPtr Hwnd)> RestoreMediaExeWindowWithFallbacksAsync(
            string mediaUrl,
            string appName,
            CancellationToken token = default)
        {
            string executablePath = ResolveMediaExecutablePath(FindMediaAppForExecutableSession(mediaUrl), mediaUrl);
            var found = await WaitForMediaExeWindowAsync(mediaUrl, appName, 16, 125, allowNewWindowFallback: false, token).ConfigureAwait(false);
            if (found.Hwnd != IntPtr.Zero)
                return found;

            var session = GetOrCreateExecutableAppSession(mediaUrl, activate: false);
            var aliveBeforeRelaunch = FindAliveMediaExeProcess(mediaUrl, session.Process);
            if (aliveBeforeRelaunch != null && !string.IsNullOrWhiteSpace(executablePath))
            {
                session.ReplaceBaselineProcessIds(SnapshotProcessIds());
                StartMediaExecutable(mediaUrl);
                found = await WaitForMediaExeWindowAsync(mediaUrl, appName, 24, 125, allowNewWindowFallback: true, token).ConfigureAwait(false);
                if (found.Hwnd != IntPtr.Zero)
                    return found;
            }

            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                try { KillMediaExeProcessTree(mediaUrl, aliveBeforeRelaunch); } catch { }
                await Task.Delay(250, token).ConfigureAwait(false);
                var baselineBeforeLaunch = SnapshotProcessIds();
                var relaunched = StartMediaExecutable(mediaUrl);
                if (relaunched != null)
                {
                    InitializeMediaExeProcessGroup(mediaUrl, relaunched, baselineBeforeLaunch, executablePath);
                    session.Process = relaunched;
                }

                found = await WaitForMediaExeWindowAsync(mediaUrl, appName, 32, 125, allowNewWindowFallback: true, token).ConfigureAwait(false);
                if (found.Hwnd != IntPtr.Zero)
                    return found;
            }

            return (FindAliveMediaExeProcess(mediaUrl, session.Process), IntPtr.Zero);
        }

        // Helper para centralizar a volta ao Doorpi

        // DEPOIS
        private void ReturnToDoorpiFromMedia(string? mediaUrl = null)
        {
            ExecutableAppSession? session = ActiveExecutableAppSession;
            if (!string.IsNullOrWhiteSpace(mediaUrl))
            {
                var media = FindMediaAppByUrlOrId(mediaUrl);
                string resolvedUrl = ResolveMediaExecutableUrl(media, mediaUrl);
                session = GetExecutableAppSession(resolvedUrl) ?? GetExecutableAppSession(mediaUrl);
            }

            if (session != null)
                ReturnToDoorpiFromMedia(session);
        }

        private void ReturnToDoorpiFromMedia(ExecutableAppSession session)
        {
            int capturedSession = session.SessionId;
            string capturedUrl = session.Url;
            bool ownsForeground = IsActiveExecutableAppSession(session);

            // -- Para imediatamente a Thread do Mouse, mas MANTÃ‰M as variÃ¡veis de processo VIVAS --
            session.MouseModeActive = false;
            session.ControllerActive = false;
            session.GamepadDisabled = !session.MouseModeRequested;
            session.DoorpiSuspended = false;

            var aliveProcess = FindAliveMediaExeProcess(capturedUrl, session.Process);
            bool processStillAlive = aliveProcess != null;
            if (processStillAlive)
                session.Process = aliveProcess;
            else
                ClearExecutableAppSession(session);

            if (!ownsForeground)
            {
                SendRuntimeSessionsToUI();
                return;
            }

            EnsureCursorHidden();
            _mainScreenMouseVisible = false;
            _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
            try { SetCursorPos(0, 0); } catch { }

            Interlocked.Exchange(ref _returnFromExternalModeSuppressUntil,
                DateTime.UtcNow.AddMilliseconds(350).Ticks);

            SendGameLaunchStatus("gameLaunchDone");

            Dispatcher.Invoke(() =>
            {
                if (processStillAlive &&
                    (!IsActiveExecutableAppSession(session) || session.SessionId != capturedSession))
                    return;
                if (!processStillAlive &&
                    !string.IsNullOrWhiteSpace(_activeExecutableAppSessionKey) &&
                    !string.Equals(_activeExecutableAppSessionKey, session.Key, StringComparison.OrdinalIgnoreCase))
                    return;

                _desktopVkb?.Close();
                _desktopVkb = null;

                EnsureCursorVisible();
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                SetCursorPos(0, 0);

                if (processStillAlive)
                {
                    RestoreDoorpiAfterMinimizingMediaExe();
                    return;
                }

                if (WindowState != WindowState.Maximized) WindowState = WindowState.Maximized;
                ReleaseDoorpiTopmost();

                SetWindowPos(_mainWindowHandle, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
                Activate();
                ForceFocus();
                webView?.CoreWebView2?.ExecuteScriptAsync(
                    "window.isMediaAppActive = false; window.focusFeaturedCard?.();");
                SendRuntimeSessionsToUI();
            });
        }

        private void RestoreDoorpiAfterMinimizingMediaExe()
        {
            _mainUiGamepadSuspendedForGame = false;
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks, 0);
            Interlocked.Exchange(ref _focusRestoredAtTicks, DateTime.UtcNow.Ticks);
            Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks, 0);
            ReleaseAllStuckKeys();

            _ = Dispatcher.BeginInvoke(() =>
            {
                var hwnd = _mainWindowHandle != IntPtr.Zero
                    ? _mainWindowHandle
                    : new System.Windows.Interop.WindowInteropHelper(this).Handle;

                if (WindowState != WindowState.Maximized) WindowState = WindowState.Maximized;
                ReleaseDoorpiTopmost();

                this.Show();
                SetForegroundWindow(hwnd);
                Activate();

                EnsureCursorVisible();
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                try { SetCursorPos(0, 0); } catch { }

                webView?.Focus();
                Keyboard.Focus(webView);

                webView?.CoreWebView2?.ExecuteScriptAsync(
                    "window.isDoorpiFocused = true; window.isMediaAppActive = false; window.isGameLaunchActive = false; window._doorpiGameInputSuppressedUntil = 0; window._doorpiOfficialReturnSuppressUntil = 0;");
                webView?.CoreWebView2?.PostWebMessageAsString(
                    JsonSerializer.Serialize(new
                    {
                        type = "windowFocused",
                        appAlive = true,
                        hasBlockingSession = false,
                        hasLiveExternalSession = true,
                        shouldMuteDoorpiAudio = true
                    }));

                SendRuntimeSessionsToUI();
                DiscordRpcManager.Instance.UpdateState("menu");
            });
        }
        private void MinimizeAllWindowsExcept(IntPtr excludeHwnd)
        {
            IntPtr doorpiHwnd = _mainWindowHandle;
            IntPtr shellWindow = GetShellWindow(); // Desktop/Barra de tarefas

            EnumWindows((hWnd, _) =>
            {
                // NÃ£o minimiza: o prÃ³prio Doorpi, o novo App, ou a Ã¡rea de trabalho/barra de tarefas
                if (hWnd == excludeHwnd || hWnd == doorpiHwnd || hWnd == shellWindow)
                    return true;

                if (IsWindowVisible(hWnd))
                {
                    // Verifica se a janela tem tÃ­tulo (evita minimizar processos invisÃ­veis do sistema)
                    if (GetWindowTextLength(hWnd) > 0)
                    {
                        // SW_MINIMIZE = 6
                        ShowWindow(hWnd, 6);
                    }
                }
                return true;
            }, IntPtr.Zero);
        }
        private void EnterMediaExeMode(
            Process proc,
            string url,
            string appName,
            string heroImg,
            string gridImg,
            HashSet<int>? baselineProcessIds = null,
            string? executablePath = null,
            bool closeProcessOnReturn = false,
            bool allowControllerInput = true)
        {
            _mainUiOwnsDirectionalNavigation = false;
            ActivateExecutableAppSession(url);
            var executableSession = EnsureExecutableAppSession(url);
            if (executableSession.MouseModeActive) return;

            executableSession.WatcherCts?.Cancel();
            executableSession.WatcherCts = new CancellationTokenSource();

            int sessionId = NextExecutableAppSessionId(executableSession);

            executableSession.Process = proc;
            executableSession.Url = url;
            InitializeMediaExeProcessGroup(url, proc, baselineProcessIds, executablePath);
            executableSession.MouseModeRequested = allowControllerInput;
            executableSession.MouseModeInitialized = true;
            executableSession.GamepadDisabled = !allowControllerInput;
            executableSession.MouseModeActive = true;
            executableSession.MouseInputTemporarilyDisabled = !allowControllerInput;
            executableSession.WatcherPaused = false;
            executableSession.DoorpiSuspended = false;
            executableSession.CloseProcessOnReturn = closeProcessOnReturn;
            executableSession.AllowControllerInput = allowControllerInput;

            Dispatcher.Invoke(() =>
            {
                while (ShowCursor(true) < 0) { }
                _mainScreenMouseVisible = true;
                if (allowControllerInput)
                {
                    CenterCursorOnScreen();
                    UpdateHoverStateInWebView(); // Devolve controle do hover se for MÃ­dia
                }
            });

            SendGameLaunchStatus("gameLaunching", appName, heroImg, gridImg, "app");
            TryMaximizeConfirmedExecutableAppWindow(IntPtr.Zero, executableSession);
            StartMediaExeWatcher(proc, url, appName, executableSession.WatcherCts.Token);
            EnsureMediaExeShortcutThread(sessionId);
            if (allowControllerInput)
                EnsureMediaExeControllerThread(sessionId);
            SendRuntimeSessionsToUI();
        }
        private void ExitMediaExeMode()
        {
            if (!_mediaExeModeActive && _mediaExeProcess == null) return;
            _mediaExeWatcherCts?.Cancel();
            ClearExecutableAppSession();


            Dispatcher.Invoke(() =>
            {
                _desktopVkb?.Close();
                _desktopVkb = null;
                ResetCursorForMainScreen();
            });
        }
        private void SendUnicodeString(string text)
        {
            TryRouteInputThroughElevatedBridgeIfNeeded();
            if (TrySendElevatedUnicodeString(text)) return;

            var inputs = new List<INPUT>();
            foreach (char c in text)
            {
                // Pressionar a tecla
                var down = new INPUT { type = INPUT_KEYBOARD };
                down.U.ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE };
                inputs.Add(down);

                // Soltar a tecla
                var up = new INPUT { type = INPUT_KEYBOARD };
                up.U.ki = new KEYBDINPUT { wScan = c, dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP };
                inputs.Add(up);
            }
            SendInputs(inputs.ToArray());
        }
        private void EnterDesktopMode()
        {
            _mainUiOwnsDirectionalNavigation = false;
            // Se estÃ¡vamos no topo protegendo o fundo, liberamos a prioridade
            ReleaseDoorpiTopmost();

            // Garante que o explorer esteja vivo para o usuÃ¡rio usar o PC
            EnsureExplorerIsRunningInBackstage();

            // 1. Minimiza o App
            WindowState = WindowState.Minimized;

            // 2. Calcula o meio exato do monitor
            int centerX = (int)(SystemParameters.PrimaryScreenWidth / 2);
            int centerY = (int)(SystemParameters.PrimaryScreenHeight / 2);

            // 3. Joga o ponteiro do mouse fisicamente para o centro
            SetCursorPos(centerX, centerY);


            // 4. Inicia a leitura do controle
            StartSystemControllerMode();
        }

        private void ExitDesktopMode()
        {
            if (!_systemControllerActive) return;

            Interlocked.Exchange(ref _returnFromExternalModeSuppressUntil,
                DateTime.UtcNow.AddMilliseconds(350).Ticks);
            _systemControllerActive = false;


            Dispatcher.Invoke(() => {
                _desktopVkb?.Close();
                _desktopVkb = null;

                WindowState = WindowState.Maximized;

                ReleaseDoorpiTopmost();

                Activate();
                ForceFocus();
            });
        }
        private void StartSystemControllerMode()
        {
            if (_systemControllerActive) return;
            _systemControllerActive = true;
            _systemControllerThread = new Thread(SystemControllerLoop) { IsBackground = true };
            _systemControllerThread.Start();
        }

        private void StopSystemControllerMode()
        {
            _systemControllerActive = false;


        }


        private void SystemControllerLoop()
        {
            var sw = Stopwatch.StartNew();
            var buttonTracker = new XInputButtonTracker();
            var initialInput = GetUnifiedControllerInput();
            buttonTracker.Update(initialInput.Source ?? XInputControllerHub.Read());

            double remainderX = 0, remainderY = 0;
            bool aWasOnTextField = false, aDragOccurred = false;
            POINT textClick = default, pendingTextClick = default;
            bool aDoubleClickPending = false;
            DateTime lastAReleaseTime = DateTime.MinValue;

            bool isHoldingX = false;
            DateTime xPressTime = DateTime.MinValue, lastBackspaceFired = DateTime.MinValue;

            var prevAnalogActive = new Dictionary<VkbHoldAction, bool> {
                { VkbHoldAction.MoveUp, false }, { VkbHoldAction.MoveDown, false },
                { VkbHoldAction.MoveLeft, false }, { VkbHoldAction.MoveRight, false },
                { VkbHoldAction.CursorLeft, false }, { VkbHoldAction.CursorRight, false },
                { VkbHoldAction.ToggleLayer, false }
            };

            bool ignoreNextBRelease = false;
            bool isClicking = false;
            double clickAccumX = 0, clickAccumY = 0;
            bool dragBrokeThreshold = false;

            while (_systemControllerActive)
            {
                if (BrowserPermissionDialog.InputCaptured)
                {
                    aDoubleClickPending = false;
                    buttonTracker.Update(XInputControllerHub.Read());
                    Thread.Sleep(16);
                    continue;
                }
                if (aDoubleClickPending && (DateTime.Now - lastAReleaseTime).TotalMilliseconds > 300)
                {
                    aDoubleClickPending = false;
                    if (IsForegroundWindowNativeWindows()) OpenNativeTouchKeyboard();
                    else OpenMediaExeVkb(pendingTextClick);
                }

                try
                {
                    double dt = sw.Elapsed.TotalSeconds;
                    sw.Restart();
                    dt = Math.Clamp(dt, 0, 0.05);

                    bool vkbIsOpen = _desktopVkb != null;
                    if (!_systemControllerActive) break;

                    bool anyVkbUp = false, anyVkbDown = false, anyVkbLeft = false, anyVkbRight = false, anyVkbToggleLayer = false;
                    bool anyAPressed = false, anyAReleased = false, anyBPressed = false, anyBReleased = false;
                    bool anyXPressed = false, anyXReleased = false, anyYPressed = false;
                    bool anyStartPressed = false, anyL3Pressed = false, anyUpPressed = false;
                    bool anyRBHeld = false;
                    bool anyReturnShortcut = false;

                    double totalMlx = 0, totalMly = 0, totalScrollY = 0;

                    var input = GetUnifiedControllerInput();
                    ushort btn = input.Buttons;
                    buttonTracker.Update(input.Source ?? XInputControllerHub.Read());
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    if (buttonTracker.TaskSwitcherShortcutJustPressed ||
                        Volatile.Read(ref _nativeTaskSwitcherActive) == 1)
                    {
                        if (isClicking)
                        {
                            SendMouse(0, 0, 0x0004);
                            isClicking = false;
                        }
                        Thread.Sleep(8);
                        continue;
                    }
                    bool Pressed(ushort m) => buttonTracker.AnyPressed(m);
                    bool Released(ushort m) => buttonTracker.ReleasedGlobally(m);

                    anyReturnShortcut = buttonTracker.ReturnShortcutJustPressed;
                    anyAPressed = Pressed(XI_A);
                    anyAReleased = Released(XI_A);
                    anyBPressed = Pressed(XI_B);
                    anyBReleased = Released(XI_B);
                    anyXPressed = Pressed(XI_X);
                    anyXReleased = Released(XI_X);
                    anyYPressed = Pressed(XI_Y);
                    anyStartPressed = Pressed(XI_START);
                    anyL3Pressed = Pressed(XI_L3);
                    anyUpPressed = Pressed(XI_R3);

                    if (vkbIsOpen)
                    {
                        const double DEAD = 0.45;
                        if ((btn & XI_DPAD_UP) != 0) anyVkbUp = true;
                        else if ((btn & XI_DPAD_DOWN) != 0) anyVkbDown = true;
                        else if ((btn & XI_DPAD_LEFT) != 0) anyVkbLeft = true;
                        else if ((btn & XI_DPAD_RIGHT) != 0) anyVkbRight = true;
                        else if (input.ThumbLY > DEAD) anyVkbUp = true;
                        else if (input.ThumbLY < -DEAD) anyVkbDown = true;
                        else if (input.ThumbLX < -DEAD) anyVkbLeft = true;
                        else if (input.ThumbLX > DEAD) anyVkbRight = true;
                        anyVkbToggleLayer = input.LeftTrigger;

                        bool curX = (btn & XI_X) != 0;
                        if (anyXPressed)
                        {
                            isHoldingX = true; xPressTime = DateTime.Now;
                            SendVirtualKey(0x08); lastBackspaceFired = DateTime.Now;
                        }
                        else if (curX && isHoldingX && (DateTime.Now - xPressTime).TotalMilliseconds > 450 && (DateTime.Now - lastBackspaceFired).TotalMilliseconds > 40)
                        {
                            SendVirtualKey(0x08); lastBackspaceFired = DateTime.Now;
                        }
                        else if (!curX && isHoldingX) isHoldingX = false;
                    }
                    else
                    {
                        anyRBHeld = (btn & XI_R1) != 0;
                        if (anyRBHeld)
                        {
                            if (Math.Abs(input.ThumbRY) > 0.15) totalScrollY = input.ThumbRY;
                        }
                        else
                        {
                            // Native Windows windows follow the same mouse convention as
                            // web apps and executable sessions: the left stick moves the cursor.
                            double configuredMouseDeadZone = GetActiveControlMouseDeadZone(0.15);
                            if (Math.Sqrt(input.ThumbLX * input.ThumbLX + input.ThumbLY * input.ThumbLY) > configuredMouseDeadZone)
                            {
                                totalMlx = input.ThumbLX;
                                totalMly = input.ThumbLY;
                            }
                        }
                    }

                    if (anyReturnShortcut)
                    {
                        if (RequestCloseDoorpiFileExplorerLaunch())
                            break;
                        ExitDesktopMode();
                        break;
                    }

                    if (vkbIsOpen)
                    {
                        void HandleHold(bool isDown, VkbHoldAction action)
                        {
                            bool wasDown = prevAnalogActive[action];
                            if (isDown && !wasDown) Dispatcher.Invoke(() => _desktopVkb?.BeginHold(action));
                            else if (!isDown && wasDown) Dispatcher.Invoke(() => _desktopVkb?.EndHold(action));
                            prevAnalogActive[action] = isDown;
                        }

                        HandleHold(anyVkbUp, VkbHoldAction.MoveUp);
                        HandleHold(anyVkbDown, VkbHoldAction.MoveDown);
                        HandleHold(anyVkbLeft, VkbHoldAction.MoveLeft);
                        HandleHold(anyVkbRight, VkbHoldAction.MoveRight);
                        HandleHold((btn & XI_L1) != 0, VkbHoldAction.CursorLeft);
                        HandleHold((btn & XI_R1) != 0, VkbHoldAction.CursorRight);
                        HandleHold(anyVkbToggleLayer, VkbHoldAction.ToggleLayer);

                        if (anyAPressed) Dispatcher.Invoke(() => _desktopVkb?.BeginHold(VkbHoldAction.Press));
                        if (anyAReleased) Dispatcher.Invoke(() => _desktopVkb?.EndHold(VkbHoldAction.Press));

                        if (anyBPressed)
                        {
                            Dispatcher.Invoke(() => { _desktopVkb?.Close(); _desktopVkb = null; });
                            ignoreNextBRelease = true;
                        }

                        if (anyYPressed) SendUnicodeString(" ");
                        if (anyStartPressed) SendVirtualKey(0x0D);
                        if (anyL3Pressed) Dispatcher.Invoke(() => _desktopVkb?.ToggleShift());
                        if (anyUpPressed) Dispatcher.Invoke(() => _desktopVkb?.TogglePosition());
                    }
                    else
                    {
                        if (anyRBHeld && Math.Abs(totalScrollY) > 0.15)
                        {
                            int scroll = (int)(totalScrollY * 3000 * dt);
                            if (scroll != 0) SendMouse(0, 0, 0x0800, (uint)scroll);
                        }

                        if (anyAPressed)
                        {
                            aWasOnTextField = IsCursorOnTextField(out textClick);
                            aDragOccurred = false;
                            isClicking = true;
                            clickAccumX = 0; clickAccumY = 0; dragBrokeThreshold = false;
                            SendMouse(0, 0, 0x0002);
                        }

                        if (!anyRBHeld)
                        {
                            double mag = Math.Sqrt(totalMlx * totalMlx + totalMly * totalMly);
                            if (mag > 1.0) { totalMlx /= mag; totalMly /= mag; }

                            if (totalMlx != 0 || totalMly != 0)
                            {
                                double baseSensitivity = CONTROLLER_NATIVE_MOUSE_BASE_SPEED *
                                                         CONTROLLER_MOUSE_SENSITIVITY_SCALE *
                                                         GetActiveControlMouseSensitivity();
                                TryShapeControllerPointerVector(totalMlx, totalMly, 0, out double curvedX, out double curvedY);
                                double moveX = curvedX * baseSensitivity * dt + remainderX;
                                double moveY = -curvedY * baseSensitivity * dt + remainderY;
                                int deltaX = (int)moveX; int deltaY = (int)moveY;
                                remainderX = moveX - deltaX; remainderY = moveY - deltaY;

                                if (deltaX != 0 || deltaY != 0)
                                {
                                    if (isClicking && !dragBrokeThreshold)
                                    {
                                        clickAccumX += deltaX; clickAccumY += deltaY;
                                        if (Math.Abs(clickAccumX) > 5 || Math.Abs(clickAccumY) > 5)
                                        {
                                            dragBrokeThreshold = true; aDragOccurred = true;
                                            SendMouse((int)clickAccumX, (int)clickAccumY, MOUSEEVENTF_MOVE | MOUSEEVENTF_MOVE_NOCOALESCE);
                                        }
                                    }
                                    else
                                    {
                                        if (isClicking) aDragOccurred = true;
                                        uint moveFlags = MOUSEEVENTF_MOVE;
                                        if (isClicking)
                                            moveFlags |= MOUSEEVENTF_MOVE_NOCOALESCE;
                                        SendMouse(deltaX, deltaY, moveFlags);
                                    }
                                }
                            }
                            else { remainderX = 0; remainderY = 0; }
                        }

                        if (anyAReleased)
                        {
                            isClicking = false;
                            SendMouse(0, 0, 0x0004);

                            if (aWasOnTextField && !aDragOccurred && IsCursorOnTextField(out _))
                            {
                                if (aDoubleClickPending && (DateTime.Now - lastAReleaseTime).TotalMilliseconds <= 300)
                                {
                                    aDoubleClickPending = false;
                                    Task.Run(async () => {
                                        await Task.Delay(100);
                                        SendMouse(0, 0, 0x0008);
                                        SendMouse(0, 0, 0x0010);
                                    });
                                }
                                else
                                {
                                    pendingTextClick = textClick;
                                    aDoubleClickPending = true;
                                    lastAReleaseTime = DateTime.Now;
                                }
                            }

                            aWasOnTextField = false; aDragOccurred = false;
                        }

                        if (ignoreNextBRelease)
                        {
                            // Consume both the press and release that closed the C# VKB.
                            // Releasing B must not leak into the desktop as an MB4 event.
                            if ((btn & XI_B) == 0)
                                ignoreNextBRelease = false;
                        }
                        else
                        {
                            if (anyBPressed) SendMouse(0, 0, 0x0080, 0x0001);
                            if (anyBReleased) SendMouse(0, 0, 0x0100, 0x0001);
                        }

                        if (anyXPressed) SendMouse(0, 0, 0x0008);
                        if (anyXReleased) SendMouse(0, 0, 0x0010);

                        if (anyYPressed) OpenMediaExeVkb(null);
                    }

                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Modo Desktop] Erro na leitura do controle: {ex.Message}");
                }

                Thread.Sleep(10);
            }

            if (isClicking) SendMouse(0, 0, 0x0004);
        }
        private void UpdateHoverStateInWebView()
        {

        }
        private void SendMouse(int dx, int dy, uint flags, uint data = 0)
        {
            TryRouteInputThroughElevatedBridgeIfNeeded();
            if (TrySendElevatedMouse(dx, dy, flags, data)) return;

            var input = new INPUT { type = INPUT_MOUSE };
            input.U.mi = new MOUSEINPUT { dx = dx, dy = dy, dwFlags = flags, mouseData = data };
            SendInputs(new[] { input });
        }

        private void SyncKey(bool pressed, bool released, ushort vk)
        {
            if (pressed)
            {
                TryRouteInputThroughElevatedBridgeIfNeeded();
                if (TrySendElevatedVirtualKey(vk)) return;

                var input = new INPUT { type = INPUT_KEYBOARD };
                input.U.ki = new KEYBDINPUT { wVk = vk };
                SendInputs(new[] { input });
            }
            else if (released)
            {
                TryRouteInputThroughElevatedBridgeIfNeeded();
                if (TrySendElevatedVirtualKey(vk)) return;

                var input = new INPUT { type = INPUT_KEYBOARD };
                input.U.ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP };
                SendInputs(new[] { input });
            }
        }

        private static int AxisToCursorDelta(short rawValue, int maxPixels, bool invert = false)
        {
            const int deadZone = 8000;
            int value = rawValue;
            if (Math.Abs(value) <= deadZone) return 0;

            double normalized = Math.Clamp(value / 32767.0, -1.0, 1.0);
            if (invert) normalized = -normalized;

            double magnitude = Math.Abs(normalized);
            double curved = Math.Sign(normalized) * magnitude * magnitude;
            return (int)Math.Round(curved * maxPixels);
        }

        private void SendVirtualKey(byte vk)
        {
            TryRouteInputThroughElevatedBridgeIfNeeded();
            if (TrySendElevatedVirtualKey(vk)) return;

            const uint KEYEVENTF_KEYUP = 0x0002;
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        private UserProfile LoadUserProfile()
        {
            if (!File.Exists(userFile)) return new UserProfile();
            try
            {
                var profile = JsonSerializer.Deserialize<UserProfile>(File.ReadAllText(userFile)) ?? new UserProfile();
                UnprotectUserProfile(profile);
                return profile;
            }
            catch { return new UserProfile(); }
        }

        private void SaveUserProfile(UserProfile profile)
        {
            if (string.IsNullOrWhiteSpace(profile.Id)) profile.Id = currentUserId;
            Doorpi.Storage.StateStorage.ExecuteTransaction(() =>
            {
                var users = LoadUserProfiles();
                int index = users.FindIndex(user => string.Equals(user.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
                if (index >= 0) users[index] = profile;
                else if (!string.IsNullOrWhiteSpace(profile.Name)) users.Add(profile);
                if (users.Count > 0) SaveUserProfiles(users);
                else WriteUserProfileFile(Path.Combine(dataFolder, "users", profile.Id, "user.json"), profile);
            });
            ScheduleProfileSync(profile.Id);
        }
        // ========================= INICIAR COM O WINDOWS =========================

        private const string AutoStartRegKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string AutoStartAppName = "Doorpi";

        // ========================= COMPORTAMENTO DE INICIALIZAÃ‡ÃƒO =========================

        // ========================= COMPORTAMENTO DE INICIALIZAÃ‡ÃƒO =========================

        private int GetBootMode()
        {
            if (LocalTestMode.Enabled) return 0;
            try
            {
                // 1. Verifica se estamos no Modo Console (Shell)
                using var winlogonKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon");
                if (BootConfiguration.IsDoorpiShell(winlogonKey?.GetValue("Shell") as string))
                {
                    return 2; // Modo Console Imersivo
                }

                // 2. Verifica se estamos no Modo PadrÃ£o (Run)
                using var runKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run");
                if (runKey?.GetValue("Doorpi") is string runVal && !string.IsNullOrWhiteSpace(runVal))
                {
                    return 1; // Iniciar com Windows (PadrÃ£o)
                }
            }
            catch (Exception ex) { Debug.WriteLine($"[BootMode] Erro ao ler registro: {ex.Message}"); }

            return 0; // Desativado
        }

        private readonly System.Threading.SemaphoreSlim bootModeChange = new(1, 1);
        private bool bootChangePending;
        private string? lastBootChangeMessage;
        private string? lastBootChangeResult;

        private async Task ApplyBootModeSelectionAsync(int mode, bool? automatic = null, bool hideWelcome = true)
        {
            if (LocalTestMode.Enabled || mode is < 0 or > 2) return;
            await bootModeChange.WaitAsync();
            int previous = GetBootMode();
            string? message = null;
            string? outcome = null;
            bool dialogInput = false;
            bootChangePending = true;
            lastBootChangeMessage = null;
            lastBootChangeResult = null;
            try
            {
                var options = BootWelcomeScreen.ReadOptions();
                bool enableAuto = mode == 2 && (automatic ?? options.Owned) && !options.External;
                bool hide = mode == 2 && hideWelcome;
                bool available = hide && await Task.Run(BootWelcomeScreen.CanHideWelcome);
                string welcome = available ? "hide" : !hide && options.Hide ? "restore" : "keep";
                if (!IsLoaded) return;
                SetBootMode(mode);
                if (GetBootMode() != mode) throw new InvalidOperationException("Falha ao configurar o shell.");
                if (welcome != "keep" || enableAuto != options.Owned)
                {
                    int result = await BootWelcomeScreen.ApplyAsync(enableAuto, welcome,
                        enableAuto && !options.Owned ? pid =>
                        {
                            dialogInput = true;
                            BeginNativeDialogInputShield("autoLogon");
                            ReleaseDoorpiTopmost();
                            StartDialogControllerMode(() =>
                            {
                                GetWindowProcessId(GetForegroundWindow(), out var foregroundPid);
                                return foregroundPid == pid;
                            });
                        } : null);
                    if (result != 0) throw new System.ComponentModel.Win32Exception(result);
                }
                outcome = previous == 2 && mode != 2 ? "restored" : hide && !available ? "partial" : "saved";
                message = previous == 2 && mode != 2 ? "Configurações de boot restauradas." :
                    hide && !available ? "Modo aplicado. Ocultação indisponível neste Windows." : "Configuração aplicada.";
            }
            catch (Exception ex)
            {
                if (GetBootMode() != previous) SetBootMode(previous);
                outcome = "failed";
                message = ex is System.ComponentModel.Win32Exception win && win.NativeErrorCode == 183
                    ? "Outra configuração de entrada foi encontrada. Verifique a conta no Windows."
                    : "Configuração não concluída. " + ex.Message;
                DoorpiBootDiagnostics.Log("boot-welcome-config-unavailable", ex.GetType().Name);
            }
            finally
            {
                try
                {
                    if (dialogInput)
                    {
                        StopDialogControllerMode();
                        EndNativeDialogInputShield("autoLogon");
                    }
                }
                finally
                {
                    bootChangePending = false;
                    lastBootChangeMessage = message;
                    lastBootChangeResult = outcome;
                    bootModeChange.Release();
                    if (IsLoaded) SendBootModeToUI(includeOptions: true);
                }
            }
        }

        private void SetBootMode(int mode)
        {
            if (LocalTestMode.Enabled) return;
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName
                                 ?? System.Reflection.Assembly.GetExecutingAssembly().Location;

                using var runKey = Registry.CurrentUser.CreateSubKey(AutoStartRegKey);
                // Chave responsÃ¡vel pelo som de InicializaÃ§Ã£o/Logon
                using var soundKey = Registry.CurrentUser.CreateSubKey(@"AppEvents\Schemes\Apps\.Default\SystemStart\.Current");

                // Limpa as chaves para evitar conflitos
                runKey?.DeleteValue("Doorpi", false);
                if (mode != 2) BootConfiguration.Restore();

                if (mode == 1) // Iniciar com Windows (PadrÃ£o)
                {
                    runKey?.SetValue("Doorpi", $"\"{exePath}\"");

                    // BootConfiguration.Restore also restores the previous startup sound.

                    Debug.WriteLine($"[BootMode] Ativado Modo PadrÃ£o");
                }
                else if (mode == 2) // Modo Console (Shell Imersivo)
                {
                    BootConfiguration.Enable(exePath);

                    // Muta o som de Boot do Windows (O Windows tentarÃ¡ tocar uma string vazia)
                    soundKey?.SetValue("", "");

                    Debug.WriteLine($"[BootMode] Ativado Modo Console");
                }
            }
            catch (Exception ex) { Debug.WriteLine($"[BootMode] Erro ao gravar registro: {ex.Message}"); }
        }

        private void EnsureExplorerIsRunningInBackstage()
        {
            // Se o explorer jÃ¡ estiver rodando, nÃ£o fazemos nada
            if (WindowsShellEnvironment.IsExplorerRunning())
            {
                DoorpiBootDiagnostics.Log("ensure-explorer-skip", "already-running");
                ReleaseDoorpiTopmost();
                return;
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    UseShellExecute = true
                });

                // Uma Ãºnica tentativa de foco apÃ³s o explorer inicializar
                _ = Task.Run(async () =>
                {
                    await Task.Delay(2500);
                    Dispatcher.Invoke(() =>
                    {
                        bool bootstrapStillActive =
                            _useNativeBootIntro &&
                            _nativeBootIntroWindow != null &&
                            Volatile.Read(ref _nativeBootIntroHandoffComplete) == 0;

                        if (!bootstrapStillActive &&
                            !_systemControllerActive && !_gameSessionActive &&
                            !_dialogModeActive && string.IsNullOrEmpty(_mediaExeCurrentUrl))
                        {
                            SetForegroundWindow(_mainWindowHandle);
                            Activate();
                            ReleaseDoorpiTopmost();
                        }
                    });
                });

                DoorpiBootDiagnostics.Log("ensure-explorer-started");
                Debug.WriteLine("[Boot] Explorer.exe iniciado em background com sucesso.");
            }
            catch (Exception ex)
            {
                ReleaseDoorpiTopmost();
                DoorpiBootDiagnostics.Log("ensure-explorer-error", ex.Message);
                Debug.WriteLine($"[Boot] Erro ao iniciar explorer: {ex.Message}");
            }
        }
        private void ReleaseDoorpiTopmost()
        {
            if (_startupFocusTimer != null && !StartupExternalSessionActive) return;
            try
            {
                if (this.Topmost) this.Topmost = false;
                if (_mainWindowHandle != IntPtr.Zero)
                {
                    SetWindowPos(_mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            }
            catch { }
        }
        private void SendBootModeToUI(bool includeOptions = false, string? message = null)
        {
            int mode = GetBootMode();
            object? options = null;
            if (includeOptions && !LocalTestMode.Enabled)
            {
                try
                {
                    var state = BootWelcomeScreen.ReadOptions();
                    options = new { owned = state.Owned, external = state.External, hide = state.Hide,
                        account = state.Account, configuredAccount = state.ConfiguredAccount };
                }
                catch (Exception ex) { message = "Falha ao consultar a configuração. " + ex.Message; }
            }
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "bootModeState", mode, options,
                        optionsIncluded = includeOptions, bootBusy = bootChangePending,
                        bootResult = includeOptions ? lastBootChangeResult : null,
                        message = message ?? lastBootChangeMessage })));
        }
        private string GetSteamGridApiKey() => LoadUserProfile().SteamGridApiKey;

        private const int SteamGridRequestTimeoutMs = 2500;
        private const int ArtworkDownloadTimeoutMs = 3500;
        // A escolha manual pode apontar para WebPs animados grandes (alguns heroes
        // do SteamGridDB passam de 40 MB). O timeout curto acima continua valendo
        // para preenchimento automático, mas não deve cancelar uma escolha explícita.
        private const int SelectedArtworkDownloadTimeoutMs = 120000;
        private const long MaxArtworkDownloadBytes = 100L * 1024L * 1024L;

        private async Task<string> SgdbGetStringAsync(string url, int timeoutMs = SteamGridRequestTimeoutMs)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var key = GetSteamGridApiKey();
            if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("SteamGridDB is not configured.");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);

            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMs));
            using var response = await httpClient.SendAsync(
                request,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
        }

        private bool NeedsSetup(List<UserProfile>? profiles = null)
            => (profiles ?? LoadUserProfiles()).All(u => string.IsNullOrWhiteSpace(u.Name));

        // ========================= ICON CACHE =========================

        private string GetCachedIcon(string exePath)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return "";
            try
            {
                var info = new FileInfo(exePath);
                string key = $"{exePath}|{info.LastWriteTimeUtc.Ticks}";
                string hash = Convert.ToHexString(
                    System.Security.Cryptography.MD5.HashData(
                        System.Text.Encoding.UTF8.GetBytes(key)))[..12];

                string iconPath = Path.Combine(iconCacheFolder, $"{hash}.b64");

                if (File.Exists(iconPath))
                    return File.ReadAllText(iconPath);

                string b64 = ExtractIcon(exePath);
                if (!string.IsNullOrEmpty(b64))
                    File.WriteAllText(iconPath, b64);

                return b64;
            }
            catch { return ""; }
        }

        private string GetCachedImageAsPngBase64(string imagePath)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath)) return "";
            try
            {
                var info = new FileInfo(imagePath);
                string key = $"img|{imagePath}|{info.LastWriteTimeUtc.Ticks}|{info.Length}";
                string hash = Convert.ToHexString(
                    System.Security.Cryptography.MD5.HashData(
                        System.Text.Encoding.UTF8.GetBytes(key)))[..12];

                string iconPath = Path.Combine(iconCacheFolder, $"{hash}.b64");

                if (File.Exists(iconPath))
                    return File.ReadAllText(iconPath);

                using var image = System.Drawing.Image.FromFile(imagePath);
                using var ms = new MemoryStream();
                image.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                string b64 = Convert.ToBase64String(ms.ToArray());
                if (!string.IsNullOrEmpty(b64))
                    File.WriteAllText(iconPath, b64);

                return b64;
            }
            catch { return ""; }
        }

        private static readonly List<(string Id, string Name, string SgdbQuery, string Url, string Type, bool MultiUser)> _nativeApps = new()
        {
            ("youtube",     "YouTube",      "YouTube (Website)",         "https://www.youtube.com/tv",   "webview", true ),
            ("netflix",     "Netflix",      "Netflix (Website)",         "https://www.netflix.com",      "browser", true ),
            ("twitch",      "Twitch",       "Twitch (Website)",          "https://www.twitch.tv",        "browser", false),
            ("kick",        "Kick",         "Kick (Website)",            "https://www.kick.com",         "browser", false),
            (DoorpiBrowserAppId, "Browser", "Google (Website)",          "https://www.google.com",       "browser", false),
            ("disneyplus",  "Disney +",      "Disney + (Website)",     "https://www.disneyplus.com",   "browser", true ),
            ("primevideo",  "Prime V\u00EDdeo",  "Prime Video (Website)",     "https://www.primevideo.com",   "browser", true ),
            ("appletv",     "Apple TV",    "Apple TV (Website)",   "https://tv.apple.com",         "browser", true ),
            ("max",         "Max",          "HBO Max (Website)",         "https://www.max.com",          "browser", true ),
            ("crunchyroll", "Crunchyroll",  "Crunchyroll (Website)",     "https://www.crunchyroll.com",  "browser", true ),
        };

        private string FindNativeAssetUrl(string appId, string assetName)
        {
            var nativeAssetsRoot = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot", "native-assets", appId);
            foreach (var ext in new[] { ".webp", ".png", ".jpg", ".jpeg", ".gif" })
            {
                var path = Path.Combine(nativeAssetsRoot, assetName + ext);
                if (File.Exists(path))
                    return $"https://app.local/native-assets/{appId}/{assetName}{ext}";
            }
            return "";
        }

        private MediaAppModel BuildNativeMediaApp(
            string id,
            string name,
            string assetQuery,
            string url,
            string type,
            bool multiUser,
            string targetUserId,
            MediaAppModel existingEntry)
        {
            string localGrid = FindNativeAssetUrl(id, "grid");
            string localHorizontal = FindNativeAssetUrl(id, "grid-horizontal");
            string localHero = FindNativeAssetUrl(id, "hero");
            string localLogo = FindNativeAssetUrl(id, "logo");
            string resolvedName = ResolveNativeMediaAppName(id, name, existingEntry.Name);

            return new MediaAppModel
            {
                Id = id,
                Name = resolvedName,
                Url = !string.IsNullOrWhiteSpace(existingEntry.Url) ? existingEntry.Url : url,
                Type = type,
                AssetQuery = !string.IsNullOrWhiteSpace(existingEntry.AssetQuery) ? existingEntry.AssetQuery : assetQuery,
                MultiUser = multiUser,
                OwnerUserId = targetUserId,
                ShareMode = existingEntry.ShareMode,
                SharedWithUserId = existingEntry.SharedWithUserId,
                SharedWithUserIds = existingEntry.SharedWithUserIds,
                SharedWithUserName = existingEntry.SharedWithUserName,
                SharedWithUserNames = existingEntry.SharedWithUserNames,
                DisableGamepadControl = existingEntry.DisableGamepadControl,
                MediaHistoryCategory = NormalizeMediaHistoryCategory(existingEntry.MediaHistoryCategory),
                GridImage = !string.IsNullOrEmpty(existingEntry.GridImage) ? existingEntry.GridImage : localGrid,
                GridHorizontalImage = !string.IsNullOrEmpty(existingEntry.GridHorizontalImage) ? existingEntry.GridHorizontalImage : localHorizontal,
                HeroImage = !string.IsNullOrEmpty(existingEntry.HeroImage) ? existingEntry.HeroImage : localHero,
                LogoImage = !string.IsNullOrEmpty(existingEntry.LogoImage) ? existingEntry.LogoImage : localLogo,
                GridStaticImage = existingEntry.GridStaticImage,
                GridHorizontalStaticImage = existingEntry.GridHorizontalStaticImage,
                HeroStaticImage = existingEntry.HeroStaticImage,
                LogoStaticImage = existingEntry.LogoStaticImage,
                LastPlayed = existingEntry.LastPlayed,
                DateAdded = existingEntry.DateAdded == DateTime.MinValue ? DateTime.Now : existingEntry.DateAdded
            };
        }

        private static string ResolveNativeMediaAppName(string id, string defaultName, string existingName)
        {
            if (string.IsNullOrWhiteSpace(existingName))
                return defaultName;

            // Corrige automaticamente apenas os valores antigos do Prime Video que
            // foram persistidos a partir do literal com encoding corrompido.
            string trimmedName = existingName.Trim();
            bool isBrokenPrimeVideoName = id.Equals("primevideo", StringComparison.OrdinalIgnoreCase)
                && trimmedName.StartsWith("Prime V", StringComparison.OrdinalIgnoreCase)
                && (trimmedName.Contains('\u00C3')
                    || trimmedName.Contains('\u00C2')
                    || trimmedName.Contains('\uFFFD'));

            return isBrokenPrimeVideoName ? defaultName : existingName;
        }


        // ========================= MEDIA APPS =========================

        // Adiciona todo o catálogo apenas na criação da conta. Nas sincronizações
        // seguintes, apps removidos pelo usuário permanecem removidos; somente o
        // YouTube é obrigatório porque não pode ser adicionado manualmente.
        private async Task SynchronizeNativeAppsAsync(
            string targetUserId,
            string targetMediaFile,
            bool addMissingApps,
            bool silent = false)
        {
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            long revision = Doorpi.Storage.StateStorage.GetRevision(targetMediaFile);
            var existing = LoadMediaAppsForUser(targetUserId);
            string previous = JsonSerializer.Serialize(existing);
            var existingById = existing.ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
            var apps = new List<MediaAppModel>();

            foreach (var app in _nativeApps)
            {
                var (id, name, query, url, type, multiUser) = app;
                bool alreadyExists = existingById.TryGetValue(id, out var prev);
                bool isRequiredYouTube = id.Equals("youtube", StringComparison.OrdinalIgnoreCase);
                if (!alreadyExists && !addMissingApps && !isRequiredYouTube)
                    continue;

                if (addMissingApps && targetUserId == currentUserId) PostProgress(id, "active");
                var existingEntry = alreadyExists ? prev! : new MediaAppModel();
                apps.Add(BuildNativeMediaApp(id, name, query, url, type, multiUser, targetUserId, existingEntry));

                if (addMissingApps && targetUserId == currentUserId) PostProgress(id, "done");
            }

            var nativeIds = _nativeApps.Select(a => a.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            apps.AddRange(existing.Where(a => !a.IsSharedFromOtherUser && !nativeIds.Contains(a.Id)));

            if (previous == JsonSerializer.Serialize(apps)) return;
            if (!addMissingApps && !IsCurrentSession(targetUserId, generation)) return;
            await Task.Run(() => SaveMediaAppsForSpecificUser(apps, targetUserId, targetMediaFile, revision)).ConfigureAwait(false);
            if (!silent && IsCurrentSession(targetUserId, generation))
                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (IsCurrentSession(targetUserId, generation)) SendMediaAppsToUI(LoadMediaApps());
                });
        }
        private void PostProgress(string appId, string state)
        {

            Dispatcher.BeginInvoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new { type = "nativeAppProgress", appId, state })));
        }

        private List<MediaAppModel> LoadMediaApps()
        {
            var users = LoadUserProfiles();
            var own = LoadMediaAppsForUser(currentUserId, users);
            var visible = new List<MediaAppModel>();

            foreach (var app in own)
            {
                if (string.IsNullOrWhiteSpace(app.OwnerUserId)) app.OwnerUserId = currentUserId;
                visible.Add(app);
            }

            foreach (var user in users.Where(u => !string.Equals(u.Id, currentUserId, StringComparison.OrdinalIgnoreCase)))
            {
                foreach (var app in LoadMediaAppsForUser(user.Id, users))
                {
                    if (string.IsNullOrWhiteSpace(app.OwnerUserId)) app.OwnerUserId = user.Id;
                    bool sharedToCurrent = app.ShareMode == "all" ||
                        (app.ShareMode == "user" && NormalizeSharedUserIds(app).Contains(currentUserId, StringComparer.OrdinalIgnoreCase));
                    if (!sharedToCurrent) continue;

                    var clone = CloneMediaApp(app);
                    clone.IsSharedFromOtherUser = true;
                    clone.SharedFromUserName = user.Name;
                    clone.OwnerUserId = string.IsNullOrWhiteSpace(clone.OwnerUserId) ? user.Id : clone.OwnerUserId;
                    var localSame = visible.FirstOrDefault(a =>
                        string.Equals(a.Id, clone.Id, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(a.Url, clone.Url, StringComparison.OrdinalIgnoreCase));
                    if (localSame != null)
                    {
                        localSame.IsSharedFromOtherUser = true;
                        localSame.SharedFromUserName = user.Name;
                        localSame.OwnerUserId = clone.OwnerUserId;
                        localSame.ShareMode = clone.ShareMode;
                        localSame.SharedWithUserId = clone.SharedWithUserId;
                        localSame.SharedWithUserName = clone.SharedWithUserName;
                        continue;
                    }
                    visible.Add(clone);
                }
            }

            return visible;
        }

        private List<MediaAppModel> LoadMediaAppsForUser(string userId, IReadOnlyList<UserProfile>? users = null)
        {
            string file = Path.Combine(dataFolder, "users", userId, "media.json");
            if (!File.Exists(file) && !File.Exists(file + ".bak"))
                return new List<MediaAppModel>();
            try
            {
                bool recoveredFromBackup = false;
                if (!TryDeserializeJsonFile(file, options: null, out List<MediaAppModel>? apps))
                {
                    recoveredFromBackup = TryDeserializeJsonFile(
                        file + ".bak",
                        options: null,
                        out apps);
                }
                if (apps == null) throw new InvalidDataException("Lista de aplicativos de mídia inválida.");
                foreach (var app in apps.Where(a => string.IsNullOrWhiteSpace(a.OwnerUserId)))
                    app.OwnerUserId = userId;
                foreach (var app in apps.Where(a => a.ShareMode == "user"))
                    ApplySharedUserNames(app, users ??= LoadUserProfiles());

                bool repairedExecutablePath = false;
                foreach (var app in apps.Where(a =>
                             string.Equals(a.Type, "exe", StringComparison.OrdinalIgnoreCase) &&
                             !string.IsNullOrWhiteSpace(a.Url) &&
                             Path.IsPathRooted(a.Url)))
                {
                    string resolved = ResolveCurrentVersionedExecutablePath(app.Url);
                    if (string.Equals(app.Url, resolved, StringComparison.OrdinalIgnoreCase) || !File.Exists(resolved))
                        continue;

                    app.Url = resolved;
                    repairedExecutablePath = true;
                }

                if (repairedExecutablePath || recoveredFromBackup)
                {
                    try { SafeWriteAllText(file, JsonSerializer.Serialize(apps, IndentedJsonOptions)); } catch { }
                }
                if (recoveredFromBackup)
                    DoorpiBootDiagnostics.Log("media-apps-recovered", $"path={file}");


                return apps;
            }
            catch (Exception ex) { throw new InvalidDataException("Não foi possível ler os aplicativos de mídia.", ex); }
        }
        private static void SafeWriteAllText(string path, string content)
        {
            for (int i = 0; i < 5; i++)
            {
                try
                {
                    DurableFileStore.WriteAllText(path, content, ShouldKeepRecoveryBackup(path));
                    return;
                }
                catch (IOException) { System.Threading.Thread.Sleep(50); }
            }
            DurableFileStore.WriteAllText(path, content, ShouldKeepRecoveryBackup(path));
        }

        private static bool ShouldKeepRecoveryBackup(string path)
        {
            string name = Path.GetFileName(path);
            return name.Equals("users.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("user.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("games.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("game-history.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("media-history.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("controls.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("folders.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("media.json", StringComparison.OrdinalIgnoreCase) ||
                   name.Equals("stores.json", StringComparison.OrdinalIgnoreCase);
        }

        private static string SafeReadAllText(string path)
        {
            for (int i = 0; i < 5; i++)
            {
                try { return File.ReadAllText(path); }
                catch (IOException) { System.Threading.Thread.Sleep(50); }
            }
            return File.ReadAllText(path);
        }

        private static bool TryDeserializeJsonFile<T>(
            string path,
            JsonSerializerOptions? options,
            out T? value)
        {
            value = default;
            if (!File.Exists(path)) return false;
            try
            {
                string json = SafeReadAllText(path);
                if (string.IsNullOrWhiteSpace(json) || json.IndexOf('\0') >= 0) return false;
                value = JsonSerializer.Deserialize<T>(json, options);
                return value != null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                DoorpiBootDiagnostics.Log("json-state-read-failed", $"path={path}; error={ex.Message}");
                value = default;
                return false;
            }
        }

        private static void SafeCopy(string source, string dest)
        {
            for (int i = 0; i < 5; i++)
            {
                try { File.Copy(source, dest, true); return; }
                catch (IOException) { System.Threading.Thread.Sleep(50); }
            }
            File.Copy(source, dest, true);
        }
        private void SaveMediaAppsForSpecificUser(List<MediaAppModel> apps, string targetUserId, string targetMediaFile, long? expectedRevision = null)
        {
            IReadOnlyList<UserProfile>? users = null;
            apps = apps
                .Where(a => !a.IsSharedFromOtherUser)
                .Select(a =>
                {
                    a.OwnerUserId = string.IsNullOrWhiteSpace(a.OwnerUserId) ? targetUserId : a.OwnerUserId;
                    if (a.ShareMode == "user") ApplySharedUserNames(a, users ??= LoadUserProfiles());
                    else
                    {
                        a.SharedWithUserId = "";
                        a.SharedWithUserIds = new List<string>();
                        a.SharedWithUserName = "";
                        a.SharedWithUserNames = new List<string>();
                    }
                    return a;
                })
                .ToList();

            string json = JsonSerializer.Serialize(apps, IndentedJsonOptions);
            if (expectedRevision is long revision)
                Doorpi.Storage.StateStorage.WriteBatchIfRevision(new Dictionary<string, string?> { [targetMediaFile] = json },
                    new Dictionary<string, long> { [targetMediaFile] = revision });
            else SafeWriteAllText(targetMediaFile, json);

        }

        private void SaveMediaApps(List<MediaAppModel> apps)
        {
            SaveMediaAppsForSpecificUser(apps, currentUserId, mediaFile);
        }

        private static MediaAppModel CloneMediaApp(MediaAppModel app)
        {
            var json = JsonSerializer.Serialize(app);
            return JsonSerializer.Deserialize<MediaAppModel>(json) ?? app;
        }
        private async Task InjectInstalledExtensionsAsync(CoreWebView2 cw)
        {
            try
            {
                var installed = LoadBrowserExtensions();
                var payload = installed.Select(e => new
                {
                    id = e.Id,
                    name = e.Name,
                    version = GetExtensionVersion(e)   // para o futuro update-checker
                }).ToArray();
                string json = System.Text.Json.JsonSerializer.Serialize(payload);
                await cw.ExecuteScriptAsync($"window.__doorpiSetInstalledExtensions?.({json})");
            }
            catch (Exception ex) { Debug.WriteLine($"[Extensions] inject: {ex.Message}"); }
        }

        private string GetExtensionVersion(BrowserExtensionModel ext)
        {
            try
            {
                string manifestPath = Path.Combine(ext.InstalledPath, "manifest.json");
                if (!File.Exists(manifestPath))
                {
                    var vFolder = Directory.GetDirectories(ext.InstalledPath)
                        .FirstOrDefault(d => File.Exists(Path.Combine(d, "manifest.json")));
                    if (vFolder != null) manifestPath = Path.Combine(vFolder, "manifest.json");
                }
                if (File.Exists(manifestPath))
                {
                    var node = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifestPath));
                    return node?["version"]?.ToString() ?? "";
                }
            }
            catch { }
            return "";
        }

        private static string GetExtensionDescription(BrowserExtensionModel ext)
        {
            try
            {
                string manifestPath = ResolveExtensionManifestPath(ext);
                if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath)) return "";

                var manifest = JsonNode.Parse(File.ReadAllText(manifestPath));
                string description = manifest?["description"]?.ToString() ?? "";
                if (!description.StartsWith("__MSG_", StringComparison.OrdinalIgnoreCase) || !description.EndsWith("__"))
                    return description;

                string messageKey = description.Substring(6, description.Length - 8);
                string localesDirectory = Path.Combine(Path.GetDirectoryName(manifestPath) ?? ext.InstalledPath, "_locales");
                if (!Directory.Exists(localesDirectory)) return "";

                string defaultLocale = manifest?["default_locale"]?.ToString() ?? "";
                var localeCandidates = new[] { "pt_BR", "pt", defaultLocale, "en", "en_US" }
                    .Where(locale => !string.IsNullOrWhiteSpace(locale))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

                foreach (string locale in localeCandidates)
                {
                    string messagesPath = Path.Combine(localesDirectory, locale, "messages.json");
                    if (!File.Exists(messagesPath)) continue;
                    var messages = JsonNode.Parse(File.ReadAllText(messagesPath));
                    string localized = messages?[messageKey]?["message"]?.ToString() ?? "";
                    if (!string.IsNullOrWhiteSpace(localized)) return localized;
                }
            }
            catch { }
            return "";
        }

        private static string GetExtensionIconDataUrl(BrowserExtensionModel ext)
        {
            try
            {
                string iconPath = ResolveExtensionIconPath(ext);
                if (string.IsNullOrWhiteSpace(iconPath) || !File.Exists(iconPath)) return "";
                var file = new FileInfo(iconPath);
                if (file.Length <= 0 || file.Length > 2 * 1024 * 1024) return "";

                string mimeType = Path.GetExtension(iconPath).ToLowerInvariant() switch
                {
                    ".svg" => "image/svg+xml",
                    ".jpg" or ".jpeg" => "image/jpeg",
                    ".webp" => "image/webp",
                    ".gif" => "image/gif",
                    ".ico" => "image/x-icon",
                    ".bmp" => "image/bmp",
                    _ => "image/png"
                };
                return $"data:{mimeType};base64,{Convert.ToBase64String(File.ReadAllBytes(iconPath))}";
            }
            catch { }
            return "";
        }
        private string extensionsFile => Path.Combine(dataFolder, "extensions", "extensions.json");

        private List<BrowserExtensionModel> LoadBrowserExtensions()
        {
            if (!File.Exists(extensionsFile)) return new List<BrowserExtensionModel>();
            try { return JsonSerializer.Deserialize<List<BrowserExtensionModel>>(File.ReadAllText(extensionsFile)) ?? new(); }
            catch { return new List<BrowserExtensionModel>(); }
        }

        private void SaveBrowserExtensions(List<BrowserExtensionModel> extensions)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(extensionsFile)!);
            File.WriteAllText(extensionsFile, JsonSerializer.Serialize(extensions, IndentedJsonOptions));
        }

        private static string ParseChromeExtensionId(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            var match = Regex.Match(input, @"[a-p]{32}", RegexOptions.IgnoreCase);
            return match.Success ? match.Value.ToLowerInvariant() : "";
        }
        private static string GetExtensionName(string extFolder)
        {
            try
            {
                string manifestPath = Path.Combine(extFolder, "manifest.json");
                if (!File.Exists(manifestPath))
                {
                    var versionFolder = Directory.GetDirectories(extFolder).FirstOrDefault(d => File.Exists(Path.Combine(d, "manifest.json")));
                    if (versionFolder != null) manifestPath = Path.Combine(versionFolder, "manifest.json");
                }

                if (File.Exists(manifestPath))
                {
                    var manifestNode = JsonNode.Parse(File.ReadAllText(manifestPath));
                    string name = manifestNode?["name"]?.ToString() ?? "";

                    // Resolve a tag de internacionalizaÃ§Ã£o do Chrome (ex: __MSG_appName__)
                    if (name.StartsWith("__MSG_") && name.EndsWith("__"))
                    {
                        string msgKey = name.Substring(6, name.Length - 8);
                        string localesDir = Path.Combine(Path.GetDirectoryName(manifestPath)!, "_locales");

                        if (Directory.Exists(localesDir))
                        {
                            string[] targetLangs = { "en", "en_US", "pt_BR", "pt" };
                            string? msgFile = null;

                            foreach (var lang in targetLangs)
                            {
                                string path = Path.Combine(localesDir, lang, "messages.json");
                                if (File.Exists(path)) { msgFile = path; break; }
                            }

                            if (msgFile == null)
                            {
                                var firstDir = Directory.GetDirectories(localesDir).FirstOrDefault();
                                if (firstDir != null) msgFile = Path.Combine(firstDir, "messages.json");
                            }

                            if (msgFile != null && File.Exists(msgFile))
                            {
                                var msgNode = JsonNode.Parse(File.ReadAllText(msgFile));
                                string localizedName = msgNode?[msgKey]?["message"]?.ToString() ?? "";
                                if (!string.IsNullOrWhiteSpace(localizedName)) return localizedName;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(name)) return name;
                }
            }
            catch { }

            // Se tudo falhar, devolve o nome da pasta em vez de quebrar
            return Path.GetFileName(extFolder);
        }
        private Task CheckAndSendExtensionUpdatesAsync()
        {
            var inventory = LoadBrowserExtensions().Select(ext => (ext.Id, GetExtensionVersion(ext))).ToArray();
            // extensionsList already includes updates. A second message clears an open list.
            return _extensionUpdates.CheckAsync(inventory, () => SendExtensionsToUI());
        }
        private void DeleteExtension(string id)
        {
            if (string.IsNullOrWhiteSpace(id)) return;

            var extensions = LoadBrowserExtensions();
            var ext = extensions.FirstOrDefault(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));

            if (ext != null)
            {
                // Remove do banco de dados (JSON)
                extensions.Remove(ext);
                SaveBrowserExtensions(extensions);

                // Tenta deletar os arquivos fÃ­sicos
                if (!string.IsNullOrEmpty(ext.InstalledPath) && Directory.Exists(ext.InstalledPath))
                {
                    try
                    {
                        // ForÃ§a o Garbage Collector a soltar possÃ­veis handles antes de deletar
                        GC.Collect();
                        GC.WaitForPendingFinalizers();

                        Directory.Delete(ext.InstalledPath, true);
                    }
                    catch (IOException ex)
                    {
                        // Ã‰ normal dar erro de IO se o WebView2 estiver rodando com a extensÃ£o ativa.
                        // Como jÃ¡ removemos do JSON, ela nÃ£o serÃ¡ carregada da prÃ³xima vez.
                        Debug.WriteLine($"[Extensions] Arquivo travado, serÃ¡ ignorado no prÃ³ximo boot. Erro: {ex.Message}");
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[Extensions] Erro ao deletar pasta fÃ­sica: {ex.Message}");
                    }
                }
            }
        }
        private async Task InstallChromeExtensionAsync(string sourceUrl)
        {
            string id = ParseChromeExtensionId(sourceUrl);
            if (string.IsNullOrWhiteSpace(id)) throw new InvalidOperationException("Link da Chrome Web Store invÃ¡lido.");

            string extRoot = Path.Combine(dataFolder, "extensions", id);
            string tempRoot = Path.Combine(Path.GetTempPath(), "doorpi-ext-" + id + "-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempRoot);

            try
            {
                // ForÃ§a a versÃ£o 999 para garantir compatibilidade futura e forÃ§a download do CRX
                string crxUrl = $"https://clients2.google.com/service/update2/crx?response=redirect&os=win&arch=x64&os_arch=x86_64&nacl_arch=x86-64&prod=chromecrx&prodchannel=&prodversion=999.0.0.0&acceptformat=crx2,crx3&x=id%3D{id}%26installsource%3Dondemand%26uc";

                using var req = new HttpRequestMessage(HttpMethod.Get, crxUrl);
                req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36");

                var response = await downloadClient.SendAsync(req);
                response.EnsureSuccessStatusCode();
                byte[] crxBytes = await response.Content.ReadAsByteArrayAsync();

                if (crxBytes.Length < 1024)
                    throw new InvalidOperationException("Arquivo baixado muito pequeno, verifique a URL da extensÃ£o.");

                // Busca o cabeÃ§alho do ZIP (PK\x03\x04)
                int zipOffset = FindZipOffset(crxBytes);
                if (zipOffset < 0)
                    throw new InvalidOperationException("NÃ£o foi possÃ­vel encontrar a estrutura ZIP dentro do arquivo CRX.");

                string zipPath = Path.Combine(tempRoot, id + ".zip");
                byte[] zipData = new byte[crxBytes.Length - zipOffset];
                Buffer.BlockCopy(crxBytes, zipOffset, zipData, 0, zipData.Length);
                await File.WriteAllBytesAsync(zipPath, zipData);

                // ExtraÃ§Ã£o
                ZipFile.ExtractToDirectory(zipPath, tempRoot, overwriteFiles: true);

                // Busca profunda pelo manifest.json (Ã s vezes fica em subpastas dependendo da extensÃ£o)
                var manifestFiles = Directory.EnumerateFiles(tempRoot, "manifest.json", SearchOption.AllDirectories).ToList();

                if (manifestFiles.Count == 0)
                {
                    string filesFound = string.Join(", ", Directory.GetFiles(tempRoot, "*", SearchOption.AllDirectories).Select(Path.GetFileName));
                    throw new InvalidOperationException($"ExtensÃ£o extraÃ­da, mas nenhum 'manifest.json' foi encontrado. Arquivos na pasta: {filesFound}");
                }

                string manifest = manifestFiles[0];
                string extensionFolder = Path.GetDirectoryName(manifest)!;

                // Instala
                if (Directory.Exists(extRoot)) Directory.Delete(extRoot, true);
                Directory.CreateDirectory(Path.GetDirectoryName(extRoot)!);
                Directory.Move(extensionFolder, extRoot);

                // Registrar
                string name = GetExtensionName(extRoot);
                if (string.IsNullOrWhiteSpace(name)) name = id;

                var extensions = LoadBrowserExtensions();
                extensions.RemoveAll(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
                extensions.Add(new BrowserExtensionModel { Id = id, Name = name, SourceUrl = sourceUrl, InstalledPath = extRoot, DateInstalled = DateTime.Now });
                SaveBrowserExtensions(extensions);
            }
            finally
            {
                try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
            }
        }

        private static int FindZipOffset(byte[] bytes)
        {
            for (int i = 0; i < bytes.Length - 3; i++)
            {
                if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x03 && bytes[i + 3] == 0x04)
                    return i;
            }
            return -1;
        }

        private void SendExtensionsToUI(string status = "", string message = "")
        {
            var extensions = LoadBrowserExtensions();
            var payload = extensions.Select(e => new {
                e.Id,
                Name = GetExtensionName(e.InstalledPath),
                Description = GetExtensionDescription(e),
                IconDataUrl = GetExtensionIconDataUrl(e),
                e.SourceUrl,
                e.InstalledPath,
                e.DateInstalled,
                Version = GetExtensionVersion(e)
            }).ToList();

            Dispatcher.Invoke(() => webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
            {
                type = "extensionsList",
                extensions = payload,
                updates = _latestUpdatesCache, // <--- ENVIA O CACHE JUNTO
                status,
                message
            })));
        }

        private string IntroDataFolder => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot", "intros");
        private void SendIntrosToUI()
        {
            Directory.CreateDirectory(IntroDataFolder);
            var intros = new List<object>();

            foreach (var manifest in Directory.GetFiles(IntroDataFolder, "manifest.json", SearchOption.AllDirectories))
            {
                var folderId = SafeIntroId(Path.GetFileName(Path.GetDirectoryName(manifest)) ?? "");
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                    var root = doc.RootElement;
                    var id = SafeIntroId(GetStr(root, "id", folderId));

                    intros.Add(new
                    {
                        id,
                        name = GetStr(root, "name", id),
                        version = GetStr(root, "version", ""),
                        author = GetStr(root, "author", ""),
                        manifest = $"{id}/manifest.json"
                    });
                }
                catch { }
            }

            Dispatcher.Invoke(() => webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
            {
                type = "introsList",
                activeId = IntroPreferences.Read().Id,
                intros
            })));
        }

        private void SetActiveIntro(string id)
        {
            var store = IntroPreferences;
            var choice = store.Read();
            store.Save(choice with { Id = string.IsNullOrWhiteSpace(id) ? "none" : id });
        }

        private void SendMediaAppsToUI(List<MediaAppModel> apps, Lazy<AppCacheModel?>? iconCatalog = null)
        {
            if (!_interactiveUserSessionStarted) return;
            if (apps.Count == 0) return;

            var featured = apps
                .Where(a => a.LastPlayed > DateTime.MinValue)
                .OrderByDescending(a => a.LastPlayed)
                .FirstOrDefault()
                ?? apps.OrderByDescending(a => a.DateAdded).FirstOrDefault();

            var sortedApps = new List<MediaAppModel>();

            if (featured != null)
            {
                sortedApps.Add(featured);
                var others = apps.Where(a => a.Id != featured.Id)
                    .OrderByDescending(a => a.LastPlayed > a.DateAdded ? a.LastPlayed : a.DateAdded)
                    .Take(11)
                    .ToList();

                sortedApps.AddRange(others);
            }

            iconCatalog ??= new Lazy<AppCacheModel?>(LoadAppCache);
            foreach (MediaAppModel app in sortedApps.Where(app => string.IsNullOrWhiteSpace(app.IconBase64)))
                app.IconBase64 = ResolveMediaIconBase64(app, iconCatalog);
            var payload = new { type = "nativeAppsLoaded", apps = sortedApps };
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(payload)));
        }


        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, System.Text.StringBuilder text, int count);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
        private void RestoreWindowFocusSilent()
        {
            Dispatcher.BeginInvoke(() =>
            {
                var hwnd = _mainWindowHandle != IntPtr.Zero
                    ? _mainWindowHandle
                    : new System.Windows.Interop.WindowInteropHelper(this).Handle;

                FocusExternalWindow(hwnd);
                Activate();
                webView?.Focus();
                Keyboard.Focus(webView);
            });
        }
        private CancellationTokenSource? _backgroundAppMonitorCts;
        private void MonitorBackgroundAppDeath()
        {
            _backgroundAppMonitorCts?.Cancel();
            _backgroundAppMonitorCts = new CancellationTokenSource();
            var token = _backgroundAppMonitorCts.Token;

            Task.Run(async () =>
            {
                try
                {
                    while (!token.IsCancellationRequested)
                    {
                        await Task.Delay(2000, token); // DÃ¡ uma olhadinha a cada 2 segundos

                        bool isYtActive = false;
                        Dispatcher.Invoke(() => isYtActive = _ytWebView != null && _ytWebView.Visibility == Visibility.Visible);

                        // Se o app nÃ£o estÃ¡ mais na memÃ³ria (foi finalizado de vez na bandeja)
                        if (!isYtActive && !IsMediaAppAlive())
                        {
                            Dispatcher.Invoke(() =>
                            {
                                bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();
                                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                                {
                                    type = "appProcessDied",
                                    hasPendingSession = shouldMuteDoorpiAudio,
                                    hasLiveExternalSession = shouldMuteDoorpiAudio,
                                    shouldMuteDoorpiAudio,
                                    hasBlockingSession = HasAnyBlockingExternalSession()
                                }));
                            });
                            break;
                        }
                    }
                }
                catch (TaskCanceledException) { }
            });
        }


        private bool IsMediaAppAlive()
        {
            foreach (var session in _executableAppSessions.Values.ToArray())
            {
                try
                {
                    if (session.Process != null && !session.Process.HasExited)
                        return true;
                }
                catch { }

                if (string.IsNullOrEmpty(session.Url)) continue;

                try
                {
                    // Busca APENAS pelo nome do processo. Se ele existir na memÃ³ria
                    // (mesmo sem janela, na bandeja do Windows), consideramos que estÃ¡ vivo!
                    string exeName = Path.GetFileNameWithoutExtension(session.Url);
                    if (!string.IsNullOrEmpty(exeName))
                    {
                        var processes = Process.GetProcessesByName(exeName);
                        if (processes.Length > 0)
                        {
                            return true;
                        }
                    }
                }
                catch { }
            }

            return false;
        }

        private void SendRuntimeSessionsToUI()
        {
            if (DeferHomeUiRefreshWhileGameplay()) return;
            try
            {
                var running = new List<object>();
                List<MediaAppModel>? mediaSnapshot = null;
                MediaAppModel? SessionMedia(string url) => (mediaSnapshot ??= LoadMediaApps()).FirstOrDefault(m =>
                    string.Equals(m.Url, url, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Id, url, StringComparison.OrdinalIgnoreCase));
                bool hasDoorpiParentActiveGame =
                    _gameSession is { Active: true } &&
                    string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase);

                if (_gameSession is { Active: true } && !string.IsNullOrWhiteSpace(_activeSessionGameId))
                {
                    bool hasConfirmedGameWindow = HasConfirmedGameWindow();
                    string gameStatus = _gameIsMinimized
                        ? "minimized"
                        : ((_gameIsRunningAndDoorpiHidden || hasConfirmedGameWindow) ? "running" : "launching");

                    running.Add(new
                    {
                        channel = "games",
                        id = _activeSessionGameId,
                        kind = "game",
                        status = gameStatus
                    });
                }

                foreach (var session in _executableAppSessions.Values.ToArray())
                {
                    var aliveProcess = FindAliveMediaExeProcess(session.Url, session.Process);
                    if (aliveProcess != null)
                        session.Process = aliveProcess;

                    if (aliveProcess == null || string.IsNullOrWhiteSpace(session.Url)) continue;

                    var media = SessionMedia(session.Url);
                    var emulator = FindConfiguredEmulatorByExecutablePath(session.Url);

                    running.Add(new
                    {
                        channel = "media",
                        id = media?.Id ?? "",
                        url = session.Url,
                        kind = "exe",
                        appType = emulator != null ? "emulator" : "exe",
                        status = session.DoorpiSuspended ? "minimized" : (session.MouseModeActive ? "active" : "running"),
                        name = emulator?.Name ?? media?.Name ?? Path.GetFileNameWithoutExtension(session.Url) ?? "Aplicativo",
                        heroImage = MediaHeroVisual(media),
                        gridImage = emulator?.GridImage ?? MediaGridVisual(media)
                    });
                }

                if (_webAppSession is { WebView: not null } && !string.IsNullOrWhiteSpace(_currentWebAppUrl))
                {
                    var media = SessionMedia(_currentWebAppUrl);
                    running.Add(new
                    {
                        channel = "media",
                        id = media?.Id ?? "",
                        url = _currentWebAppUrl,
                        kind = "web",
                        appType = string.IsNullOrWhiteSpace(media?.Type) ? "webview" : media!.Type,
                        status = _webAppWindow?.WindowState == WindowState.Minimized ? "minimized" : "running",
                        name = media?.Name ?? (_isGenericBrowserMode ? "Browser" : "Web App"),
                        heroImage = MediaHeroVisual(media),
                        gridImage = MediaGridVisual(media)
                    });
                }

                if (!hasDoorpiParentActiveGame &&
                    _isStoreLauncherSession &&
                    !string.IsNullOrWhiteSpace(_activeStoreId))
                {
                    running.Add(new
                    {
                        channel = "stores",
                        id = _activeStoreId,
                        url = _activeStoreId,
                        kind = "store",
                        status = _storePausedByDoorpi ? "minimized" : "running"
                    });
                }

                if (IsStoreInstallFlowActive() &&
                    !string.IsNullOrWhiteSpace(_pendingStoreInstallId))
                {
                    var (storeInstallHero, storeInstallGrid) = StoreInstallExecutionVisuals();
                    running.Add(new
                    {
                        channel = "stores",
                        id = _pendingStoreInstallId,
                        url = _pendingStoreInstallUrl,
                        kind = "storeInstall",
                        appType = "storeInstall",
                        status = "running",
                        name = StoreInstallExecutionName(),
                        heroImage = storeInstallHero,
                        gridImage = storeInstallGrid
                    });
                }

                var gpuUpdaterRuntime = BuildGpuUpdaterRuntimeSession();
                if (gpuUpdaterRuntime != null)
                    running.Add(gpuUpdaterRuntime);

                bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "runtimeSessionsChanged",
                    hasPendingSession = shouldMuteDoorpiAudio,
                    hasLiveExternalSession = shouldMuteDoorpiAudio,
                    shouldMuteDoorpiAudio,
                    hasBlockingSession = HasAnyBlockingExternalSession(),
                    running
                }));
            }
            catch { }
        }

        private async void CloseRunningItem(string id, string url, string channel, string appType)
        {
            if (string.Equals(channel, "games", StringComparison.OrdinalIgnoreCase))
            {
                if (!_gameSessionActive || string.IsNullOrWhiteSpace(_activeSessionGameId))
                    return;

                if (_profileCloseRequested || _finishingSaves) return;
                var closingSaveJob = _saveJob;
                closingSaveJob?.ObserveChildren(SnapshotParentProcessIds());
                if (closingSaveJob != null)
                {
                    _profileCloseRequested = true;
                    lock (_gameLaunchMonitorLock) _gameLaunchMonitorCts?.Cancel();
                    closingSaveJob.Seal(true);
                }
                bool hadStoreChildContext = _storeChildGameActive &&
                    string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase);
                string storeChildStoreId = hadStoreChildContext ? _storeChildGameStoreId : "";
                bool closedDirectlyFromDoorpi = !(hadStoreChildContext && _isStoreLauncherSession);

                if (hadStoreChildContext)
                {
                    if (closingSaveJob != null) await FinishProfileSaveSession();
                    if (IsGogStoreId(storeChildStoreId))
                        _gogBackInputPendingOnStoreResume = true;

                    ResumeExecutionLockWatch();
                    SendGameLaunchStatus("gameLaunchDone");
                    BeginStoreTransitionOverlay("returning");
                    CommitActiveSession();
                    ClearGameWindowSession();
                    _gameIsMinimized = false;
                    _gameIsRunningAndDoorpiHidden = false;

                    _storeChildGameActive = false;
                    _storeChildGameStoreId = "";
                    _storeChildGameId = "";

                    if (_isStoreLauncherSession)
                    {
                        _ = CloseStoreChildLayerAndResumeStoreAsync(storeChildStoreId);
                    }
                    else
                    {
                        EndStoreTransitionOverlay();
                        ClearExecutionLock();
                        RestoreMainUiControllerOwnership();
                        SendGameLaunchStatus("gameLaunchDone");
                    }

                    SendRuntimeSessionsToUI();
                    return;
                }

                string lockedGameProcessName = _lockedGameProcessName;
                string closingGameName = _activeSessionGameName ?? "";
                Process? pendingLaunchProcess = _pendingLaunchProcess;
                int pendingLaunchProcessId = 0;
                try { pendingLaunchProcessId = pendingLaunchProcess?.Id ?? 0; } catch { }
                int confirmedGameProcessId = 0;
                try
                {
                    if (_currentGameHwnd != IntPtr.Zero)
                    {
                        GetWindowProcessId(_currentGameHwnd, out uint pidRaw);
                        confirmedGameProcessId = (int)pidRaw;
                    }
                }
                catch { }

                if (closedDirectlyFromDoorpi)
                {
                    try
                    {
                        webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "gameCloseRequestedFromDoorpi",
                            gameName = closingGameName
                        }));
                    }
                    catch { }
                }

                if (closingSaveJob != null) await FinishProfileSaveSession();
                else
                _ = Task.Run(() =>
                {
                    var targetedProcessIds = new HashSet<int>();
                    bool killRequested = false;
                    try
                    {
                        if (confirmedGameProcessId > 0)
                        {
                            try
                            {
                                using var process = Process.GetProcessById(confirmedGameProcessId);
                                targetedProcessIds.Add(process.Id);
                                if (!SafeHasExited(process))
                                {
                                    process.Kill(entireProcessTree: true);
                                    killRequested = true;
                                }
                            }
                            catch { }
                        }

                        // Fallback somente por nome EXATO. Busca por substring poderia
                        // encerrar launchers ou aplicativos alheios com nomes parecidos.
                        if (!killRequested && !string.IsNullOrWhiteSpace(lockedGameProcessName))
                        {
                            foreach (var process in Process.GetProcessesByName(lockedGameProcessName))
                            {
                                try
                                {
                                    targetedProcessIds.Add(process.Id);
                                    if (!SafeHasExited(process))
                                    {
                                        process.Kill(entireProcessTree: true);
                                        killRequested = true;
                                    }
                                }
                                catch { }
                                finally { try { process.Dispose(); } catch { } }
                            }
                        }

                        if (!killRequested && pendingLaunchProcessId > 0)
                        {
                            try
                            {
                                using var process = Process.GetProcessById(pendingLaunchProcessId);
                                targetedProcessIds.Add(process.Id);
                                if (!SafeHasExited(process))
                                {
                                    process.Kill(entireProcessTree: true);
                                    killRequested = true;
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }

                    bool processExited = false;
                    var closeDeadline = DateTime.UtcNow.AddSeconds(12);
                    do
                    {
                        bool trackedProcessesAlive = false;
                        foreach (int processId in targetedProcessIds)
                        {
                            try
                            {
                                using var process = Process.GetProcessById(processId);
                                if (!SafeHasExited(process))
                                {
                                    trackedProcessesAlive = true;
                                    break;
                                }
                            }
                            catch { }
                        }

                        processExited = !trackedProcessesAlive;
                        if (processExited || DateTime.UtcNow >= closeDeadline) break;
                        Thread.Sleep(100);
                    }
                    while (true);

                    Dispatcher.BeginInvoke(() =>
                    {
                        try
                        {
                            webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                            {
                                type = "gameCloseCompletedFromDoorpi",
                                gameName = closingGameName,
                                processExited
                            }));
                        }
                        catch { }
                    });
                });

                CommitActiveSession();
                ClearGameWindowSession();

                // Sempre limpar contexto de store-child ao fechar jogo via Doorpi.
                _storeChildGameActive = false;
                _storeChildGameStoreId = "";
                _storeChildGameId = "";

                if (hadStoreChildContext && _isStoreLauncherSession)
                {
                    if (IsGogStoreId(storeChildStoreId))
                        _gogBackInputPendingOnStoreResume = true;
                    _storePausedByDoorpi = true;
                    ResumeStoreSession();
                }
                else
                {
                    // O comando veio da interface do Doorpi: o host já está visível.
                    // Limpa o estado da sessão sem reativar a janela nem mover o foco.
                    ClearExecutionLock();
                    ClearGameFocusFallbackPrompt();
                    RestoreMainUiControllerOwnership();
                    if (_systemControllerActive) StopSystemControllerMode();
                    SendGameLaunchStatus("gameLaunchDone");
                    ReleaseAllStuckKeys();
                }
                SendRuntimeSessionsToUI();
                return;
            }

            if (string.Equals(channel, "stores", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(appType, "store", StringComparison.OrdinalIgnoreCase))
            {
                CloseStoreSessionCompletely();
                return;
            }

            if (string.Equals(appType, "webview", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(appType, "browser", StringComparison.OrdinalIgnoreCase))
            {
                if (!string.IsNullOrWhiteSpace(url) &&
                    string.Equals(_currentWebAppUrl, url, StringComparison.OrdinalIgnoreCase))
                {
                    CloseYouTubeInline();
                    SendRuntimeSessionsToUI();
                }
                return;
            }

            if (!string.IsNullOrWhiteSpace(url))
            {
                var media = FindMediaAppByUrlOrId(url);
                string mediaUrl = ResolveMediaExecutableUrl(media, url);
                string executablePath = ResolveMediaExecutablePath(media, mediaUrl);
                var session = GetExecutableAppSession(mediaUrl) ?? GetExecutableAppSession(url);
                var process = FindAliveMediaExeProcess(mediaUrl, session?.Process);
                if (session != null || process != null || !string.IsNullOrWhiteSpace(executablePath))
                {
                    Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks,
                        DateTime.UtcNow.AddSeconds(3).Ticks);
                    try { session?.WatcherCts?.Cancel(); } catch { }

                    _ = Task.Run(() =>
                    {
                        try { KillMediaExeProcessTree(mediaUrl, process); } catch { }
                    });

                    if (session != null)
                        ClearExecutableAppSession(session);
                    else if (string.Equals(_mediaExeCurrentUrl, mediaUrl, StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(_mediaExeCurrentUrl, url, StringComparison.OrdinalIgnoreCase))
                    {
                        ClearExecutableAppSession();
                    }

                    ClearExecutionLock();
                    ForceFocus();
                    SendRuntimeSessionsToUI();
                }
            }
        }
        private long _focusRestoredAtTicks = 0;
        private long _ignoreGameForegroundRestoreUntilUtcTicks = 0;

        private bool IsShellTaskbarForeground()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                    return false;

                if (_mainWindowHandle != IntPtr.Zero &&
                    (foreground == _mainWindowHandle || IsChild(_mainWindowHandle, foreground)))
                {
                    return false;
                }

                string className = GetWindowClassName(foreground);
                return string.Equals(className, "Shell_TrayWnd", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(className, "Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase) ||
                       string.Equals(className, "NotifyIconOverflowWindow", StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private void ScheduleDoorpiRefocusIfTaskbarStealsFocus()
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    int[] delays = { 90, 240, 420 };
                    foreach (int delay in delays)
                    {
                        await Task.Delay(delay).ConfigureAwait(false);
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (IsShellTaskbarForeground())
                                FocusDoorpiMainWebView(onlyIfFocusLost: false);
                        });
                    }
                }
                catch { }
            });
        }

        private void RestoreMainUiControllerOwnership()
        {
            // A Home voltou a ser a superficie interativa. Nenhum controlador de
            // mouse de uma janela externa pode continuar consumindo o direcional.
            RequestMediaMouseInputAbort();
            StopMediaControllerMode();
            foreach (var session in _executableAppSessions.Values)
                ReleaseExecutableForegroundOwnership(session);
            StopGameLaunchStoreMouseMode();
            _launcherMouseActive = false;
            _storeMouseModeActive = false;
            _storeMouseInputTemporarilyDisabled = false;
            _mainUiGamepadSuspendedForGame = false;
            _mainUiOwnsDirectionalNavigation = true;
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks, 0);
            Interlocked.Exchange(ref _focusRestoredAtTicks, DateTime.UtcNow.Ticks);
            if (Dispatcher.CheckAccess())
                CloseGenericBrowserDownloadsPopup();
            else
                _ = Dispatcher.BeginInvoke(CloseGenericBrowserDownloadsPopup);
        }

        public void ForceFocus(bool focusCarousel = false, bool gameProcessClosed = false)
        {
            // Closing a running game from Doorpi must preserve the current UI focus.
            // A game that exits externally returns from another foreground window and
            // should enter the carousel once the Doorpi window is active again.
            bool focusCarouselOnReturn = focusCarousel || !IsForegroundDoorpi();
            ResumeGameplayBackgroundMode();
            // Se o jogo foi minimizado pelo usuÃ¡rio (Xbox button) e ainda estÃ¡ vivo,
            // preserva a sessÃ£o â€” fechar um webapp nÃ£o deve destruir o contexto do jogo.
            bool hasLockedGameProcess = !string.IsNullOrWhiteSpace(_lockedGameProcessName);
            // The monitor only sets gameProcessClosed after it has confirmed that
            // the locked game process disappeared. A stale HWND can briefly remain
            // valid after process exit, but must not keep the session alive: the
            // next WPF activation would otherwise reopen the execution lock later.
            bool preserveGameSession = !gameProcessClosed &&
                !string.IsNullOrEmpty(_activeSessionGameId) && (
                IsLockedGameProcessAlive() ||
                (!hasLockedGameProcess && IsPendingLaunchProcessAlive()) ||
                IsLastVisibleWindowStillValid()
            );
            bool closeDirectRiotClient = !preserveGameSession && IsActiveDirectRiotGameSession();

            if (!preserveGameSession)
            {
                CommitActiveSession();
                ClearGameWindowSession();
                if (closeDirectRiotClient)
                    _ = Task.Run(KillRiotClientProcesses);
            }
            else
            {
                // Jogo minimizado e vivo: sÃ³ sinaliza que o Doorpi estÃ¡ visÃ­vel
                _gameIsRunningAndDoorpiHidden = false;
                // _gameIsMinimized, _currentGameHwnd, _gameSessionActive, 
                // _activeSessionGameId e _lockedGameProcessName ficam intactos
            }

            ClearExecutionLock();
            ClearGameFocusFallbackPrompt();
            RestoreMainUiControllerOwnership();
            if (_systemControllerActive) StopSystemControllerMode();

            SendGameLaunchStatus("gameLaunchDone");
            ReleaseAllStuckKeys();

            bool hasBlockingSession = HasAnyBlockingExternalSession();
            bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();

            Dispatcher.BeginInvoke(() =>
            {
                var hwnd = _mainWindowHandle != IntPtr.Zero
                    ? _mainWindowHandle
                    : new System.Windows.Interop.WindowInteropHelper(this).Handle;

                if (WindowState != WindowState.Maximized) WindowState = WindowState.Maximized;
                ReleaseDoorpiTopmost();

                this.Show();
                if (!IsForegroundDoorpi())
                {
                    SetForegroundWindow(hwnd);
                    Activate();
                }

                EnsureCursorVisible();
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                SetCursorPos(0, 0);

                webView?.Focus();
                Keyboard.Focus(webView);

                webView?.CoreWebView2?.PostWebMessageAsString(
                    JsonSerializer.Serialize(new
                    {
                        type = "windowFocused",
                        focusCarousel = focusCarouselOnReturn,
                        appAlive = shouldMuteDoorpiAudio,
                        hasBlockingSession,
                        hasLiveExternalSession = shouldMuteDoorpiAudio,
                        shouldMuteDoorpiAudio
                    }));
                SendRuntimeSessionsToUI();
                if (gameProcessClosed)
                {
                    webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"gameProcessClosed\"}");
                }
                DiscordRpcManager.Instance.UpdateState("menu");
            });
        }
        private void FocusDoorpiKeepSession(bool forceAboveHungGame = false)
        {
            ResumeGameplayBackgroundMode();
            RestoreMainUiControllerOwnership();

            SendGameLaunchStatus("gameLaunchDone");
            ReleaseAllStuckKeys();

            Dispatcher.BeginInvoke(() =>
            {
                var hwnd = _mainWindowHandle != IntPtr.Zero
                    ? _mainWindowHandle
                    : new System.Windows.Interop.WindowInteropHelper(this).Handle;

                if (WindowState != WindowState.Maximized) WindowState = WindowState.Maximized;
                if (forceAboveHungGame)
                {
                    this.Topmost = true;
                    SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0,
                        SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
                else
                {
                    ReleaseDoorpiTopmost();
                }

                this.Show();
                if (!IsForegroundDoorpi())
                {
                    SetForegroundWindow(hwnd);
                    Activate();
                }

                EnsureCursorVisible();
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                _lastKnownCursorPos = new POINT { X = 0, Y = 0 };
                SetCursorPos(0, 0);

                webView?.Focus();
                Keyboard.Focus(webView);

                bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();
                webView?.CoreWebView2?.PostWebMessageAsString(
                    JsonSerializer.Serialize(new
                    {
                        type = "windowFocused",
                        focusCarousel = true,
                        appAlive = shouldMuteDoorpiAudio,
                        hasBlockingSession = false,
                        hasLiveExternalSession = shouldMuteDoorpiAudio,
                        shouldMuteDoorpiAudio
                    }));
                try { webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"officialReturnToDoorpi\"}"); } catch { }
                SendRuntimeSessionsToUI();
                DiscordRpcManager.Instance.UpdateState("menu");
                ScheduleDoorpiRefocusIfTaskbarStealsFocus();

                if (forceAboveHungGame)
                {
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(1000).ConfigureAwait(false);
                        await Dispatcher.InvokeAsync(ReleaseDoorpiTopmost);
                    });
                }

            });
        }

        private void MinimizeCurrentGameAndRestoreDoorpi()
        {
            if (!CanMinimizeCurrentGameSession())
                return;

            ResumeGameplayBackgroundMode();

            Debug.WriteLine("\n=======================================================");
            Debug.WriteLine("[DEBUG MINIMIZE] INICIANDO MINIMIZAÃ‡ÃƒO DA SESSÃƒO");

            Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks, DateTime.UtcNow.AddSeconds(2).Ticks);
            Interlocked.Exchange(ref _ignoreGameForegroundRestoreUntilUtcTicks, DateTime.UtcNow.AddSeconds(2).Ticks);
            _gameIsMinimized = true;
            _gameIsRunningAndDoorpiHidden = false;
            MarkStorePausedBecauseChildGameReturnedToDoorpi();
            _mainUiGamepadSuspendedForGame = false;
            _launcherMouseActive = false;
            SuspendExecutionLockWatch();
            SendGameLaunchStatus("gameLaunchDone");
            try { webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"officialReturnToDoorpi\"}"); } catch { }
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks, 0);
            SendRuntimeSessionsToUI();

            // Minimiza a janela da sessÃ£o atual: jogo real, launcher conhecido, ou pending-process.
            IntPtr targetHwnd = _currentGameHwnd;
            if (targetHwnd == IntPtr.Zero &&
                _currentLauncherHwnd != IntPtr.Zero &&
                (IsWindowVisible(_currentLauncherHwnd) || IsIconic(_currentLauncherHwnd)))
            {
                targetHwnd = _currentLauncherHwnd;
            }

            if (targetHwnd == IntPtr.Zero && IsPendingLaunchProcessAlive() && _pendingLaunchProcess != null)
            {
                try
                {
                    targetHwnd = FindAnyWindowForProcess(_pendingLaunchProcess.Id);
                    if (targetHwnd == IntPtr.Zero) targetHwnd = _pendingLaunchProcess.MainWindowHandle;
                }
                catch { }
            }

            if (targetHwnd != IntPtr.Zero)
            {
                // PostMessage SC_MINIMIZE Ã© mais confiÃ¡vel para DX9/DX11 fullscreen exclusivo;
                // ShowWindowAsync tambem e enviado sempre: PostMessage pode retornar true
                // mesmo quando uma janela travada nunca processara o WM_SYSCOMMAND.
                PostMessage(targetHwnd, WM_SYSCOMMAND, new IntPtr(SC_MINIMIZE), IntPtr.Zero);
                ShowWindowAsync(targetHwnd, 6);

                _lastVisibleWindowBeforeMinimize = targetHwnd;
            }

            bool targetWasHung = targetHwnd != IntPtr.Zero && IsWindowMarkedNotResponding(targetHwnd);

            DiscordRpcManager.Instance.UpdateState("menu");


            Task.Run(async () =>
            {
                await Task.Delay(500);
                Dispatcher.Invoke(() => FocusDoorpiKeepSession(targetWasHung));
            });

            Debug.WriteLine("=======================================================\n");
        }


        private void WatchAndRefocus(Process process)
        {
            if (process == null) return;
            Task.Run(() =>
            {
                try { process.WaitForExit(); } catch { }
                ForceFocus();
            });
        }

        private sealed class GameLaunchMonitorContext
        {
            public required GameModel Game { get; init; }
            public required HashSet<int> BaselineProcessIds { get; init; }
            public Process? LaunchedProcess { get; init; }
            public int LaunchedProcessId { get; init; }
            public string DirectExePath { get; init; } = "";
            public string[] NameTokens { get; init; } = Array.Empty<string>();
            public DateTime StartedUtc { get; init; } = DateTime.UtcNow;
            public HashSet<int> SeenCandidatePids { get; } = new();
        }

        private sealed class GameWindowCandidate
        {
            public IntPtr Hwnd { get; init; }
            public int ProcessId { get; init; }
            public int Score { get; init; }
            public string ProcessName { get; init; } = "";
        }

        private static readonly HashSet<string> _knownLauncherProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "epicgameslauncher", "epicwebhelper",
            "epicgameslauncherupdate", "epicgameslaunchermigrate", "epicgameslaunchersetup", "galaxyclient",
            "goggalaxy", "riot client", "riotclientservices", "riotclientux", "riotclientuxrender",
            "leagueclient", "leagueclientux", "leagueclientuxrender",
            "rockstarservice", "rockstarlauncher",
            "redprelauncher", "2klauncher", "t2gp", "gameoverlayui",
            "xbox", "xboxapp", "xboxpcapp", "gamingapp", "gamingservices",
            "gamingservicesnet", "gamingoverlay", "gamebar", "gamebarftserver",
            "winstore.app", "storeexperiencehost", "storepurchaseapp", "windowsstore"
        };

        private static readonly string[] _gameWindowIgnoredNameFragments =
        {
            "launcher", "bootstrapper", "updater", "installer", "setup",
            "patcher", "overlay", "webhelper", "store", "loja", "shop"
        };

        private static bool HasIgnoredGameWindowNameFragment(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            return _gameWindowIgnoredNameFragments.Any(fragment =>
                value.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }

        private static readonly HashSet<string> _shellProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "explorer", "shellexperiencehost", "startmenuexperiencehost", "searchhost",
            "searchapp", "taskmgr", "applicationframehost", "textinputhost"
        };

        private static readonly HashSet<string> _steamClientProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "steam", "steamwebhelper", "gameoverlayui"
        };

        private static bool IsSteamClientProcessName(string processName)
            => !string.IsNullOrWhiteSpace(processName) &&
               _steamClientProcessNames.Contains(processName);

        private bool ShouldIgnoreSteamAccountSelectionWindow(Process process)
            => _steamAccountSelectionWindowGuardActive &&
               IsSteamClientProcessName(SafeProcessName(process));

        private void CloseVisibleSteamWindowsAfterGameLaunch(IntPtr gameHwnd = default)
        {
            try
            {
                foreach (var hwnd in EnumerateTopLevelWindows())
                {
                    if (hwnd == IntPtr.Zero ||
                        hwnd == _mainWindowHandle ||
                        hwnd == gameHwnd ||
                        !IsWindow(hwnd) ||
                        !IsWindowVisible(hwnd))
                    {
                        continue;
                    }

                    GetWindowProcessId(hwnd, out uint pidRaw);
                    if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                        continue;

                    using var process = Process.GetProcessById((int)pidRaw);
                    string processName = SafeProcessName(process);
                    if (!string.Equals(processName, "steam", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(processName, "steamwebhelper", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Steam] Falha ao fechar janelas visiveis apos launch: " + ex.Message);
            }
        }

        private bool ShouldAlwaysIgnoreGameWindowProcess(Process process)
        {
            try
            {
                var processName = SafeProcessName(process);
                if (string.IsNullOrWhiteSpace(processName))
                    return true;

                if (_shellProcessNames.Contains(processName))
                    return true;

                if (_knownLauncherProcessNames.Contains(processName))
                    return true;

                var processPath = SafeProcessPath(process);
                var exeName = Path.GetFileNameWithoutExtension(processPath);
                var haystack = $"{processName} {exeName}".ToLowerInvariant();
                if (HasIgnoredGameWindowNameFragment(haystack))
                    return true;

                return false;
            }
            catch { return true; }
        }

        private Process? FindSteamClientProcess(string steamExe)
        {
            if (!string.IsNullOrWhiteSpace(steamExe))
            {
                try
                {
                    var running = FindRunningProcessForExe(steamExe);
                    if (running != null)
                        return running;
                }
                catch { }
            }

            try
            {
                return Process.GetProcessesByName("steam").FirstOrDefault();
            }
            catch { return null; }
        }

        private HashSet<int> SnapshotProcessIds()
        {
            try { return Process.GetProcesses().Select(p => p.Id).ToHashSet(); }
            catch { return new HashSet<int>(); }
        }
        private HashSet<IntPtr> SnapshotVisibleWindows()
        {
            var set = new HashSet<IntPtr>();
            EnumWindows((hWnd, _) =>
            {
                if (IsWindowVisible(hWnd)) set.Add(hWnd);
                return true;
            }, IntPtr.Zero);
            return set;
        }
        private List<GameWindowCandidate> FindGameplayWindowCandidates(HashSet<IntPtr> snapshot, GameLaunchMonitorContext context)
        {
            var result = new List<GameWindowCandidate>();
            var shell = GetShellWindow();

            EnumWindows((hWnd, _) =>
            {
                if (hWnd == _mainWindowHandle || hWnd == shell) return true;
                if (snapshot.Contains(hWnd)) return true;
                if (!IsPotentialGameWindow(hWnd)) return true;

                try
                {
                    GetWindowProcessId(hWnd, out uint pid);
                    using var proc = Process.GetProcessById((int)pid);
                    var processName = SafeProcessName(proc);
                    if (_knownLauncherProcessNames.Contains(processName) || processName.Contains("launcher",StringComparison.OrdinalIgnoreCase))
                    {
                        _saveJob?.ObserveLauncherWindow((int)pid);
                        return true;
                    }
                    int score = ScoreGameWindowCandidate(context, proc, hWnd);
                    if (score < 80) return true;

                    context.SeenCandidatePids.Add((int)pid);
                    result.Add(new GameWindowCandidate
                    {
                        Hwnd = hWnd,
                        ProcessId = (int)pid,
                        ProcessName = SafeProcessName(proc),
                        Score = score
                    });
                }
                catch { }

                return true;
            }, IntPtr.Zero);

            return result
                .OrderByDescending(candidate => candidate.Score)
                .ToList();
        }

        private List<IntPtr> FindGameplayWindows(HashSet<IntPtr> snapshot, GameLaunchMonitorContext context)
            => FindGameplayWindowCandidates(snapshot, context)
                .Select(candidate => candidate.Hwnd)
                .ToList();

        private GameWindowCandidate? TryScoreGameWindowCandidate(GameLaunchMonitorContext context, IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd))
                return null;

            try
            {
                GetWindowProcessId(hWnd, out uint pidRaw);
                var pid = (int)pidRaw;
                if (pid <= 0 || pid == Environment.ProcessId)
                    return null;

                var process = Process.GetProcessById(pid);
                var score = ScoreGameWindowCandidate(context, process, hWnd);
                if (score <= 0)
                    return null;

                return new GameWindowCandidate
                {
                    Hwnd = hWnd,
                    ProcessId = pid,
                    ProcessName = SafeProcessName(process),
                    Score = score
                };
            }
            catch { return null; }
        }

        private bool ShouldPromoteGameWindowCandidate(GameWindowCandidate candidate, GameWindowCandidate? current)
        {
            if (candidate.Hwnd == IntPtr.Zero)
                return false;

            if (current == null ||
                current.Hwnd == IntPtr.Zero ||
                !IsWindow(current.Hwnd) ||
                !IsWindowVisible(current.Hwnd) ||
                IsIconic(current.Hwnd))
            {
                return true;
            }

            if (candidate.Hwnd == current.Hwnd)
                return false;

            return candidate.Score >= 120 && candidate.Score >= current.Score + 25;
        }

        private void AdoptGameWindowCandidate(GameWindowCandidate candidate, GameModel game)
        {
            if (_saveJob is { } watcher && _saveGameKey == SaveKey(game))
            {
                GetWindowProcessId(candidate.Hwnd, out uint owner);
                if (owner == candidate.ProcessId)
                {
                    watcher.ConfirmGameplay(candidate.ProcessId);
                    DoorpiBootDiagnostics.Log("save-game-window",candidate.ProcessName + " " + watcher.DescribeSession());
                }
            }
            _currentGameHwnd = candidate.Hwnd;
            _lockedGameProcessName = candidate.ProcessName;
            _currentLauncherHwnd = IntPtr.Zero;
            _pendingLaunchProcess = null;
            _lastVisibleWindowBeforeMinimize = candidate.Hwnd;

            if (string.Equals(StorePolicyKeyForGame(game), "Steam", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(_storeChildGameStoreId, "Steam", StringComparison.OrdinalIgnoreCase))
            {
                CloseVisibleSteamWindowsAfterGameLaunch(candidate.Hwnd);
            }

            StopGameLaunchStoreMouseMode();
            DelayGameMinimizeAvailability();
            StopSteamAccountSelectionControlsForGame();

            if (_storeChildGameActive &&
                string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase))
            {
                ClearStorePendingChildWindows();
                _storeMinimizeState = StoreMinimizeState.StoreChildGameValid;
                _storeAttachedProcessIds.Add(candidate.ProcessId);
                _storeAttachedWindowHandles.Add(candidate.Hwnd);
                CaptureStoreAttachedSessionArtifacts();
            }
        }

        private bool IsPotentialGameWindow(IntPtr hWnd)
        {
            if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;
            if (hWnd == _mainWindowHandle) return false;
            if (hWnd == GetShellWindow()) return false;
            if (!GetWindowRect(hWnd, out RECT r)) return false;

            int w = r.Width;
            int h = r.Height;
            if (w <= 0 || h <= 0) return false;

            return w >= 160 && h >= 120;
        }

        private bool IsGameplayWindow(IntPtr hWnd)
        {
            if (!IsPotentialGameWindow(hWnd)) return false;
            if (!GetWindowRect(hWnd, out RECT r)) return false;

            int w = r.Width;
            int h = r.Height;
            int screenW = (int)System.Windows.SystemParameters.PrimaryScreenWidth;
            int screenH = (int)System.Windows.SystemParameters.PrimaryScreenHeight;

            double coverage = (double)(w * h) / (double)(screenW * screenH);
            return coverage >= 0.80;
        }

        private void StartGameLaunchMonitor(
            GameModel game,
            Process? launched,
            HashSet<int> baselineProcessIds,
            HashSet<IntPtr> baselineWindowHandles)
        {
            CancellationTokenSource cts;
            lock (_gameLaunchMonitorLock)
            {
                _gameLaunchMonitorCts?.Cancel();
                _gameLaunchMonitorCts?.Dispose();
                _gameLaunchMonitorCts = new CancellationTokenSource();
                cts = _gameLaunchMonitorCts;
            }

            _gameIsRunningAndDoorpiHidden = false;
            _gameSessionActive = true;
            _gameIsMinimized = false;
            _currentGameHwnd = IntPtr.Zero;
            _currentLauncherHwnd = IntPtr.Zero;
            _lockedGameProcessName = "";  // ? NOVO: limpa sessÃ£o anterior

            SendRuntimeSessionsToUI();

            _ = Task.Run(() => MonitorGameLaunchAsync(
                game,
                baselineWindowHandles,
                baselineProcessIds,
                launched,
                cts.Token));
        }
        private void TryFocusAndMaximizeNewWindow(HashSet<IntPtr> snapshot, HashSet<IntPtr> alreadyProcessed)
        {
            var shell = GetShellWindow();
            int screenW = (int)SystemParameters.PrimaryScreenWidth;
            int screenH = (int)SystemParameters.PrimaryScreenHeight;

            EnumWindows((hWnd, _) =>
            {
                if (hWnd == _mainWindowHandle || hWnd == shell) return true;
                if (snapshot.Contains(hWnd) || alreadyProcessed.Contains(hWnd)) return true;
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;

                // Ignora janelinhas minÃºsculas de background
                if (!GetWindowRect(hWnd, out RECT r) || r.Width < 300 || r.Height < 300) return true;

                // 1. TRAVA GLOBAL DE LAUNCHER
                try
                {
                    GetWindowProcessId(hWnd, out uint pid);
                    using var proc = Process.GetProcessById((int)pid);
                    string procName = SafeProcessName(proc);
                    if (_knownLauncherProcessNames.Contains(procName) ||
                        HasIgnoredGameWindowNameFragment(procName) ||
                        procName.Contains("Splash", StringComparison.OrdinalIgnoreCase))
                    {
                        if (_knownLauncherProcessNames.Contains(procName) || procName.Contains("Launcher",StringComparison.OrdinalIgnoreCase))
                            _saveJob?.ObserveLauncherWindow((int)pid);
                        alreadyProcessed.Add(hWnd);
                        _currentLauncherHwnd = hWnd;
                        return true;
                    }
                }
                catch { }

                // 2. VERIFICA COBERTURA DA TELA (Hands Off para jogos jÃ¡ grandes/fullscreen)
                double coverage = (double)(r.Width * r.Height) / (double)(screenW * screenH);

                if (coverage >= 0.80)
                {
                    alreadyProcessed.Add(hWnd);
                    return false; // Achou a janela principal, para de procurar.
                }

                // 3. DÃ¡ pra redimensionar?
                int style = GetWindowLong(hWnd, GWL_STYLE);
                bool canResize = (style & WS_THICKFRAME) != 0 || (style & WS_MAXIMIZEBOX) != 0;

                if (!canResize)
                {
                    // Se Ã© menor que 80% da tela e NÃƒO tem botÃ£o de maximizar...
                    // Ã‰ um Launcher de janela fixa ou caixa de diÃ¡logo
                    alreadyProcessed.Add(hWnd);
                    return true;
                }

                // 4. MAXIMIZAÃ‡ÃƒO SEGURA (Ã‰ janela de jogo, dÃ¡ pra esticar)
                alreadyProcessed.Add(hWnd);

                // Doorpi vai pra trÃ¡s
                SetWindowPos(_mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

                FocusExternalWindow(hWnd);

                // Pede com educaÃ§Ã£o pro Windows maximizar a janela
                SetWindowPos(hWnd, HWND_TOP, 0, 0, screenW, screenH, 0);
                ShowWindow(hWnd, 3);

                return false; // Achou a janela e maximizou, fim!
            }, IntPtr.Zero);
        }
        private async Task MonitorGameLaunchAsync(
            GameModel game,
            HashSet<IntPtr> windowSnapshot,
            HashSet<int>? baselineProcessIds,
            Process? launched,
            CancellationToken token)
        {
            try
            {
                bool IsMonitorCurrent() =>
                    !token.IsCancellationRequested &&
                    !_launchCancelled &&
                    _gameSessionActive;

                bool doorpiHidden = false;
                var alreadyProcessed = new HashSet<IntPtr>();
                int missingChecks = 0;
                var startedUtc = DateTime.UtcNow;
                var stableMonitorEligibleUtc = DateTime.MaxValue;
                string lockedProcessName = "";
                var context = new GameLaunchMonitorContext
                {
                    Game = game,
                    BaselineProcessIds = baselineProcessIds ?? SnapshotProcessIds(),
                    LaunchedProcess = launched,
                    LaunchedProcessId = SafeProcessId(launched),
                    DirectExePath = GetDirectGameExePath(game),
                    NameTokens = BuildGameNameTokens(game),
                    StartedUtc = startedUtc
                };

                while (IsMonitorCurrent())
                {
                    if (_saveJob is { } tracked)
                    {
                        var parents = SnapshotParentProcessIds();
                        tracked.ObserveStartup(context.BaselineProcessIds, context.DirectExePath, parents);
                        if (tracked.GameplayExited)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (IsMonitorCurrent()) ForceFocus(focusCarousel: true, gameProcessClosed: true);
                            });
                            return;
                        }
                    }
                    // --- MÃGICA: PAUSA ABSOLUTA DA BUSCA SE TIVER MINIMIZADO ---
                    if (_gameIsMinimized)
                    {
                        bool canTreatForegroundAsRestore =
                            DateTime.UtcNow.Ticks >= Interlocked.Read(ref _ignoreGameForegroundRestoreUntilUtcTicks) &&
                            !IsDoorpiMainWindowForeground();

                        if (canTreatForegroundAsRestore && IsForegroundOwnedByCurrentGame())
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (IsMonitorCurrent())
                                    MarkCurrentGameForegroundRestored();
                            });
                            continue;
                        }

                        await Task.Delay(500, token).ConfigureAwait(false);
                        continue;
                    }

                    // Once the confirmed gameplay window has remained stable long
                    // enough, checking that one HWND is substantially cheaper than
                    // enumerating and scoring every top-level window three times a
                    // second. If it disappears, the full discovery path below runs
                    // again and can adopt a replacement window/process.
                    if (doorpiHidden &&
                        DateTime.UtcNow >= stableMonitorEligibleUtc &&
                        _currentGameHwnd != IntPtr.Zero &&
                        IsWindow(_currentGameHwnd))
                    {
                        missingChecks = 0;
                        await Task.Delay(1000, token).ConfigureAwait(false);
                        continue;
                    }

                    var candidates = FindGameplayWindowCandidates(windowSnapshot, context);
                    if (!IsMonitorCurrent()) return;

                    if (candidates.Count > 0)
                    {
                        var bestCandidate = candidates[0];
                        var currentCandidate = TryScoreGameWindowCandidate(context, _currentGameHwnd);
                        bool promoted = ShouldPromoteGameWindowCandidate(bestCandidate, currentCandidate);
                        if (promoted)
                        {
                            if (!IsMonitorCurrent()) return;
                            AdoptGameWindowCandidate(bestCandidate, game);
                            lockedProcessName = bestCandidate.ProcessName;
                        }
                        else if (string.IsNullOrWhiteSpace(lockedProcessName) && currentCandidate != null)
                        {
                            // Another launch path may have found the game window first. It
                            // still needs full adoption so a visible launcher can no longer
                            // keep the session in its intermediate mouse/launch state.
                            if (!IsMonitorCurrent()) return;
                            AdoptGameWindowCandidate(currentCandidate, game);
                            lockedProcessName = currentCandidate.ProcessName;
                        }

                        missingChecks = 0;

                        if (!doorpiHidden)
                        {
                            if (!IsMonitorCurrent()) return;

                            SendGameLaunchStatus("gameLaunchReady", game.Name, game.HeroImage ?? "", game.GridImage ?? "");

                            await EnsureMinimumAnimationTimeAsync(token).ConfigureAwait(false);
                            if (!IsMonitorCurrent()) return;

                            doorpiHidden = true;
                            stableMonitorEligibleUtc = DateTime.UtcNow.AddSeconds(10);
                            _gameIsRunningAndDoorpiHidden = true;
                            ConfirmActiveSessionClock();

                            SendDoorpiToBackground();
                            Dispatcher.Invoke(() =>
                            {
                                if (!IsMonitorCurrent()) return;
                                if (GetWindowRect(_currentGameHwnd, out RECT r))
                                {
                                    int screenW = (int)SystemParameters.PrimaryScreenWidth;
                                    int screenH = (int)SystemParameters.PrimaryScreenHeight;
                                    double coverage = (double)(r.Width * r.Height) / (double)(screenW * screenH);
                                    if (coverage < 0.80)
                                        FocusExternalWindow(_currentGameHwnd);

                                }

                            });
                            SendGameLaunchStatus("gameLaunchDone");
                            VerifyGameFocusOrPromptAsync(_currentGameHwnd, game);
                            DiscordRpcManager.Instance.UpdateState("game", game.Name);

                        }
                        else if (_gameSession?.FocusFallbackPromptVisible == true && IsForegroundOwnedByCurrentGame())
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (!IsMonitorCurrent()) return;
                                _gameIsRunningAndDoorpiHidden = true;
                                ClearGameFocusFallbackPrompt();
                                SendRuntimeSessionsToUI();
                            });
                        }
                    }
                    else if (!doorpiHidden)
                    {
                        if (IsDirectRiotGameLaunch(game) &&
                            string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
                        {
                            bool riotUiActive = Dispatcher.Invoke(() =>
                                IsMonitorCurrent() && TryActivateDirectRiotClientInputForGame(game));
                            if (riotUiActive)
                            {
                                startedUtc = DateTime.UtcNow;
                                await Task.Delay(300, token).ConfigureAwait(false);
                                continue;
                            }
                        }

                        if (Dispatcher.Invoke(() =>
                                IsMonitorCurrent() && TryActivateLaunchStoreMouseModeForGame(game)))
                        {
                            startedUtc = DateTime.UtcNow;
                            await Task.Delay(300, token).ConfigureAwait(false);
                            continue;
                        }

                        // Qualquer janela nova: tenta foco + fullscreen/maximize
                        Dispatcher.Invoke(() =>
                        {
                            if (IsMonitorCurrent())
                                TryFocusAndMaximizeNewWindow(windowSnapshot, alreadyProcessed);
                        });

                        bool hasIntermediateLaunchUi =
                            _gameLaunchStoreMouseModeActive ||
                            alreadyProcessed.Any(hwnd =>
                                IsWindow(hwnd) && (IsWindowVisible(hwnd) || IsIconic(hwnd)));
                        if (hasIntermediateLaunchUi)
                        {
                            // Um launcher/dialogo valido ja iniciou. Timeout volta a ser
                            // relevante apenas se toda a UI intermediaria desaparecer.
                            startedUtc = DateTime.UtcNow;
                        }
                        else if ((DateTime.UtcNow - startedUtc).TotalMilliseconds > GAME_WINDOW_DETECTION_TIMEOUT_MS)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (IsMonitorCurrent())
                                    CancelUnresolvedGameLaunch(game);
                            });
                            return;
                        }
                    }
                    else if (doorpiHidden)
                    {
                        // A TELA DE JOGO SUMIU: Verifica se o processo travado ainda estÃ¡ vivo
                        bool isProcessStillAlive = false;

                        if (!string.IsNullOrEmpty(lockedProcessName))
                        {
                            // Busca se existe QUALQUER processo com esse nome rodando (The witcher troca de um pro outro)
                            if (Process.GetProcessesByName(lockedProcessName).Length > 0)
                            {
                                isProcessStillAlive = true;
                            }
                        }

                        if (isProcessStillAlive)
                        {
                            // O executÃ¡vel estÃ¡ vivo (trocando de tela, piscando DirectX, etc).
                            // Reseta os checks e aguarda a nova janela aparecer!
                            missingChecks = 0;
                        }
                        else
                        {
                            missingChecks++;
                            if (!string.IsNullOrEmpty(lockedProcessName) && missingChecks >= 2)
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    if (IsMonitorCurrent())
                                        ForceFocus(focusCarousel: true, gameProcessClosed: true);
                                });
                                return;
                            }

                            if (missingChecks == 4)
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    if (!IsMonitorCurrent()) return;
                                    _gameIsRunningAndDoorpiHidden = false;
                                    if (IsForegroundDoorpi())
                                        ShowExecutionLockForGame();
                                    SendRuntimeSessionsToUI();
                                });
                            }

                            if (missingChecks >= 8)
                            {
                                Dispatcher.Invoke(() =>
                                {
                                    if (IsMonitorCurrent())
                                        ForceFocus(focusCarousel: true, gameProcessClosed: true);
                                });
                                return;
                            }
                        }
                    }

                    await Task.Delay(300, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Debug.WriteLine($"[GameLaunchMonitor] {ex.Message}"); }
        }

        private void CancelUnresolvedGameLaunch(GameModel? game = null)
        {
            bool hadStoreChildContext =
                _storeChildGameActive &&
                string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase);

            string storeId = hadStoreChildContext ? _storeChildGameStoreId : "";
            bool closeDirectRiotClient =
                !hadStoreChildContext &&
                IsDirectRiotGameLaunch(game) &&
                string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase);

            _launchCancelled = true;
            ResetGameMinimizeGrace();

            try
            {
                if (_pendingLaunchProcess != null &&
                    !SafeHasExited(_pendingLaunchProcess) &&
                    (!hadStoreChildContext || !IsProcessActiveStoreLauncher(_pendingLaunchProcess)))
                {
                    _pendingLaunchProcess.Kill(entireProcessTree: true);
                }
            }
            catch { }

            try
            {
                lock (_gameLaunchMonitorLock)
                {
                    _gameLaunchMonitorCts?.Cancel();
                }
            }
            catch { }

            ClearGameFocusFallbackPrompt();
            _gameIsMinimized = false;
            _gameIsRunningAndDoorpiHidden = false;
            _currentGameHwnd = IntPtr.Zero;
            _currentLauncherHwnd = IntPtr.Zero;
            _pendingLaunchProcess = null;
            _lockedGameProcessName = "";
            ClearGameWindowSession();
            if (closeDirectRiotClient)
                _ = Task.Run(KillRiotClientProcesses);
            _storeChildGameActive = false;
            _storeChildGameStoreId = "";
            _storeChildGameId = "";

            if (hadStoreChildContext &&
                _isStoreLauncherSession &&
                string.Equals(_activeStoreId, storeId, StringComparison.OrdinalIgnoreCase))
            {
                DelayStorePendingChildClosedGrace();
                _storeMinimizeState = StoreMinimizeState.StoreReturningToValid;
            }

            ForceFocus();
            SendGameLaunchStatus(
                "gameLaunchFailed",
                game?.Name ?? "",
                game?.HeroImage ?? "",
                game?.GridImage ?? "",
                "timeout");
            SendRuntimeSessionsToUI();
        }
        // -- Session tracking ------------------------------------------------------
        private void StartActiveSessionClock(bool confirmed = false)
        {
            lock (_sessionPlaytimeLock)
            {
                GameWindowSession session = EnsureGameSession();
                session.StartedUtc = DateTime.MinValue;
                session.InitialPlaytimeMinutes = -1;
                session.LastCheckpointElapsedMinutes = 0;
                session.LastCheckpointElapsedSeconds = 0;
                session.PlaytimeSessionId = "";
                try
                {
                    _playtimeCheckpointTimer?.Change(
                        Timeout.InfiniteTimeSpan,
                        Timeout.InfiniteTimeSpan);
                }
                catch (ObjectDisposedException) { }
            }

            if (confirmed)
                ConfirmActiveSessionClock();
        }

        private void QueueActiveSessionCheckpoint()
        {
            PersistActiveSessionJournal();
        }

        private void StopPlaytimeCheckpointTimer()
        {
            lock (_sessionPlaytimeLock)
            {
                try
                {
                    _playtimeCheckpointTimer?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                }
                catch (ObjectDisposedException) { }
            }
        }

        private void CommitActiveSession()
            => PersistActiveSessionPlaytime(finalize: true);

        private void PersistActiveSessionPlaytime(bool finalize)
        {
            if (finalize)
                FinalizeActiveSessionPlaytime();
            else
                PersistActiveSessionJournal();
        }




        private void SendGameLaunchStatus(string type, string gameName = "", string heroImage = "", string gridImage = "", string reason = "")
        {
            if (IsGameplayBackgroundMode)
            {
                Interlocked.Exchange(ref _homeUiRefreshPendingAfterGameplay, 1);
                return;
            }

            if (type == "gameLaunching")
            {
                CancelStorageRefresh();
                _launchAnimationStartedUtc = DateTime.UtcNow;
            }

            Dispatcher.BeginInvoke(() =>
            {
                if (webView?.CoreWebView2 == null) return;
                bool shouldMuteDoorpiAudio = ShouldMuteDoorpiAudio();
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type,
                    gameName,
                    heroImage,
                    gridImage,
                    reason,
                    hasPendingSession = shouldMuteDoorpiAudio,
                    hasLiveExternalSession = shouldMuteDoorpiAudio,
                    shouldMuteDoorpiAudio,
                    hasBlockingSession = HasAnyBlockingExternalSession()
                }));
            });
        }

        private void ClearExecutionLock()
        {
            try { _executionLockFocusCts?.Cancel(); } catch { }
            _executionLockFocusCts?.Dispose();
            _executionLockFocusCts = null;

            _executionLockActive = false;
            _executionLockKind = "";
            _executionLockChannel = "";
            _executionLockId = "";
            _executionLockUrl = "";
            _executionLockAppType = "";
            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"executionLockCleared\"}");
            }
            catch { }
        }

        private void SuspendExecutionLockWatch()
        {
            _executionLockWatchSuspended = true;
            ClearExecutionLock();
            try { webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"officialReturnToDoorpi\"}"); } catch { }
        }

        private void ResumeExecutionLockWatch()
        {
            _executionLockWatchSuspended = false;
        }

        private bool IsForegroundDoorpi()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero) return false;
                if (foreground == _mainWindowHandle) return true;

                GetWindowProcessId(foreground, out var pidRaw);
                return pidRaw == Environment.ProcessId;
            }
            catch { return false; }
        }

        private bool IsForegroundAllowedForExternalSessionInput()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                    return false;

                if (_mainWindowHandle != IntPtr.Zero &&
                    (foreground == _mainWindowHandle || IsChild(_mainWindowHandle, foreground)))
                {
                    return false;
                }

                if (foreground != _lastExternalForegroundAttachmentHwnd)
                {
                    _lastExternalForegroundAttachmentHwnd = foreground;
                    CaptureForegroundExternalWindowForActiveSession(foreground);
                }

                return true;
            }
            catch { return false; }
        }

        private void CaptureForegroundExternalWindowForActiveSession(IntPtr foreground)
        {
            if (foreground == IntPtr.Zero ||
                foreground == GetShellWindow() ||
                foreground == _mainWindowHandle ||
                (_mainWindowHandle != IntPtr.Zero && IsChild(_mainWindowHandle, foreground)))
            {
                return;
            }

            try
            {
                if (!IsWindowVisible(foreground))
                    return;

                GetWindowProcessId(foreground, out var pidRaw);
                int pid = (int)pidRaw;
                if (pid <= 0 || pid == Environment.ProcessId)
                    return;

                using var process = Process.GetProcessById(pid);
                if (SafeHasExited(process))
                    return;

                string processName = SafeProcessName(process);
                if (string.IsNullOrWhiteSpace(processName) ||
                    _shellProcessNames.Contains(processName))
                {
                    return;
                }

                if (_isStoreLauncherSession &&
                    !_storePausedByDoorpi &&
                    !IsStoreChildGameBlockingStoreControls() &&
                    !_storeWindowSnapshot.Contains(foreground) &&
                    !IsProcessActiveStoreLauncher(process))
                {
                    _storeAttachedWindowHandles.Add(foreground);
                    if (!_storeProcessSnapshot.Contains(pid))
                        _storeAttachedProcessIds.Add(pid);
                    return;
                }

                var session = ActiveExecutableAppSession;
                if (session != null &&
                    _mediaExeModeActive &&
                    _mediaExeSessionId == session.SessionId &&
                    !session.IsBaselineProcess(pid))
                {
                    session.AddProcessGroupId(pid);
                    session.AddAttachedWindowHandle(foreground);
                }
            }
            catch { }
        }

        private bool IsForegroundOwnedByExecutablePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero) return false;
                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0) return false;

                using var process = Process.GetProcessById((int)pidRaw);
                var foregroundPath = SafeProcessPath(process);
                if (!string.IsNullOrWhiteSpace(foregroundPath) && PathsEqual(foregroundPath, path))
                    return true;

                var exeName = Path.GetFileNameWithoutExtension(path);
                return !string.IsNullOrWhiteSpace(exeName) &&
                       string.Equals(SafeProcessName(process), exeName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private bool IsForegroundExternalInteractiveWindow(out IntPtr foreground, out Process? process)
        {
            foreground = IntPtr.Zero;
            process = null;

            try
            {
                foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow()) return false;
                if (_mainWindowHandle != IntPtr.Zero && (foreground == _mainWindowHandle || IsChild(_mainWindowHandle, foreground))) return false;
                if (!IsWindowVisible(foreground) || IsIconic(foreground)) return false;
                if (!GetWindowRect(foreground, out RECT rect) || rect.Width < 80 || rect.Height < 80) return false;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId) return false;

                process = Process.GetProcessById((int)pidRaw);
                return true;
            }
            catch { return false; }
        }

        private static bool TextMatchesAppName(string haystack, string appName)
        {
            if (string.IsNullOrWhiteSpace(haystack) || string.IsNullOrWhiteSpace(appName))
                return false;

            foreach (var token in Regex.Split(appName, @"[^\p{L}\p{Nd}]+")
                         .Where(t => t.Length >= 3)
                         .Take(4))
            {
                if (haystack.Contains(token, StringComparison.OrdinalIgnoreCase))
                    return true;
            }

            return false;
        }

        private bool IsForegroundOwnedByActiveStore()
        {
            if (IsForegroundOwnedBySteamInteractiveWindow())
                return true;

            if (IsForegroundOwnedByGogInteractiveWindow())
                return true;

            if (IsForegroundOwnedByStoreAuxiliaryWindow())
                return true;

            try
            {
                if (_storeLauncherProcess != null &&
                    !SafeHasExited(_storeLauncherProcess) &&
                    IsForegroundOwnedByProcess(_storeLauncherProcess.Id))
                    return true;
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out var storeProc, out var storeHwnd))
            {
                try
                {
                    var foreground = GetForegroundWindow();
                    if (foreground == storeHwnd) return true;

                    GetWindowProcessId(foreground, out var pidRaw);
                    if (pidRaw != 0 && pidRaw == (uint)storeProc.Id) return true;
                }
                catch { }
            }

            return !string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                   IsForegroundOwnedByExecutablePath(_storeLauncherExe);
        }

        private bool IsForegroundOwnedByActiveStoreMainWindow()
        {
            if (!_isStoreLauncherSession ||
                _storePausedByDoorpi ||
                string.IsNullOrWhiteSpace(_activeStoreId))
            {
                return false;
            }

            if (!IsForegroundExternalInteractiveWindow(out var foreground, out var process) ||
                process == null)
            {
                return false;
            }

            try
            {
                if (IsProcessActiveStoreLauncher(process))
                    return true;

                if (!string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                    TryFindStoreWindow(_activeStoreId ?? "", _storeLauncherExe, out var storeProc, out var storeHwnd))
                {
                    if (foreground == storeHwnd)
                        return true;

                    GetWindowProcessId(foreground, out var pidRaw);
                    return pidRaw != 0 && pidRaw == (uint)storeProc.Id;
                }

                return false;
            }
            catch { return false; }
            finally
            {
                try { process.Dispose(); } catch { }
            }
        }

        private bool IsForegroundOwnedByStoreAuxiliaryWindow()
        {
            if (!_isStoreLauncherSession ||
                _storePausedByDoorpi ||
                IsStoreChildGameBlockingStoreControls())
            {
                return false;
            }

            if (!IsForegroundExternalInteractiveWindow(out var foreground, out var process) ||
                process == null)
            {
                return false;
            }

            try
            {
                var processName = SafeProcessName(process);
                if (string.IsNullOrWhiteSpace(processName))
                    return false;

                bool knownAuxiliaryProcess = IsStoreAuxiliaryProcessName(processName);
                if (!knownAuxiliaryProcess && _storeWindowSnapshot.Contains(foreground))
                    return false;

                if (!knownAuxiliaryProcess && _shellProcessNames.Contains(processName))
                    return false;

                return true;
            }
            catch { return false; }
            finally
            {
                try { process.Dispose(); } catch { }
            }
        }

        private bool TryRequestCloseStoreChildGameWindow()
        {
            var hwnd = ResolveCurrentGameWindow();
            if (hwnd == IntPtr.Zero)
                return false;

            try
            {
                GetWindowProcessId(hwnd, out uint pidRaw);
                if (pidRaw == 0 || pidRaw == Environment.ProcessId)
                    return false;

                using var process = Process.GetProcessById((int)pidRaw);
                if (IsProcessActiveStoreLauncher(process))
                    return false;

                return PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            }
            catch { return false; }
        }

        private bool IsProcessActiveStoreLauncher(Process process)
        {
            try
            {
                if (process.Id == SafeProcessId(_storeLauncherProcess))
                    return true;

                var processPath = SafeProcessPath(process);
                if (!string.IsNullOrWhiteSpace(processPath) &&
                    !string.IsNullOrWhiteSpace(_storeLauncherExe) &&
                    PathsEqual(processPath, _storeLauncherExe))
                {
                    return true;
                }

                var launcherName = !string.IsNullOrWhiteSpace(_storeLauncherExe)
                    ? Path.GetFileNameWithoutExtension(_storeLauncherExe)
                    : _storeProcessGroupExeName;

                return !string.IsNullOrWhiteSpace(launcherName) &&
                       string.Equals(SafeProcessName(process), launcherName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool IsStoreAuxiliaryProcessName(string processName)
        {
            if (string.IsNullOrWhiteSpace(processName)) return false;

            return _storeAuxiliaryProcessNames.Contains(processName);
        }

        private static readonly HashSet<string> _storeAuxiliaryProcessNames = new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "brave", "opera", "opera_gx", "vivaldi",
            "browser", "iexplore", "systemsettings", "applicationframehost",
            "rundll32", "control", "controlpanel"
        };

        private bool IsForegroundOwnedByCurrentGame()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero) return false;

                if (_currentGameHwnd != IntPtr.Zero && foreground == _currentGameHwnd)
                    return true;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0) return false;

                using var process = Process.GetProcessById((int)pidRaw);
                var processName = SafeProcessName(process);
                if (!string.IsNullOrWhiteSpace(_lockedGameProcessName) &&
                    string.Equals(processName, _lockedGameProcessName, StringComparison.OrdinalIgnoreCase))
                {
                    _currentGameHwnd = foreground;
                    return true;
                }
            }
            catch { }

            return false;
        }

        private static string GetWindowClassName(IntPtr hWnd)
        {
            try
            {
                var builder = new StringBuilder(256);
                return GetClassName(hWnd, builder, builder.Capacity) > 0 ? builder.ToString() : "";
            }
            catch { return ""; }
        }

        private static bool LooksLikeAltTabSwitcher(IntPtr hWnd)
        {
            var className = GetWindowClassName(hWnd);
            if (string.IsNullOrWhiteSpace(className)) return false;

            return className.Contains("TaskSwitcher", StringComparison.OrdinalIgnoreCase) ||
                   className.Contains("Multitasking", StringComparison.OrdinalIgnoreCase) ||
                   className.Contains("XamlExplorerHost", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsShellLikeWindow(IntPtr hWnd)
        {
            try
            {
                if (hWnd == IntPtr.Zero || hWnd == GetShellWindow())
                    return true;

                GetWindowProcessId(hWnd, out var pidRaw);
                if (pidRaw == 0) return true;

                using var process = Process.GetProcessById((int)pidRaw);
                return _shellProcessNames.Contains(SafeProcessName(process));
            }
            catch { return false; }
        }

        private bool IsRestorableGameWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;
            try
            {
                return IsWindow(hwnd) && (IsWindowVisible(hwnd) || IsIconic(hwnd));
            }
            catch { return false; }
        }

        private bool HasConfirmedGameWindow()
        {
            if (string.IsNullOrWhiteSpace(_lockedGameProcessName))
                return false;

            if (IsRestorableGameWindow(_currentGameHwnd))
                return true;

            try
            {
                foreach (var process in Process.GetProcessesByName(_lockedGameProcessName))
                {
                    try
                    {
                        var hwnd = FindAnyWindowForProcess(process.Id);
                        if (hwnd == IntPtr.Zero) hwnd = process.MainWindowHandle;
                        if (IsRestorableGameWindow(hwnd))
                        {
                            _currentGameHwnd = hwnd;
                            return true;
                        }
                    }
                    catch { }
                }
            }
            catch { }

            return false;
        }

        private bool CanMinimizeCurrentGameSession()
        {
            if (!_gameSessionActive || _gameIsMinimized)
                return false;

            // Uma janela que ja foi confirmada como jogo continua sendo uma rota valida
            // de volta para a Home mesmo se deixou de responder. Nesse caso ignoramos
            // as travas de transicao/grace: o botao Xbox e sempre a saida de emergencia.
            bool confirmed = HasConfirmedGameWindow();
            if (confirmed && IsWindowMarkedNotResponding(_currentGameHwnd))
                return true;

            if (_storeChildGameActive &&
                _isStoreLauncherSession &&
                !_storePausedByDoorpi &&
                TryGetForegroundActiveStoreMainWindow(out _))
            {
                return false;
            }

            if (_storeChildGameActive &&
                string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase))
            {
                _storeMinimizeState = confirmed
                    ? StoreMinimizeState.StoreChildGameValid
                    : StoreMinimizeState.StorePendingChild;
            }

            return confirmed && !IsGameMinimizeGraceActive();
        }

        private void DelayGameMinimizeAvailability(int delayMs = EXTERNAL_SESSION_MINIMIZE_GRACE_MS)
        {
            Interlocked.Exchange(ref _gameMinimizeAllowedAfterUtcTicks,
                DateTime.UtcNow.AddMilliseconds(delayMs).Ticks);
        }

        private bool IsGameMinimizeGraceActive()
            => Interlocked.Read(ref _gameMinimizeAllowedAfterUtcTicks) > DateTime.UtcNow.Ticks;

        private void ResetGameMinimizeGrace()
            => Interlocked.Exchange(ref _gameMinimizeAllowedAfterUtcTicks, 0);

        private void ClearGameFocusFallbackPrompt()
        {
            if (_gameSession != null)
                _gameSession.FocusFallbackPromptVisible = false;

            try { webView?.CoreWebView2?.PostWebMessageAsString("{\"type\":\"hideGameFocusFallbackPrompt\"}"); } catch { }
        }

        private void ShowGameFocusFallbackPrompt(GameModel? game = null)
        {
            if (!_gameSessionActive || string.IsNullOrWhiteSpace(_activeSessionGameId))
                return;

            var hwnd = ResolveCurrentGameWindow();
            if (!IsRestorableGameWindow(hwnd))
                return;

            var session = EnsureGameSession();
            var now = DateTime.UtcNow;
            if (session.FocusFallbackPromptVisible)
                return;
            if ((now - session.LastFocusFallbackPromptUtc).TotalMilliseconds < 1200)
                return;

            game ??= LoadGames().FirstOrDefault(g =>
                string.Equals(g.LaunchUrl, _activeSessionGameId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(g.Path, _activeSessionGameId, StringComparison.OrdinalIgnoreCase));

            session.FocusFallbackPromptVisible = true;
            session.LastFocusFallbackPromptUtc = now;
            _gameIsRunningAndDoorpiHidden = false;

            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "gameFocusFallbackPrompt",
                    id = _activeSessionGameId,
                    name = game?.Name ?? "Jogo",
                    heroImage = game?.HeroImage ?? "",
                    gridImage = game?.GridImage ?? ""
                }));
            }
            catch { }

            SendRuntimeSessionsToUI();
        }

        private bool TryGetHungCurrentGameWindow(out IntPtr hwnd)
        {
            hwnd = ResolveCurrentGameWindow();
            return IsRestorableGameWindow(hwnd) && IsWindowMarkedNotResponding(hwnd);
        }

        private void ShowHungGameRestorePrompt(GameModel? game = null)
        {
            if (!_gameSessionActive || string.IsNullOrWhiteSpace(_activeSessionGameId))
                return;

            game ??= LoadGames().FirstOrDefault(g =>
                string.Equals(g.LaunchUrl, _activeSessionGameId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(g.Path, _activeSessionGameId, StringComparison.OrdinalIgnoreCase));

            _gameIsMinimized = true;
            _gameIsRunningAndDoorpiHidden = false;
            SuspendExecutionLockWatch();

            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "gameHungRestorePrompt",
                    id = _activeSessionGameId,
                    name = game?.Name ?? _activeSessionGameName ?? "Jogo"
                }));
            }
            catch { }

            SendGameLaunchStatus("gameLaunchDone");
            SendRuntimeSessionsToUI();
        }

        private async void VerifyGameFocusOrPromptAsync(IntPtr hwnd, GameModel game, int delayMs = 700)
        {
            if (hwnd == IntPtr.Zero) return;

            try
            {
                await Task.Delay(delayMs).ConfigureAwait(false);
                bool focusRetried = false;
                Dispatcher.Invoke(() =>
                {
                    if (!_gameSessionActive || _gameIsMinimized)
                        return;

                    if (IsForegroundOwnedByCurrentGame())
                    {
                        _gameIsRunningAndDoorpiHidden = true;
                        ClearGameFocusFallbackPrompt();
                        SendGameLaunchStatus("gameLaunchDone");
                        SendRuntimeSessionsToUI();
                        return;
                    }

                    if (IsForegroundDoorpi() && IsRestorableGameWindow(hwnd))
                    {
                        FocusExternalWindow(hwnd);
                        focusRetried = true;
                    }
                });

                if (focusRetried)
                    await Task.Delay(500).ConfigureAwait(false);

                Dispatcher.Invoke(() =>
                {
                    if (!_gameSessionActive || _gameIsMinimized)
                        return;

                    if (IsForegroundOwnedByCurrentGame())
                    {
                        _gameIsRunningAndDoorpiHidden = true;
                        ClearGameFocusFallbackPrompt();
                        SendGameLaunchStatus("gameLaunchDone");
                        SendRuntimeSessionsToUI();
                        return;
                    }

                    if (IsForegroundDoorpi() && IsRestorableGameWindow(hwnd))
                    {
                        _gameIsRunningAndDoorpiHidden = false;
                        ShowGameFocusFallbackPrompt(game);
                    }
                });
            }
            catch { }
        }

        private static INPUT KeyboardInput(ushort key, bool keyUp = false)
        {
            var input = new INPUT { type = INPUT_KEYBOARD };
            input.U.ki = new KEYBDINPUT
            {
                wVk = key,
                dwFlags = keyUp ? KEYEVENTF_KEYUP : 0
            };
            return input;
        }

        private static void SendKey(ushort key, bool keyUp = false)
        {
            var inputs = new[] { KeyboardInput(key, keyUp) };
            SendInputs(inputs);
        }

        private static void SendInputs(INPUT[] inputs)
        {
            uint sent = SendInput((uint)inputs.Length, inputs, INPUT.Size);
            if (sent != inputs.Length)
            {
                int error = Marshal.GetLastWin32Error();
                Debug.WriteLine($"[Input] SendInput enviou {sent}/{inputs.Length} eventos. Win32Error={error}");
            }
        }

        private void BeginManualGameWindowRestore()
        {
            if (!_gameSessionActive)
                return;

            if (TryGetHungCurrentGameWindow(out _))
            {
                ShowHungGameRestorePrompt();
                return;
            }

            ClearGameFocusFallbackPrompt();
            SendGameLaunchStatus("gameLaunchDone");
            ReleaseAllStuckKeys();

            _ = Task.Run(async () =>
            {
                bool directRestoreSucceeded = false;
                bool altDown = false;
                try
                {
                    // O botao Xbox ja restaura pelo HWND confirmado. Fazemos a mesma
                    // tentativa aqui antes de recorrer ao Alt+Tab, cuja ordem Z pode
                    // selecionar um mini-launcher intermediario em vez do jogo.
                    Dispatcher.Invoke(() =>
                    {
                        var hwnd = ResolveCurrentGameWindow();
                        if (IsRestorableGameWindow(hwnd))
                            RestoreGameCleanly(hwnd);
                    });

                    await Task.Delay(900).ConfigureAwait(false);
                    directRestoreSucceeded = IsForegroundOwnedByCurrentGame();
                    if (directRestoreSucceeded)
                        return;

                    SendKey(VK_MENU);
                    altDown = true;
                    await Task.Delay(80).ConfigureAwait(false);
                    SendKey(VK_TAB);
                    await Task.Delay(70).ConfigureAwait(false);
                    SendKey(VK_TAB, keyUp: true);

                    var started = DateTime.UtcNow;
                    while ((DateTime.UtcNow - started).TotalSeconds < 12)
                    {
                        await Task.Delay(180).ConfigureAwait(false);

                        var elapsed = DateTime.UtcNow - started;
                        var foreground = GetForegroundWindow();
                        if (foreground != IntPtr.Zero &&
                            elapsed.TotalMilliseconds >= 900 &&
                            !IsForegroundDoorpi() &&
                            !LooksLikeAltTabSwitcher(foreground) &&
                            !IsShellLikeWindow(foreground))
                        {
                            break;
                        }
                    }
                }
                catch { }
                finally
                {
                    if (altDown)
                    {
                        try { SendKey(VK_MENU, keyUp: true); } catch { }
                    }

                    await Task.Delay(450).ConfigureAwait(false);
                    Dispatcher.Invoke(() =>
                    {
                        if (!_gameSessionActive) return;

                        if (directRestoreSucceeded || IsForegroundOwnedByCurrentGame())
                        {
                            _gameIsMinimized = false;
                            _gameIsRunningAndDoorpiHidden = true;
                            ClearExecutionLock();
                            ClearGameFocusFallbackPrompt();
                            SendGameLaunchStatus("gameLaunchDone");
                            SendRuntimeSessionsToUI();
                        }
                        else if (IsForegroundDoorpi())
                        {
                            _gameIsRunningAndDoorpiHidden = false;
                            ShowExecutionLockForGame();
                        }
                    });
                }
            });
        }

        private void MarkCurrentGameForegroundRestored()
        {
            if (!_gameSessionActive || !_gameIsMinimized) return;

            _gameIsMinimized = false;
            _gameIsRunningAndDoorpiHidden = true;

            if (_storeChildGameActive && _isStoreLauncherSession)
            {
                _storePausedByDoorpi = true;
                _storeMouseModeActive = false;
            }

            ClearExecutionLock();
            ClearGameFocusFallbackPrompt();
            SendGameLaunchStatus("gameLaunchDone");
            SendRuntimeSessionsToUI();
        }

        private bool IsForegroundOwnedByActiveMediaExe()
        {
            try
            {
                if (_mediaExeProcess != null &&
                    !SafeHasExited(_mediaExeProcess) &&
                    IsForegroundOwnedByProcess(_mediaExeProcess.Id))
                    return true;
            }
            catch { }

            if (!string.IsNullOrWhiteSpace(_mediaExeCurrentUrl) &&
                IsForegroundOwnedByExecutablePath(_mediaExeCurrentUrl))
            {
                return true;
            }

            if (!IsForegroundExternalInteractiveWindow(out _, out var foregroundProcess) || foregroundProcess == null)
                return false;

            try
            {
                var media = LoadMediaApps().FirstOrDefault(m =>
                    string.Equals(m.Url, _mediaExeCurrentUrl, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Id, _mediaExeCurrentUrl, StringComparison.OrdinalIgnoreCase));

                string foregroundPath = SafeProcessPath(foregroundProcess);
                string foregroundName = SafeProcessName(foregroundProcess);
                string foregroundTitle = GetWindowTitle(GetForegroundWindow());
                string haystack = $"{foregroundName} {foregroundTitle} {foregroundPath}";

                if (File.Exists(_mediaExeCurrentUrl) && !string.IsNullOrWhiteSpace(foregroundPath))
                {
                    string sessionDir = Path.GetDirectoryName(Path.GetFullPath(_mediaExeCurrentUrl)) ?? "";
                    string foregroundDir = Path.GetDirectoryName(Path.GetFullPath(foregroundPath)) ?? "";
                    if (!string.IsNullOrWhiteSpace(sessionDir) &&
                        foregroundDir.StartsWith(sessionDir, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }

                return TextMatchesAppName(haystack, media?.Name ?? "");
            }
            catch { return false; }
        }

        private bool HasActiveWebAppWindow()
        {
            try
            {
                IntPtr hwnd = new(Interlocked.Read(ref _activeWebAppWindowHandleValue));
                return _webAppSession is { WebView: not null } &&
                       hwnd != IntPtr.Zero &&
                       IsWindow(hwnd) &&
                       !IsIconic(hwnd) &&
                       !string.IsNullOrWhiteSpace(_currentWebAppUrl);
            }
            catch { return false; }
        }

        private bool WasWebAppRecentlyDeactivatedToDoorpi()
        {
            if (!HasActiveWebAppWindow())
                return false;

            long ticks = Interlocked.Read(ref _lastWebAppDeactivatedUtcTicks);
            if (ticks <= 0) return false;

            return DateTime.UtcNow.Ticks - ticks <= TimeSpan.FromMilliseconds(1500).Ticks;
        }

        private bool IsForegroundOwnedByActiveWebApp()
        {
            try
            {
                if (!HasActiveWebAppWindow())
                    return false;

                IntPtr hwnd = new(Interlocked.Read(ref _activeWebAppWindowHandleValue));
                return hwnd != IntPtr.Zero && GetForegroundWindow() == hwnd;
            }
            catch { return false; }
        }

        private void StartExecutionLockFocusMonitor()
        {
            try { _executionLockFocusCts?.Cancel(); } catch { }
            _executionLockFocusCts?.Dispose();
            _executionLockFocusCts = new CancellationTokenSource();
            var token = _executionLockFocusCts.Token;

            _ = Task.Run(async () =>
            {
                try
                {
                    await Task.Delay(250, token).ConfigureAwait(false);

                    while (!token.IsCancellationRequested)
                    {
                        if (!_executionLockActive)
                            return;

                        string kind = _executionLockKind;
                        bool foregroundReturned =
                            (kind == "exe" && IsForegroundOwnedByActiveMediaExe()) ||
                            (kind == "web" && IsForegroundOwnedByActiveWebApp()) ||
                            (kind == "store" && IsForegroundOwnedByActiveStore()) ||
                            (kind == "game" && _currentGameHwnd != IntPtr.Zero && GetForegroundWindow() == _currentGameHwnd);

                        if (foregroundReturned)
                        {
                            Dispatcher.Invoke(() =>
                            {
                                if (!_executionLockActive) return;
                                ReactivateControlsForForegroundSession();
                            });
                            return;
                        }

                        await Task.Delay(250, token).ConfigureAwait(false);
                    }
                }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Debug.WriteLine("[ExecutionLock] Focus monitor: " + ex.Message); }
            });
        }

        private void ReactivateControlsForForegroundSession()
        {
            string kind = _executionLockKind;
            ClearExecutionLock();

            if (kind == "exe")
            {
                var media = LoadMediaApps().FirstOrDefault(m => string.Equals(m.Url, _mediaExeCurrentUrl, StringComparison.OrdinalIgnoreCase) ||
                                                                string.Equals(m.Id, _mediaExeCurrentUrl, StringComparison.OrdinalIgnoreCase));
                InitializeMediaExeMouseModeForSession(media);
                _mediaExeGamepadDisabled = !_mediaExeMouseModeRequested;
                _doorpiSuspendedForMedia = false;
                _mediaExeWatcherPaused = false;
                int sessionId = NextExecutableAppSessionId();

                if (_mediaExeProcess != null && !SafeHasExited(_mediaExeProcess))
                {
                    InitializeMediaExeProcessGroup(_mediaExeCurrentUrl, _mediaExeProcess);
                    _mediaExeWatcherCts?.Cancel();
                    _mediaExeWatcherCts = new CancellationTokenSource();
                    StartMediaExeWatcher(
                        _mediaExeProcess,
                        _mediaExeCurrentUrl,
                        media?.Name ?? Path.GetFileNameWithoutExtension(_mediaExeCurrentUrl) ?? "Aplicativo",
                        _mediaExeWatcherCts.Token);
                }

                EnsureMediaExeShortcutThread(sessionId);

                if (_mediaExeMouseModeRequested)
                    StartMediaExeMouseModeForSession(sessionId, centerCursor: false);

                SendRuntimeSessionsToUI();
                return;
            }

            if (kind == "store")
            {
                ReactivateStoreControlsForForeground();
                return;
            }

            if (kind == "web")
            {
                StartMediaControllerMode();
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;
                SendRuntimeSessionsToUI();
                return;
            }

            if (kind == "game")
            {
                _gameIsRunningAndDoorpiHidden = true;
                SendRuntimeSessionsToUI();
            }
        }

        private void ShowExecutionLock(string kind, string name, string id, string url, string channel, string appType, string heroImage = "", string gridImage = "")
        {
            if (_executionLockWatchSuspended)
                return;

            if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _executionLockSuppressUntilUtcTicks))
                return;

            if (string.IsNullOrWhiteSpace(name) &&
                string.IsNullOrWhiteSpace(id) &&
                string.IsNullOrWhiteSpace(url))
            {
                ClearExecutionLock();
                return;
            }

            // Nunca abrir EM EXECUÃ‡ÃƒO sem alvo acionÃ¡vel.
            // Isso previne overlay "vazia" em corridas de Alt+Tab.
            if (string.IsNullOrWhiteSpace(id) && string.IsNullOrWhiteSpace(url))
            {
                ClearExecutionLock();
                return;
            }

            _executionLockActive = true;
            _executionLockKind = kind;
            _executionLockChannel = channel;
            _executionLockId = id;
            _executionLockUrl = url;
            _executionLockAppType = appType;

            _mediaExeModeActive = false;
            _storeMouseModeActive = false;
            StopMediaControllerMode();
            _launcherMouseActive = false;
            EnsureCursorHidden();
            _mainScreenMouseVisible = false;

            SendGameLaunchStatus("gameLaunchDone");
            try
            {
                webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "executionLock",
                    kind,
                    name,
                    id,
                    url,
                    channel,
                    appType,
                    heroImage,
                    gridImage
                }));
            }
            catch { }
            SendRuntimeSessionsToUI();
            StartExecutionLockFocusMonitor();
        }

        private bool ShowExecutionLockForGame()
        {
            if (_storeTransitionOverlayActive) return false;
            if (string.IsNullOrWhiteSpace(_activeSessionGameId)) return false;
            if (!_gameIsMinimized && !_gameIsRunningAndDoorpiHidden && !HasConfirmedGameWindow()) return false;

            var game = LoadGames().FirstOrDefault(g =>
                string.Equals(g.LaunchUrl, _activeSessionGameId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(g.Path, _activeSessionGameId, StringComparison.OrdinalIgnoreCase));

            ShowExecutionLock(
                "game",
                game?.Name ?? "Jogo",
                _activeSessionGameId,
                "",
                "games",
                "game",
                game?.HeroImage ?? "",
                game?.GridImage ?? "");
            return true;
        }

        private bool ShowExecutionLockForStore()
        {
            if (_storeTransitionOverlayActive) return false;
            if (!_isStoreLauncherSession || string.IsNullOrWhiteSpace(_activeStoreId)) return false;
            if (!IsForegroundDoorpi()) return false;
            if (ShouldCloseRiotStoreBecauseOnlyServiceRemains())
            {
                CloseStoreSessionCompletely();
                return false;
            }
            if (IsStoreMainWindowLookupAwaited(_activeStoreId ?? "", _storeLauncherExe ?? "") &&
                !_storeLauncherWindowSeen)
            {
                return false;
            }
            if (_storeLauncherWindowSeen && !HasActiveStoreLauncherWindow())
            {
                if (ShouldDeferEpicTrayCloseForPotentialChildLaunch())
                    return false;
            }
            if (_gameSessionActive &&
                string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var store = LoadStoreLaunchers().FirstOrDefault(s => string.Equals(s.Id, _activeStoreId, StringComparison.OrdinalIgnoreCase));
            ShowExecutionLock(
                "store",
                store?.Name ?? _activeStoreId ?? "Loja",
                _activeStoreId ?? "",
                _activeStoreId ?? "",
                "stores",
                "store",
                store?.HeroImage ?? "",
                store?.GridImage ?? "");
            return true;
        }

        private void ScheduleStoreExecutionLockIfDoorpiStillForeground()
        {
            _ = Dispatcher.BeginInvoke(async () =>
            {
                await Task.Delay(250);

                bool hasDoorpiParentActiveGame =
                    _gameSessionActive &&
                    string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase);

                if (_executionLockActive ||
                    _executionLockWatchSuspended ||
                    hasDoorpiParentActiveGame ||
                    !_isStoreLauncherSession ||
                    _storePausedByDoorpi ||
                    IsStoreChildGameBlockingStoreControls() ||
                    !IsActiveStoreLauncherProcessAlive() ||
                    !IsForegroundDoorpi())
                {
                    return;
                }

                ShowExecutionLockForStore();
            });
        }

        private bool ShowExecutionLockForMediaExe(string? mediaUrlOverride = null, bool showInDoorpiWhenForeground = false)
        {
            string mediaUrl = !string.IsNullOrWhiteSpace(mediaUrlOverride)
                ? mediaUrlOverride!
                : _mediaExeCurrentUrl;

            if (string.IsNullOrWhiteSpace(mediaUrl))
                return false;

            var media = FindMediaAppByUrlOrId(mediaUrl);
            var emulator = FindConfiguredEmulatorByExecutablePath(mediaUrl);
            mediaUrl = ResolveMediaExecutableUrl(media, mediaUrl);
            ActivateExecutableAppSession(mediaUrl);
            _mediaExeCurrentUrl = mediaUrl;

            var targetSession = GetExecutableAppSession(mediaUrl);
            var aliveProcess = FindAliveMediaExeProcess(mediaUrl, targetSession?.Process);
            if (aliveProcess == null)
                return false;

            if (targetSession != null)
                targetSession.Process = aliveProcess;
            var hwnd = FindAnyWindowForProcess(aliveProcess.Id);
            if (hwnd == IntPtr.Zero) hwnd = aliveProcess.MainWindowHandle;
            if (!showInDoorpiWhenForeground && hwnd != IntPtr.Zero && IsForegroundDoorpi())
            {
                bool shouldTryFocus = targetSession?.AddFocusedWindowHandle(hwnd) ?? true;
                if (shouldTryFocus)
                {
                    FocusExternalWindow(hwnd);
                    _ = Dispatcher.BeginInvoke(async () =>
                    {
                        await Task.Delay(650);
                        if (IsActiveExecutableAppSession(targetSession) &&
                            IsForegroundDoorpi() &&
                            FindAliveMediaExeProcess(mediaUrl, targetSession?.Process) != null)
                            ShowExecutionLockForMediaExe(mediaUrl);
                    });
                    return false;
                }
            }

            ShowExecutionLock(
                "exe",
                emulator?.Name ?? media?.Name ?? Path.GetFileNameWithoutExtension(ResolveMediaExecutablePath(media, mediaUrl)) ?? "Aplicativo",
                "",
                mediaUrl,
                "media",
                emulator != null ? "emulator" : "exe",
                MediaHeroVisual(media),
                emulator?.GridImage ?? MediaGridVisual(media));
            return true;
        }

        private bool ShowExecutionLockForWebApp()
        {
            if (!HasActiveWebAppWindow())
                return false;

            var media = FindMediaAppByUrlOrId(_currentWebAppUrl);
            string appType = string.IsNullOrWhiteSpace(media?.Type) ? "webview" : media!.Type;

            ShowExecutionLock(
                "web",
                media?.Name ?? (_isGenericBrowserMode ? "Browser" : "Web App"),
                "",
                _currentWebAppUrl,
                "media",
                appType,
                MediaHeroVisual(media),
                MediaGridVisual(media));
            return true;
        }

        private bool ShowExecutionLockForCurrentSession()
        {
            if (_gameSessionActive && !string.IsNullOrWhiteSpace(_activeSessionGameId))
                return ShowExecutionLockForGame();

            if (!string.IsNullOrWhiteSpace(_mediaExeCurrentUrl) &&
                FindAliveMediaExeProcess(_mediaExeCurrentUrl, _mediaExeProcess) != null)
            {
                return ShowExecutionLockForMediaExe();
            }

            if (HasActiveWebAppWindow())
                return ShowExecutionLockForWebApp();

            if (_isStoreLauncherSession &&
                !_storePausedByDoorpi &&
                !IsStoreChildGameBlockingStoreControls() &&
                IsActiveStoreLauncherProcessAlive())
            {
                return ShowExecutionLockForStore();
            }

            return false;
        }

        private void RequestExecutionLockFromRuntime(string kind, string channel, string id, string url)
        {
            if (_executionLockWatchSuspended)
                return;

            if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _executionLockSuppressUntilUtcTicks))
                return;

            // Prioridade absoluta: se existe sessÃ£o de jogo ativa em primeiro plano lÃ³gico,
            // sempre usar o contexto do jogo (mesmo que o runtime candidate venha da loja).
            if (_gameSessionActive &&
                !string.IsNullOrWhiteSpace(_activeSessionGameId))
            {
                ShowExecutionLockForGame();
                return;
            }

            if (_executionLockActive)
                return;

            bool wantsGpuUpdater = string.Equals(kind, "gpuUpdater", StringComparison.OrdinalIgnoreCase) ||
                                   string.Equals(channel, "gpu", StringComparison.OrdinalIgnoreCase);
            if (wantsGpuUpdater && IsGpuUpdaterSessionActive())
            {
                ShowGpuUpdaterExecutionLock();
                return;
            }

            bool wantsGame = string.Equals(kind, "game", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(channel, "games", StringComparison.OrdinalIgnoreCase);
            bool wantsStore = string.Equals(kind, "store", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(channel, "stores", StringComparison.OrdinalIgnoreCase);
            bool wantsMedia = string.Equals(channel, "media", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(kind, "exe", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(kind, "web", StringComparison.OrdinalIgnoreCase);

            if (wantsGame &&
                _gameSessionActive &&
                !string.IsNullOrWhiteSpace(_activeSessionGameId))
            {
                ShowExecutionLockForGame();
                return;
            }

            if (wantsStore &&
                !(_gameSessionActive &&
                  string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase)) &&
                _isStoreLauncherSession &&
                !_storePausedByDoorpi &&
                !IsStoreChildGameBlockingStoreControls() &&
                IsActiveStoreLauncherProcessAlive())
            {
                ShowExecutionLockForStore();
                return;
            }

            if (wantsMedia)
            {
                if (string.Equals(kind, "web", StringComparison.OrdinalIgnoreCase) ||
                    (!string.IsNullOrWhiteSpace(url) &&
                     string.Equals(_currentWebAppUrl, url, StringComparison.OrdinalIgnoreCase)))
                {
                    if (ShowExecutionLockForWebApp()) return;
                }

                if (!string.IsNullOrWhiteSpace(url))
                {
                    var session = GetExecutableAppSession(url);
                    if (session != null)
                    {
                        ActivateExecutableAppSession(url);
                        if (ShowExecutionLockForMediaExe()) return;
                    }
                }

                if (!string.IsNullOrWhiteSpace(_mediaExeCurrentUrl) &&
                    FindAliveMediaExeProcess(_mediaExeCurrentUrl, _mediaExeProcess) != null &&
                    ShowExecutionLockForMediaExe())
                {
                    return;
                }
            }

            // Fallback resiliente: tenta a sessÃ£o ativa conhecida.
            ShowExecutionLockForCurrentSession();
        }

        private IntPtr ResolveCurrentGameWindow()
        {
            IntPtr hwnd = _currentGameHwnd;
            if (hwnd != IntPtr.Zero && (IsWindowVisible(hwnd) || IsIconic(hwnd)))
            {
                if (string.IsNullOrWhiteSpace(_lockedGameProcessName) ||
                    IsWindowOwnedByProcessName(hwnd, _lockedGameProcessName))
                {
                    return hwnd;
                }

                hwnd = IntPtr.Zero;
            }

            if (!string.IsNullOrWhiteSpace(_lockedGameProcessName))
            {
                foreach (var process in Process.GetProcessesByName(_lockedGameProcessName))
                {
                    try
                    {
                        hwnd = FindAnyWindowForProcess(process.Id);
                        if (hwnd == IntPtr.Zero) hwnd = process.MainWindowHandle;
                        if (hwnd != IntPtr.Zero)
                        {
                            _currentGameHwnd = hwnd;
                            return hwnd;
                        }
                    }
                    catch { }
                }
            }

            if (IsPendingLaunchProcessAlive())
            {
                try
                {
                    hwnd = FindAnyWindowForProcess(_pendingLaunchProcess!.Id);
                    if (hwnd == IntPtr.Zero) hwnd = _pendingLaunchProcess.MainWindowHandle;
                    if (hwnd != IntPtr.Zero) return hwnd;
                }
                catch { }
            }

            if (IsLastVisibleWindowStillValid())
                return _lastVisibleWindowBeforeMinimize;

            return IntPtr.Zero;
        }

        private bool IsWindowOwnedByProcessName(IntPtr hwnd, string processName)
        {
            if (hwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(processName))
                return false;

            try
            {
                GetWindowProcessId(hwnd, out uint pidRaw);
                if (pidRaw == 0) return false;

                using var process = Process.GetProcessById((int)pidRaw);
                return string.Equals(SafeProcessName(process), processName, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private async void RestoreExecutionLockSession()
        {
            // Capture the target before waiting for the controller release. Runtime
            // refreshes are allowed to update/clear the visible lock in the meantime.
            string kind = _executionLockKind;
            string id = _executionLockId;
            string url = _executionLockUrl;

            // Keep the execution lock in front until A/R2 is physically released.
            // Otherwise the release is delivered to the window being restored.
            await WaitForPrimaryControllerReleaseAsync();
            await Task.Delay(50);

            if (string.Equals(kind, "gpuUpdater", StringComparison.OrdinalIgnoreCase))
            {
                ResumeExecutionLockWatch();
                RestoreGpuUpdaterFromExecutionLock();
                return;
            }

            if (string.Equals(kind, "game", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(id))
            {
                var game = LoadGames().FirstOrDefault(g =>
                    string.Equals(g.LaunchUrl, id, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(g.Path, id, StringComparison.OrdinalIgnoreCase));

                if (TryGetHungCurrentGameWindow(out _))
                {
                    ShowHungGameRestorePrompt(game);
                    return;
                }

                // Do not let the Activated/runtime watchers rebuild EM EXECUCAO while
                // focus is being transferred. This mirrors the card restore path that
                // is already reliable after minimizing with the Xbox shortcut.
                Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks,
                    DateTime.UtcNow.AddSeconds(3).Ticks);
                SuspendExecutionLockWatch();
                ReleaseAllStuckKeys();
                EnsureCursorVisible();
                _mainScreenMouseVisible = true;

                var hwnd = ResolveCurrentGameWindow();
                if (hwnd != IntPtr.Zero)
                {
                    RestoreGameCleanly(hwnd);
                    _gameIsMinimized = false;
                    _gameIsRunningAndDoorpiHidden = true;
                    SendGameLaunchStatus("gameLaunchDone");
                    SendRuntimeSessionsToUI();
                    ResumeExecutionLockWatch();

                    if (game != null)
                        VerifyGameFocusOrPromptAsync(hwnd, game);
                }
                else
                {
                    _gameIsRunningAndDoorpiHidden = false;
                    SendGameLaunchStatus("gameLaunchDone");
                    SendRuntimeSessionsToUI();
                    ResumeExecutionLockWatch();
                    if (IsForegroundDoorpi())
                        ShowExecutionLockForGame();
                }
                return;
            }

            ResumeExecutionLockWatch();
            ClearExecutionLock();

            if (kind == "store")
            {
                ResumeStoreSession();
                return;
            }

            if (kind == "storeInstall")
            {
                RestoreStoreInstallFromExecutionLock();
                return;
            }

            if (kind == "web" && !string.IsNullOrWhiteSpace(url))
            {
                if (_webAppWindow != null &&
                    string.Equals(_currentWebAppUrl, url, StringComparison.OrdinalIgnoreCase))
                {
                    _webAppWindow.WindowState = WindowState.Maximized;
                    _webAppWindow.Activate();
                    _ytWebView?.Focus();
                    _ytWebView?.CoreWebView2?.ExecuteScriptAsync("window.focus();");
                    StartMediaControllerMode();
                    EnsureCursorVisible();
                    _mainScreenMouseVisible = true;
                    SendGameLaunchStatus("gameLaunchDone");
                    SendRuntimeSessionsToUI();
                }
                return;
            }

            if (kind == "exe" && !string.IsNullOrWhiteSpace(url))
            {
                var media = FindMediaAppByUrlOrId(url);
                var emulator = FindConfiguredEmulatorByExecutablePath(url);
                string mediaUrl = ResolveMediaExecutableUrl(media, url);
                ActivateExecutableAppSession(mediaUrl);
                _mediaExeCurrentUrl = mediaUrl;
                var executableSession = EnsureExecutableAppSession(mediaUrl);

                var aliveProcess = FindAliveMediaExeProcess(mediaUrl, executableSession.Process);
                string executablePath = ResolveMediaExecutablePath(media, mediaUrl);

                if (emulator != null)
                {
                    if (aliveProcess == null)
                    {
                        ForceFocus();
                        SendRuntimeSessionsToUI();
                        return;
                    }

                    executableSession.Process = aliveProcess;
                    var restoredEmulator = await WaitForMediaExeWindowAsync(
                        mediaUrl,
                        emulator.Name,
                        attempts: 20,
                        delayMs: 100,
                        allowNewWindowFallback: true);
                    if (restoredEmulator.Process != null)
                    {
                        aliveProcess = restoredEmulator.Process;
                        executableSession.Process = restoredEmulator.Process;
                    }

                    IntPtr emulatorHwnd = restoredEmulator.Hwnd;
                    if (emulatorHwnd == IntPtr.Zero)
                    {
                        foreach (var candidate in GetMediaExeProcessGroup(mediaUrl, aliveProcess))
                        {
                            emulatorHwnd = FindAnyWindowForProcess(candidate.Id);
                            if (emulatorHwnd != IntPtr.Zero) break;
                        }
                    }

                    if (emulatorHwnd != IntPtr.Zero)
                    {
                        if (IsIconic(emulatorHwnd)) ShowWindow(emulatorHwnd, 9);
                        ShowWindow(emulatorHwnd, 3);
                        FocusExternalWindow(emulatorHwnd);
                    }

                    executableSession.MouseModeRequested = false;
                    executableSession.MouseModeInitialized = true;
                    executableSession.GamepadDisabled = true;
                    executableSession.MouseInputTemporarilyDisabled = true;
                    executableSession.MouseModeActive = true;
                    executableSession.DoorpiSuspended = false;
                    executableSession.WatcherPaused = false;
                    int emulatorSessionId = NextExecutableAppSessionId(executableSession);

                    executableSession.WatcherCts?.Cancel();
                    executableSession.WatcherCts = new CancellationTokenSource();
                    StartMediaExeWatcher(aliveProcess, mediaUrl, emulator.Name, executableSession.WatcherCts.Token);
                    EnsureMediaExeShortcutThread(emulatorSessionId);
                    SendRuntimeSessionsToUI();
                    return;
                }

                HashSet<int>? baselineBeforeLaunch = null;
                if (aliveProcess == null && !string.IsNullOrWhiteSpace(executablePath))
                {
                    executableSession.AppWindowMaximized = false;
                    baselineBeforeLaunch = SnapshotProcessIds();
                    aliveProcess = StartMediaExecutable(mediaUrl);
                }

                if (aliveProcess != null)
                {
                    executableSession.Process = aliveProcess;
                    InitializeMediaExeProcessGroup(mediaUrl, aliveProcess, baselineBeforeLaunch, executablePath);

                    var restored = await RestoreMediaExeWindowWithFallbacksAsync(
                        mediaUrl,
                        emulator?.Name ?? media?.Name ?? Path.GetFileNameWithoutExtension(executablePath) ?? "Aplicativo");
                    if (restored.Process != null)
                    {
                        aliveProcess = restored.Process;
                        executableSession.Process = restored.Process;
                        try
                        {
                            var session = GetExecutableAppSession(mediaUrl);
                            session?.AddProcessGroupId(restored.Process.Id);
                        }
                        catch { }
                    }

                    var hwnd = restored.Hwnd;
                    if (hwnd != IntPtr.Zero)
                    {
                        if (IsIconic(hwnd)) ShowWindow(hwnd, 9);
                        if (!TryMaximizeConfirmedExecutableAppWindow(hwnd, executableSession))
                            FocusExternalWindow(hwnd);
                    }

                    InitializeMediaExeMouseModeForSession(executableSession, media);
                    executableSession.GamepadDisabled = !executableSession.MouseModeRequested;
                    executableSession.DoorpiSuspended = false;
                    executableSession.WatcherPaused = false;
                    int sessionId = NextExecutableAppSessionId(executableSession);

                    executableSession.WatcherCts?.Cancel();
                    executableSession.WatcherCts = new CancellationTokenSource();
                    StartMediaExeWatcher(
                        aliveProcess,
                        mediaUrl,
                        emulator?.Name ?? media?.Name ?? Path.GetFileNameWithoutExtension(executablePath) ?? "Aplicativo",
                        executableSession.WatcherCts.Token);

                    EnsureMediaExeShortcutThread(sessionId);

                    if (executableSession.MouseModeRequested)
                        StartMediaExeMouseModeForSession(sessionId, centerCursor: false);
                }
                return;
            }
        }

        private void CloseExecutionLockSession()
        {
            string kind = _executionLockKind;
            string id = _executionLockId;
            string url = _executionLockUrl;
            string channel = _executionLockChannel;
            string appType = _executionLockAppType;

            var configuredEmulator =
                string.Equals(appType, "emulator", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(kind, "exe", StringComparison.OrdinalIgnoreCase)
                    ? FindConfiguredEmulatorByExecutablePath(url)
                    : null;

            if (configuredEmulator != null)
            {
                string emulatorUrl = configuredEmulator.ExecutablePath;
                ActivateExecutableAppSession(emulatorUrl);
                var emulatorSession = GetExecutableAppSession(emulatorUrl);
                var emulatorProcess = FindAliveMediaExeProcess(emulatorUrl, emulatorSession?.Process);
                try { emulatorSession?.WatcherCts?.Cancel(); } catch { }
                try { KillMediaExeProcessTree(emulatorUrl, emulatorProcess ?? emulatorSession?.Process); } catch { }

                if (emulatorSession != null)
                    _executableAppSessions.TryRemove(emulatorSession.Key, out _);
                if (string.Equals(_activeExecutableAppSessionKey, emulatorSession?.Key, StringComparison.OrdinalIgnoreCase))
                    _activeExecutableAppSessionKey = "";

                ClearExecutionLock();
                ScheduleEmulatorLibraryReconcileAfterExternalMutation();
                ForceFocus();
                SendRuntimeSessionsToUI();
                return;
            }

            bool shouldCloseStoreChildGame =
                _gameSessionActive &&
                _storeChildGameActive &&
                string.Equals(_gameSessionParentKind, "store", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(_activeSessionGameId);

            if (shouldCloseStoreChildGame)
            {
                channel = "games";
                appType = "game";
                id = _activeSessionGameId;
                url = "";
            }

            if (string.Equals(kind, "gpuUpdater", StringComparison.OrdinalIgnoreCase))
            {
                ClearExecutionLock();
                CloseGpuUpdaterFromExecutionLock();
                return;
            }

            if (string.Equals(kind, "exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(appType, "exe", StringComparison.OrdinalIgnoreCase))
            {
                Interlocked.Exchange(ref _executionLockSuppressUntilUtcTicks,
                    DateTime.UtcNow.AddSeconds(3).Ticks);
            }

            ClearExecutionLock();

            if (string.Equals(kind, "storeInstall", StringComparison.OrdinalIgnoreCase))
            {
                CancelStoreInstall();
                return;
            }

            // Blindagem: sessÃ£o de jogo com pai Doorpi nunca pode ser fechada
            // por contexto de loja que tenha "vazado" para o lock atual.
            if (_gameSessionActive &&
                string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(_activeSessionGameId) &&
                !string.Equals(kind, "game", StringComparison.OrdinalIgnoreCase))
            {
                kind = "game";
                channel = "games";
                appType = "game";
                id = _activeSessionGameId;
                url = "";
            }

            CloseRunningItem(id, url, channel, appType);
        }


        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private void ReleaseAllStuckKeys()
        {
            try
            {
                byte[] keys =
                {
                    0x10, 0x11,             // Shift, Ctrl
                    0x1B, 0x0D, 0x08, 0x09  // Esc, Enter, Backspace, Tab
                };

                foreach (var vk in keys)
                {
                    if ((GetAsyncKeyState(vk) & 0x8000) != 0)
                    {
                        var input = new INPUT { type = INPUT_KEYBOARD };
                        input.U.ki = new KEYBDINPUT { wVk = vk, dwFlags = KEYEVENTF_KEYUP };
                        SendInputs(new[] { input });
                    }
                }
            }
            catch { }
        }
        private bool IsForegroundStealer(int gamePid)
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero) return true; // Sem janela focada, recupera o foco pro jogo

                if (foreground == GetShellWindow()) return true;

                var doorpi = _mainWindowHandle;
                if (doorpi != IntPtr.Zero && foreground == doorpi) return false;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0) return true;
                if (pidRaw == gamePid) return false; // O prÃ³prio jogo estÃ¡ focado

                var process = Process.GetProcessById((int)pidRaw);
                string name = SafeProcessName(process).ToLowerInvariant();

                // 1. Desktop / Barra de tarefas / Explorador de arquivos
                if (_shellProcessNames.Contains(name)) return true;

                // 2. Processos conhecidos de Overlays e Launchers que costumam roubar foco no boot
                var knownStealers = new HashSet<string>
                {
                    "steam", "steamwebhelper", "epicgameslauncher", "epicwebhelper",
                    "eosoverlayrenderer", "gameoverlayui",
                    "galaxyclient", "goggalaxy", "redprelauncher", "2klauncher", "t2gp"
                };

                if (knownStealers.Contains(name) || IsEpicMaintenanceProcess(name)) return true;

                // Qualquer outro processo (Discord, Chrome, etc.) assume-se Alt+Tab intencional do usuÃ¡rio
                return false;
            }
            catch { return false; }
        }
        private void SendDoorpiToBackground()
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (!_gameSessionActive) return;
                if (this.Topmost) this.Topmost = false;

                SetWindowPos(_mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                ScheduleGameplayBackgroundMode();
            });
        }
        private static int SafeProcessId(Process? process)
        {
            try { return process?.Id ?? 0; } catch { return 0; }
        }

        private static bool SafeHasExited(Process process)
        {
            try { return process.HasExited; } catch { return true; }
        }

        private static string GetDirectGameExePath(GameModel game)
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(game.LaunchCommand))
                {
                    string configuredExecutable = LaunchCommand.ExecutablePathOrName(game.LaunchCommand);
                    if (!string.IsNullOrWhiteSpace(configuredExecutable) && File.Exists(configuredExecutable))
                        return Path.GetFullPath(configuredExecutable);
                }

                if (!string.IsNullOrWhiteSpace(game.Path) && File.Exists(game.Path))
                    return Path.GetFullPath(game.Path);

                if (!string.IsNullOrWhiteSpace(game.LaunchUrl) &&
                    game.LaunchUrl.StartsWith("riot:", StringComparison.OrdinalIgnoreCase))
                {
                    return "";
                }
            }
            catch { }
            return "";
        }

        private static string[] BuildGameNameTokens(GameModel game)
        {
            var stop = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "the", "and", "for", "with", "edition", "deluxe", "ultimate", "demo",
                "remaster", "remastered", "definitive", "standard", "windows", "game"
            };

            string configuredExecutable = LaunchCommand.ExecutablePathOrName(game.LaunchCommand);
            var raw = $"{game.Name} {Path.GetFileNameWithoutExtension(game.Path ?? "")} {Path.GetFileNameWithoutExtension(configuredExecutable)}";
            return Regex.Replace(raw, @"[^\p{L}\p{Nd}]+", " ")
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(t => t.Length >= 3 && !stop.Contains(t))
                .Select(t => t.ToLowerInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(8)
                .ToArray();
        }

        private GameWindowCandidate? FindBestGameWindowCandidate(GameLaunchMonitorContext context)
        {
            GameWindowCandidate? best = null;

            foreach (var hWnd in EnumerateTopLevelWindows())
            {
                GetWindowProcessId(hWnd, out var pidRaw);
                var pid = (int)pidRaw;
                if (pid <= 0 || pid == Environment.ProcessId) continue;

                Process process;
                try { process = Process.GetProcessById(pid); }
                catch { continue; }

                var score = ScoreGameWindowCandidate(context, process, hWnd);
                if (score < 35) continue;

                var candidate = new GameWindowCandidate
                {
                    Hwnd = hWnd,
                    ProcessId = pid,
                    ProcessName = SafeProcessName(process),
                    Score = score
                };

                if (best == null || candidate.Score > best.Score)
                    best = candidate;
            }

            return best;
        }

        private GameWindowCandidate? FindAlreadyRunningGameWindow(GameModel game)
        {
            string directExePath = GetDirectGameExePath(game);

            if (!string.IsNullOrWhiteSpace(directExePath) && File.Exists(directExePath))
            {
                string directProcessName = Path.GetFileNameWithoutExtension(directExePath);
                foreach (var process in Process.GetProcessesByName(directProcessName))
                {
                    try
                    {
                        string processPath = SafeProcessPath(process);
                        if (!string.IsNullOrWhiteSpace(processPath) && !PathsEqual(processPath, directExePath))
                            continue;

                        IntPtr hwnd = FindAnyWindowForProcess(process.Id);
                        if (hwnd == IntPtr.Zero) hwnd = process.MainWindowHandle;
                        if (hwnd == IntPtr.Zero) continue;

                        return new GameWindowCandidate
                        {
                            Hwnd = hwnd,
                            ProcessId = process.Id,
                            ProcessName = SafeProcessName(process),
                            Score = 250
                        };
                    }
                    catch { }
                }
            }

            var context = new GameLaunchMonitorContext
            {
                Game = game,
                BaselineProcessIds = SnapshotProcessIds(),
                LaunchedProcess = null,
                LaunchedProcessId = 0,
                DirectExePath = directExePath,
                NameTokens = BuildGameNameTokens(game),
                StartedUtc = DateTime.UtcNow
            };

            var candidate = FindBestGameWindowCandidate(context);
            return candidate?.Score >= 80 ? candidate : null;
        }

        private bool TryAdoptAlreadyRunningGame(GameModel game, string gameId)
        {
            if (SaveStore.Get(SaveKey(game)) != null) return false;
            var candidate = FindAlreadyRunningGameWindow(game);
            if (candidate == null || candidate.Hwnd == IntPtr.Zero)
                return false;

            bool bindToActiveStoreContext = IsGameOwnedByActiveStore(game);

            _gameSessionActive = true;
            _gameIsMinimized = false;
            _gameIsRunningAndDoorpiHidden = true;
            _currentGameHwnd = candidate.Hwnd;
            _currentLauncherHwnd = IntPtr.Zero;
            _lastVisibleWindowBeforeMinimize = candidate.Hwnd;
            _pendingLaunchProcess = null;
            _lockedGameProcessName = candidate.ProcessName;
            _activeSessionGameId = gameId;
            _activeSessionGameName = game.Name;
            _gameSessionParentKind = bindToActiveStoreContext ? "store" : "doorpi";
            _forceDoorpiReturnOnGameClose = !bindToActiveStoreContext;
            _storeChildGameActive = bindToActiveStoreContext;
            _storeChildGameStoreId = bindToActiveStoreContext ? (_activeStoreId ?? "") : "";
            _storeChildGameId = bindToActiveStoreContext ? gameId : "";
            StartActiveSessionClock(confirmed: true);
            DelayGameMinimizeAvailability();

            if (bindToActiveStoreContext)
            {
                MarkStoreChildGameAsPlayed(game, gameId);
                _storeMouseModeActive = false;
                _storePausedByDoorpi = false;
                ClearStorePendingChildWindows();
                _storeMinimizeState = StoreMinimizeState.StoreChildGameValid;
                _storeAttachedProcessIds.Add(candidate.ProcessId);
                _storeAttachedWindowHandles.Add(candidate.Hwnd);
                CaptureStoreAttachedSessionArtifacts();
            }

            lock (_gameLaunchMonitorLock)
            {
                _gameLaunchMonitorCts?.Cancel();
                _gameLaunchMonitorCts?.Dispose();
                _gameLaunchMonitorCts = new CancellationTokenSource();
                _launchAnimationStartedUtc = DateTime.UtcNow.AddMilliseconds(-MINIMUM_LAUNCH_ANIMATION_MS);

                if (bindToActiveStoreContext)
                {
                    _ = Task.Run(() => MonitorStoreChildGameAsync(game, candidate.ProcessName, _gameLaunchMonitorCts.Token));
                }
                else
                {
                    var snapshot = SnapshotVisibleWindows();
                    snapshot.Remove(candidate.Hwnd);
                    _ = Task.Run(() => MonitorGameLaunchAsync(game, snapshot, SnapshotProcessIds(), null, _gameLaunchMonitorCts.Token));
                }
            }

            RestoreGameCleanly(candidate.Hwnd);
            SendGameLaunchStatus("gameLaunchDone");
            VerifyGameFocusOrPromptAsync(candidate.Hwnd, game);
            DiscordRpcManager.Instance.UpdateState("game", game.Name);
            SendRuntimeSessionsToUI();
            return true;
        }

        private List<IntPtr> EnumerateTopLevelWindows()
        {
            var windows = new List<IntPtr>();
            var shell = GetShellWindow();
            var doorpi = _mainWindowHandle;

            EnumWindows((hWnd, _) =>
            {
                if (hWnd == IntPtr.Zero || hWnd == shell || hWnd == doorpi) return true;
                if (!IsWindowVisible(hWnd)) return true;
                windows.Add(hWnd);
                return true;
            }, IntPtr.Zero);

            return windows;
        }

        private int ScoreGameWindowCandidate(GameLaunchMonitorContext context, Process process, IntPtr hWnd)
        {
            var processName = SafeProcessName(process);
            if (string.IsNullOrWhiteSpace(processName)) return 0;
            if (ShouldAlwaysIgnoreGameWindowProcess(process)) return 0;
            if (ShouldIgnoreSteamAccountSelectionWindow(process)) return 0;
            if (!IsPotentialGameWindow(hWnd)) return 0;

            var score = 0;
            var pid = SafeProcessId(process);
            var title = GetWindowTitle(hWnd);
            var exePath = SafeProcessPath(process);
            var exeName = Path.GetFileNameWithoutExtension(exePath);
            var haystack = $"{processName} {exeName} {title} {exePath}".ToLowerInvariant();
            if (HasIgnoredGameWindowNameFragment(title)) return 0;

            if (!GetWindowRect(hWnd, out RECT rect)) return 0;
            int screenW = (int)System.Windows.SystemParameters.PrimaryScreenWidth;
            int screenH = (int)System.Windows.SystemParameters.PrimaryScreenHeight;
            double coverage = screenW > 0 && screenH > 0
                ? (double)(rect.Width * rect.Height) / (double)(screenW * screenH)
                : 0;
            bool foregroundOwned = GetForegroundWindow() == hWnd;
            bool cursorHidden = foregroundOwned && IsSystemCursorHidden();
            bool smallWindow = coverage < 0.18 || rect.Width < 520 || rect.Height < 320;
            long workingSetMb = 0;
            bool strongNameSignal = false;
            bool knownGamePathSignal = false;
            bool baselineProcess = context.BaselineProcessIds.Contains(pid);

            // 1. Origem do Processo (O Jogo ser um processo NOVO Ã© a maior pista de todas)
            if (pid == context.LaunchedProcessId) score += 50;
            if (!baselineProcess) score += 40;
            if (context.SeenCandidatePids.Contains(pid)) score += 15;

            // 2. Caminho Direto
            if (!string.IsNullOrWhiteSpace(context.DirectExePath) && !string.IsNullOrWhiteSpace(exePath))
            {
                if (PathsEqual(context.DirectExePath, exePath))
                {
                    score += 150;
                    knownGamePathSignal = true;
                }
                else
                {
                    var gameDir = Path.GetDirectoryName(context.DirectExePath) ?? "";
                    if (!string.IsNullOrWhiteSpace(gameDir) && exePath.StartsWith(gameDir, StringComparison.OrdinalIgnoreCase))
                    {
                        score += 60;
                        knownGamePathSignal = true;
                    }
                }
            }

            // 3. HEURÃSTICA INTELIGENTE (Resolve o problema do "Dandara" e do "Witcher")
            string firstToken = context.NameTokens.FirstOrDefault() ?? "";
            if (!string.IsNullOrEmpty(firstToken))
            {
                // O nome do executÃ¡vel COMEÃ‡A com a primeira palavra do jogo? BÃ´nus GIGANTE!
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

                // O tÃ­tulo da janela tem a primeira palavra do jogo?
                if (title.Contains(firstToken, StringComparison.OrdinalIgnoreCase))
                {
                    score += 35;
                    strongNameSignal = true;
                }
            }

            // TÃ­tulo Exato 100%
            if (!string.IsNullOrWhiteSpace(title) && string.Equals(title, context.Game.Name, StringComparison.OrdinalIgnoreCase))
            {
                score += 80;
                strongNameSignal = true;
            }

            // Tokens Normais (Procurando outras palavras soltas)
            int tokenMatches = context.NameTokens.Count(t => haystack.Contains(t, StringComparison.OrdinalIgnoreCase));
            score += tokenMatches * 20;
            if (tokenMatches >= Math.Min(2, Math.Max(1, context.NameTokens.Length)))
            {
                score += 35;
                strongNameSignal = true;
            }

            // 4. BÃ´nus por Ser uma Janela Real e Pesada
            if (!string.IsNullOrWhiteSpace(title)) score += 10;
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
                if (workingSetMb > 800) score += 35; // Jogos pesados consomem RAM
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception) { }
            catch { }

            bool directPathMatch =
                !string.IsNullOrWhiteSpace(context.DirectExePath) &&
                !string.IsNullOrWhiteSpace(exePath) &&
                PathsEqual(context.DirectExePath, exePath);
            if (baselineProcess &&
                pid != context.LaunchedProcessId &&
                !strongNameSignal &&
                !knownGamePathSignal &&
                !directPathMatch)
            {
                return 0;
            }

            bool trustedSmallWindow =
                strongNameSignal &&
                (workingSetMb >= 180 ||
                 foregroundOwned ||
                 cursorHidden ||
                 pid == context.LaunchedProcessId ||
                 directPathMatch);

            if (smallWindow && !trustedSmallWindow)
                return 0;

            if (smallWindow && score < 95)
                return 0;

            return Math.Max(0, score);
        }

        private static bool PathsEqual(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetFullPath(a).TrimEnd('\\'),
                    Path.GetFullPath(b).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string SafeProcessName(Process process)
        {
            try { return process.ProcessName ?? ""; } catch { return ""; }
        }

        private static string SafeProcessPath(Process process)
        {
            try { return process.MainModule?.FileName ?? ""; }
            catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception) { return ""; }
            catch { return ""; }
        }

        private static string GetWindowTitle(IntPtr hWnd)
        {
            try
            {
                var length = Math.Max(GetWindowTextLength(hWnd), 0);
                var builder = new System.Text.StringBuilder(length + 1);
                _ = GetWindowText(hWnd, builder, builder.Capacity);
                return builder.ToString();
            }
            catch { return ""; }
        }

        private bool IsForegroundOwnedByProcess(int processId)
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero) return false;
                GetWindowProcessId(foreground, out var foregroundPid);
                return foregroundPid == processId;
            }
            catch { return false; }
        }

        private bool IsForegroundDesktopOrShell()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero || foreground == GetShellWindow()) return true;

                var doorpi = _mainWindowHandle;
                if (doorpi != IntPtr.Zero && foreground == doorpi) return false;

                GetWindowProcessId(foreground, out var pidRaw);
                if (pidRaw == 0) return true;

                try
                {
                    var process = Process.GetProcessById((int)pidRaw);
                    return _shellProcessNames.Contains(SafeProcessName(process));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)
                {

                    return false;
                }
            }
            catch { return true; }
        }
        private void RestoreGameCleanly(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;

            // 1. Tira o Doorpi do modo "Sempre no topo"
            if (this.Topmost) this.Topmost = false;

            // 2. Doorpi vai pra trÃ¡s sem roubar o foco (HWND_NOTOPMOST)
            SetWindowPos(_mainWindowHandle, HWND_NOTOPMOST, 0, 0, 0, 0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

            // 3. Restaura o jogo de forma limpa e padrÃ£o do Windows
            if (IsIconic(hwnd)) ShowWindow(hwnd, 9); // SW_RESTORE
            else ShowWindow(hwnd, 5);                // SW_SHOW

            // 4. Puxa o foco
            SwitchToThisWindow(hwnd, true);
            SetForegroundWindow(hwnd);
            BringWindowToTop(hwnd);
            ScheduleGameplayBackgroundMode();
        }

        private void FocusExternalWindow(IntPtr hWnd)
        {
            if (hWnd == IntPtr.Zero) return;
            try
            {
                if (IsIconic(hWnd)) ShowWindow(hWnd, 9); // SW_RESTORE
                else ShowWindow(hWnd, 5);
                BringWindowToTop(hWnd);
                SwitchToThisWindow(hWnd, true);
                SetForegroundWindow(hWnd);
            }
            catch { }
        }

        private void OpenInBrowser(string url)
        {
            Process? proc = null;
            try
            {
                proc = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex) { Debug.WriteLine($"[OpenInBrowser] Erro: {ex.Message}"); }

            if (proc != null) WatchAndRefocus(proc);
        }

        // ========================= STEAM =========================

        private List<InstalledApp> GetSteamGames(bool includeIcons = true)
        {
            var list = new List<InstalledApp>();
            try
            {
                string steamPath = GetSteamInstallPath();
                if (steamPath.Length > 0)
                {
                    foreach (string libraryPath in GetSteamLibraries(steamPath))
                    {
                        string appsPath = Path.Combine(libraryPath, "steamapps");
                        if (!Directory.Exists(appsPath)) continue;

                        foreach (var acfFile in Directory.GetFiles(appsPath, "appmanifest_*.acf"))
                        {
                            var acfContent = File.ReadAllText(acfFile);
                            string name = Regex.Match(acfContent, @"""name""\s+""([^""]+)""").Groups[1].Value;
                            string appId = Regex.Match(acfContent, @"""appid""\s+""([^""]+)""").Groups[1].Value;
                            string installDir = Regex.Match(acfContent, @"""installdir""\s+""([^""]+)""").Groups[1].Value;

                            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(appId)) continue;

                            string iconBase64 = "";
                            string gameFolder = GetSteamGameInstallPath(appsPath, installDir);
                            if (StorageUninstallEvidence.HasNoInstallFiles(gameFolder)) continue;

                            string iconHash = Regex.Match(acfContent, @"""(?:clienticon|icon)""\s+""([a-fA-F0-9]+)""").Groups[1].Value;
                            if (includeIcons && !string.IsNullOrEmpty(iconHash))
                            {
                                string icoPath = Path.Combine(steamPath, "steam", "games", $"{iconHash}.ico");
                                if (File.Exists(icoPath)) iconBase64 = GetCachedIcon(icoPath);
                            }

                            if (includeIcons && string.IsNullOrEmpty(iconBase64))
                            {
                                string libraryCachePath = Path.Combine(steamPath, "appcache", "librarycache", $"{appId}_icon.jpg");
                                if (File.Exists(libraryCachePath))
                                    iconBase64 = GetCachedImageAsPngBase64(libraryCachePath);
                            }

                            if (includeIcons && string.IsNullOrEmpty(iconBase64))
                            {
                                string libraryCacheFolder = Path.Combine(steamPath, "appcache", "librarycache", appId);
                                string[] preferredAssets =
                                {
                                    "library_600x900.jpg",
                                    "header.jpg",
                                    "logo.png"
                                };

                                foreach (var asset in preferredAssets)
                                {
                                    string assetPath = Path.Combine(libraryCacheFolder, asset);
                                    if (!File.Exists(assetPath)) continue;
                                    iconBase64 = GetCachedImageAsPngBase64(assetPath);
                                    if (!string.IsNullOrEmpty(iconBase64)) break;
                                }

                                if (string.IsNullOrEmpty(iconBase64) && Directory.Exists(libraryCacheFolder))
                                {
                                    string? fallbackAsset = Directory.EnumerateFiles(libraryCacheFolder, "*.*", SearchOption.TopDirectoryOnly)
                                        .Where(path => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                                                       path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                                                       path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase))
                                        .OrderByDescending(path =>
                                            Path.GetFileName(path).Contains("library", StringComparison.OrdinalIgnoreCase) ? 3 :
                                            Path.GetFileName(path).Contains("header", StringComparison.OrdinalIgnoreCase) ? 2 :
                                            Path.GetFileName(path).Contains("logo", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                                        .ThenByDescending(path =>
                                        {
                                            try { return new FileInfo(path).Length; }
                                            catch { return 0; }
                                        })
                                        .FirstOrDefault();
                                    if (!string.IsNullOrEmpty(fallbackAsset))
                                        iconBase64 = GetCachedImageAsPngBase64(fallbackAsset);
                                }
                            }

                            list.Add(new InstalledApp
                            {
                                Name = name,
                                LaunchUrl = $"steam://run/{appId}",
                                Path = Directory.Exists(gameFolder) ? gameFolder : appId,
                                IconBase64 = iconBase64,
                                Source = "Steam"
                            });
                        }
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine("Erro Steam: " + ex.Message); }
            return list;
        }
        // ========================= RIOT GAMES =========================

        private static bool IsRiotClientCatalogEntry(string displayName, string registryName, string commandOrProduct)
        {
            return displayName.Equals("Riot Client", StringComparison.OrdinalIgnoreCase) ||
                   registryName.Equals("Riot Client", StringComparison.OrdinalIgnoreCase) ||
                   commandOrProduct.Equals("riot_client", StringComparison.OrdinalIgnoreCase) ||
                   commandOrProduct.Equals("-product=riot_client", StringComparison.OrdinalIgnoreCase) ||
                   commandOrProduct.Equals("--launch-product=riot_client", StringComparison.OrdinalIgnoreCase) ||
                   commandOrProduct.Equals("--uninstall-product=riot_client", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseRiotGameRegistryName(string registryName, out string product, out string patchline)
        {
            product = "";
            patchline = "live";
            const string prefix = "Riot Game ";
            if (string.IsNullOrWhiteSpace(registryName) ||
                !registryName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return false;

            string raw = registryName[prefix.Length..].Trim();
            if (string.IsNullOrWhiteSpace(raw)) return false;

            int dot = raw.IndexOf('.');
            product = dot > 0 ? raw[..dot] : raw;
            patchline = dot > 0 && dot < raw.Length - 1 ? raw[(dot + 1)..] : "live";
            return !string.IsNullOrWhiteSpace(product) &&
                   !IsRiotClientCatalogEntry("", registryName, product);
        }

        private static string RiotDisplayNameFromProduct(string product, string displayName)
        {
            if (!string.IsNullOrWhiteSpace(displayName) &&
                !displayName.StartsWith("Riot Game ", StringComparison.OrdinalIgnoreCase))
                return displayName.Trim();

            return product switch
            {
                "league_of_legends" => "League of Legends",
                "teamfighttactics" => "Teamfight Tactics",
                "valorant" => "VALORANT",
                _ => Regex.Replace(product.Replace('_', ' '), @"\b\p{Ll}", m => m.Value.ToUpperInvariant()).Trim()
            };
        }

        private bool TryResolveRiotGameLaunch(
            string registryName,
            string displayName,
            string uninstallString,
            out string product,
            out string patchline)
        {
            if (TryParseRiotGameRegistryName(registryName, out product, out patchline) &&
                Regex.IsMatch(product, @"^[a-z0-9_]+$", RegexOptions.IgnoreCase))
            {
                product = product.ToLowerInvariant();
                patchline = patchline.ToLowerInvariant();
                return true;
            }

            product = "";
            patchline = "live";
            string command = uninstallString ?? "";
            var productMatch = Regex.Match(
                command,
                "--(?:uninstall|launch)-product(?:=|\\s+)(?<product>[^\\s\\\"]+)",
                RegexOptions.IgnoreCase);
            if (productMatch.Success)
            {
                product = productMatch.Groups["product"].Value.Trim('"', ' ');
                var patchlineMatch = Regex.Match(
                    command,
                    "--(?:uninstall|launch)-patchline(?:=|\\s+)(?<patchline>[^\\s\\\"]+)",
                    RegexOptions.IgnoreCase);
                if (patchlineMatch.Success)
                    patchline = patchlineMatch.Groups["patchline"].Value.Trim('"', ' ');
            }
            else
            {
                string identity = NormalizeGameName($"{registryName} {displayName}");
                product = identity.Contains("valorant", StringComparison.OrdinalIgnoreCase) ? "valorant"
                    : identity.Contains("leagueoflegends", StringComparison.OrdinalIgnoreCase) ? "league_of_legends"
                    : identity.Contains("teamfighttactics", StringComparison.OrdinalIgnoreCase) ? "teamfighttactics"
                    : identity.Contains("legendsofruneterra", StringComparison.OrdinalIgnoreCase) ? "legendsof_runeterra"
                    : identity.Contains("2xko", StringComparison.OrdinalIgnoreCase) ? "2xko"
                    : "";
            }

            product = product.ToLowerInvariant();
            patchline = patchline.ToLowerInvariant();
            return !string.IsNullOrWhiteSpace(product) &&
                !IsRiotClientCatalogEntry(displayName, registryName, product);
        }

        private List<(string Product, string Patchline, string IconPath, string MarkerPath)> GetRiotMetadataGames()
        {
            var games = new List<(string Product, string Patchline, string IconPath, string MarkerPath)>();
            try
            {
                string metadataRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "Riot Games", "Metadata");
                if (!Directory.Exists(metadataRoot)) return games;

                foreach (string directory in Directory.EnumerateDirectories(metadataRoot))
                {
                    string id = Path.GetFileName(directory).Trim();
                    int separator = id.IndexOf('.');
                    if (separator <= 0 || separator == id.Length - 1) continue;

                    string product = id[..separator].Trim().ToLowerInvariant();
                    string patchline = id[(separator + 1)..].Trim().ToLowerInvariant();
                    string markerPath = Path.Combine(directory, $"{id}.product_settings.yaml");
                    if (!File.Exists(markerPath) ||
                        product is "riot_client" or "riotclient" ||
                        !Regex.IsMatch(product, @"^[a-z0-9_]+$", RegexOptions.IgnoreCase))
                        continue;

                    games.Add((
                        product,
                        string.IsNullOrWhiteSpace(patchline) ? "live" : patchline,
                        Path.Combine(directory, $"{id}.ico"),
                        markerPath));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("RiotMetadata: " + ex.Message);
            }

            // Um produto pode registrar live e PBE. O modal mostra uma entrada por
            // jogo e prioriza a instalaÃ§Ã£o live, sem duplicar o mesmo tÃ­tulo.
            return games
                .GroupBy(game => game.Product, StringComparer.OrdinalIgnoreCase)
                .Select(group => group
                    .OrderBy(game => game.Patchline.Equals("live", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                    .First())
                .ToList();
        }

        private HashSet<string> GetRiotFingerprint()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var paths = new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                        foreach (var rel in paths)
                        {
                            using var key = baseKey.OpenSubKey(rel);
                            if (key == null) continue;
                            foreach (var name in key.GetSubKeyNames())
                            {
                                using var sub = key.OpenSubKey(name);
                                if (sub == null) continue;

                                string displayName = sub.GetValue("DisplayName") as string ?? "";
                                string uninstallString = sub.GetValue("UninstallString") as string ?? "";

                                if (TryResolveRiotGameLaunch(name, displayName, uninstallString, out var productFromName, out var patchlineFromName))
                                {
                                    keys.Add($"Riot Game {productFromName}.{patchlineFromName}");
                                }
                            }
                        }
                    }
            }
            catch (Exception ex) { Debug.WriteLine("RiotFingerprint: " + ex.Message); }

            foreach (var metadataGame in GetRiotMetadataGames())
            {
                try
                {
                    var marker = new FileInfo(metadataGame.MarkerPath);
                    keys.Add($"Riot Metadata {metadataGame.Product}.{metadataGame.Patchline}|{marker.LastWriteTimeUtc.Ticks}|{marker.Length}");
                }
                catch { }
            }

            return keys;
        }

        private List<InstalledApp> GetRiotGames()
        {
            var list = new List<InstalledApp>();
            try
            {
                var paths = new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" };
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                    foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                        foreach (var rel in paths)
                        {
                            using var key = baseKey.OpenSubKey(rel);
                            if (key == null) continue;
                            foreach (var name in key.GetSubKeyNames())
                            {
                                using var sub = key.OpenSubKey(name);
                                if (sub == null) continue;

                                string displayName = sub.GetValue("DisplayName") as string ?? "";
                                string uninstallString = sub.GetValue("UninstallString") as string ?? "";
                                string displayIcon = sub.GetValue("DisplayIcon") as string ?? "";

                                if (!TryResolveRiotGameLaunch(name, displayName, uninstallString, out var product, out var patchline))
                                    continue;

                                string? riotExe = ResolveRiotExe();
                                if (string.IsNullOrWhiteSpace(riotExe)) continue;

                                string iconBase64 = "";
                                string cleanIconPath = displayIcon.Split(',')[0].Replace("\"", "").Trim();
                                if (File.Exists(cleanIconPath)) iconBase64 = GetCachedIcon(cleanIconPath);
                                else if (File.Exists(riotExe)) iconBase64 = GetCachedIcon(riotExe);

                                list.Add(new InstalledApp
                                {
                                    Name = RiotDisplayNameFromProduct(product, displayName),
                                    LaunchUrl = $"riot:{riotExe} --launch-product={product} --launch-patchline={patchline}",
                                    Path = product,
                                    Source = "Riot",
                                    IconBase64 = iconBase64
                                });
                            }
                        }
                    }
            }
            catch (Exception ex) { Debug.WriteLine("Erro Riot: " + ex.Message); }

            // As instalaÃ§Ãµes modernas da Riot registram os jogos em ProgramData,
            // nÃ£o em Uninstall. Esse Ã© o mesmo catÃ¡logo que o Riot Client usa.
            string? riotExeFromMetadata = ResolveRiotExe();
            if (!string.IsNullOrWhiteSpace(riotExeFromMetadata))
            {
                foreach (var metadataGame in GetRiotMetadataGames())
                {
                    string launchUrl = $"riot:{riotExeFromMetadata} --launch-product={metadataGame.Product} --launch-patchline={metadataGame.Patchline}";
                    if (list.Any(app => string.Equals(app.LaunchUrl, launchUrl, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    string iconBase64 = File.Exists(metadataGame.IconPath)
                        ? GetCachedIcon(metadataGame.IconPath)
                        : GetCachedIcon(riotExeFromMetadata);
                    list.Add(new InstalledApp
                    {
                        Name = RiotDisplayNameFromProduct(metadataGame.Product, ""),
                        LaunchUrl = launchUrl,
                        Path = metadataGame.Product,
                        Source = "Riot",
                        IconBase64 = iconBase64
                    });
                }
            }

            // Garante que nÃ£o duplique (caso exista no LocalMachine e no CurrentUser simultaneamente)
            return list.GroupBy(a => a.LaunchUrl, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }
        // ========================= EPIC =========================

        private List<InstalledApp> GetEpicGames(bool includeIcons = true)
            => ReadEpicGames(EpicInstallations.Inventory, Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests"), includeIcons);

        private List<InstalledApp> ReadEpicGames(string inventory, string manifestPath, bool includeIcons)
        {
            var list = new List<InstalledApp>();
            if (File.Exists(inventory))
            {
                // Reconciliation may remove games, so only return a complete snapshot.
                list.AddRange(EpicInstallations.Read(inventory).Select(game => new InstalledApp
                {
                    Name = game.Name,
                    Path = game.Executable.Length > 0 ? game.Executable : game.Artifact,
                    LaunchUrl = game.LaunchUrl,
                    IconBase64 = includeIcons && game.Executable.Length > 0 ? GetCachedIcon(game.Executable) : "",
                    Source = "Epic"
                }));
            }

            if (!Directory.Exists(manifestPath)) return list;

            foreach (var file in Directory.GetFiles(manifestPath, "*.item"))
            {
                var json = File.ReadAllText(file);
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;

                string name = root.GetProperty("DisplayName").GetString() ?? "";
                string appName = root.GetProperty("AppName").GetString() ?? "";
                string namespaceStr = root.GetProperty("CatalogNamespace").GetString() ?? "";
                string catalogItemId = root.GetProperty("CatalogItemId").GetString() ?? "";
                string url = "com.epicgames.launcher://apps/" + Uri.EscapeDataString($"{namespaceStr}:{catalogItemId}:{appName}") + "?action=launch&silent=true";
                if (list.Any(game => game.LaunchUrl.Equals(url, StringComparison.OrdinalIgnoreCase))) continue;
                string installLocation = root.GetProperty("InstallLocation").GetString() ?? "";
                string launchExe = root.TryGetProperty("LaunchExecutable", out var exeProp)
                                            ? exeProp.GetString() ?? "" : "";
                string exePath = !string.IsNullOrEmpty(installLocation) && !string.IsNullOrEmpty(launchExe)
                    ? Path.Combine(installLocation, launchExe)
                    : "";

                string iconBase64 = "";
                if (includeIcons && !string.IsNullOrEmpty(installLocation) && !string.IsNullOrEmpty(launchExe))
                {
                    if (File.Exists(exePath)) iconBase64 = GetCachedIcon(exePath);
                }

                list.Add(new InstalledApp
                {
                    Name = name,
                    LaunchUrl = url,
                    Path = File.Exists(exePath) ? exePath : appName,
                    IconBase64 = iconBase64,
                    Source = "Epic"
                });
            }
            return list;
        }

        // ========================= GOG =========================

        private List<InstalledApp> GetGOGGames(bool includeIcons = true)
        {
            var list = new List<InstalledApp>();
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\Games");
                if (key == null) return list;

                foreach (var subKeyName in key.GetSubKeyNames())
                {
                    using var gameKey = key.OpenSubKey(subKeyName);
                    if (gameKey == null) continue;

                    string name = gameKey.GetValue("gameName") as string ?? "";
                    if (string.IsNullOrWhiteSpace(name))
                        name = gameKey.GetValue("name") as string ?? subKeyName;
                    string folderPath = (gameKey.GetValue("path") as string ?? "").Replace("\"", "").Trim();
                    string finalPath = "";

                    if (!string.IsNullOrEmpty(folderPath) && Directory.Exists(folderPath))
                    {
                        var shortcuts = Directory.GetFiles(folderPath, "*.lnk", SearchOption.TopDirectoryOnly)
                            .Where(f => {
                                string fn = Path.GetFileName(f).ToLower();
                                return !fn.Contains("galaxy") && !fn.Contains("uninstall") &&
                                       !fn.Contains("manual") && !fn.Contains("support");
                            }).ToList();

                        if (shortcuts.Count > 0)
                        {
                            finalPath = shortcuts.FirstOrDefault(s =>
                                Path.GetFileName(s).StartsWith("Launch", StringComparison.OrdinalIgnoreCase))
                                ?? shortcuts.First();
                        }
                    }

                    if (string.IsNullOrEmpty(finalPath))
                    {
                        string exePath = (gameKey.GetValue("launchCommand") as string ??
                                          gameKey.GetValue("exe") as string ??
                                          gameKey.GetValue("EXE") as string ?? "")
                                          .Replace("\"", "").Trim();

                        if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath) &&
                            !exePath.Contains("unins", StringComparison.OrdinalIgnoreCase))
                            finalPath = exePath;
                    }

                    if (!string.IsNullOrEmpty(finalPath))
                    {
                        list.Add(new InstalledApp
                        {
                            Name = name,
                            LaunchUrl = $"goggalaxy://launch/{subKeyName}",
                            Path = finalPath,
                            Source = "GOG",
                            IconBase64 = includeIcons ? GetCachedIcon(finalPath) : ""
                        });
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine("Erro GOG: " + ex.Message); }
            return list;
        }

        // ========================= PASTAS VIGIADAS =========================

        private List<FolderStats> LoadFoldersData()
        {
            string[] candidates =
            {
                foldersFile,
                foldersFile + ".bak"
            };

            foreach (string fileToRead in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!File.Exists(fileToRead)) continue;
                try
                {
                    string json = SafeReadAllText(fileToRead);
                    if (string.IsNullOrWhiteSpace(json) || json.IndexOf('\0') >= 0) continue;
                    try
                    {
                        var data = JsonSerializer.Deserialize<List<FolderStats>>(json);
                        if (data != null && (data.Count == 0 || !string.IsNullOrEmpty(data[0].Path)))
                        {
                            if (!string.Equals(fileToRead, foldersFile, StringComparison.OrdinalIgnoreCase))
                            {
                                try { SaveFoldersData(data); } catch { }
                                DoorpiBootDiagnostics.Log("folders-recovered", $"path={fileToRead}");
                            }
                            return data;
                        }
                    }
                    catch (JsonException) { }

                    var oldPaths = JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
                    var migratedData = oldPaths.Select(path => GetFolderStats(path)).ToList();
                    SaveFoldersData(migratedData);
                    return migratedData;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    DoorpiBootDiagnostics.Log("folders-read-failed", $"path={fileToRead}; error={ex.Message}");
                }
            }
            return new List<FolderStats>();
        }

        private void SaveFoldersData(List<FolderStats> folders)
        {
            string json = JsonSerializer.Serialize(folders, IndentedJsonOptions);
            SafeWriteAllText(foldersFile, json);
        }

        private List<string> GetWatchedFolderPaths()
        {
            return LoadFoldersData().Select(f => f.Path).ToList();
        }

        private bool IsFolderForbidden(string path)
        {
            return false;
        }

        private FolderStats GetFolderStats(string path)
        {

            return new FolderStats
            {
                Path = path,
                SubfolderCount = 0,
                ExeCount = 0,
                EstimatedMs = 0
            };
        }
        private void SendFoldersToUI()
        {
            var stats = LoadFoldersData();
            foreach (var folder in stats) folder.EstimatedMs = Math.Max(0, folder.EstimatedMs);
            var payload = new { type = "foldersList", folders = stats };
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(payload)));
        }

        private void DeleteWatchedFolder(string path)
        {
            var folders = LoadFoldersData();
            folders.RemoveAll(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
            SaveFoldersData(folders);

        }

        // ========================= LÃ“GICA OTIMIZADA DE DIFF DE PASTAS =========================

        private (List<InstalledApp> Apps, Dictionary<string, long> Timestamps, bool Changed) ScanWatchedFoldersOptimized(
            AppCacheModel cache,
            Action<string, int>? onProgress = null,
            bool forceFullScan = false,
            List<string>? watchedFolders = null)
        {
            var currentApps = cache.FolderApps ?? new List<InstalledApp>();
            var currentTimestamps = cache.FolderTimestamps ?? new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);

            var newTimestamps = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var newFolderApps = new List<InstalledApp>();

            var options = new EnumerationOptions { IgnoreInaccessible = false, RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            string[] junkTerms = { "unins", "crash", "setup", "redist", "update", "cefsubproc", "prereq", "vc_redist", "dxwebsetup", "support" };

            foreach (var rootFolder in watchedFolders ?? GetWatchedFolderPaths())
            {
                void PreserveRoot()
                {
                    string prefix = Path.EndsInDirectorySeparator(rootFolder) ? rootFolder : rootFolder + Path.DirectorySeparatorChar;
                    bool WithinRoot(string key) => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
                    newFolderApps.RemoveAll(app => WithinRoot(app.Path));
                    newFolderApps.AddRange(currentApps.Where(app => WithinRoot(app.Path)));
                    foreach (var key in newTimestamps.Keys.Where(WithinRoot).ToList()) newTimestamps.Remove(key);
                    foreach (var item in currentTimestamps.Where(item => WithinRoot(item.Key))) newTimestamps[item.Key] = item.Value;
                }
                if (!Directory.Exists(rootFolder)) { PreserveRoot(); continue; }
                onProgress?.Invoke(rootFolder, -1);
                int foundInRoot = 0;

                try
                {
                    // Pega apenas as pastas da "Raiz" (Ex: D:\Games\Stellar Blade). Elas representam 1 jogo cada.
                    var gameDirs = Directory.GetDirectories(rootFolder, "*", SearchOption.TopDirectoryOnly).ToList();

                    foreach (var gameDir in gameDirs)
                    {
                        var dirInfo = new DirectoryInfo(gameDir);
                        long lastWrite = dirInfo.LastWriteTimeUtc.Ticks;
                        newTimestamps[gameDir] = lastWrite;

                        if (!forceFullScan &&
                            currentTimestamps.TryGetValue(gameDir, out long oldWrite) &&
                            oldWrite == lastWrite)
                        {
                            var appsInDir = currentApps.Where(a => a.Path.StartsWith(gameDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToList();
                            newFolderApps.AddRange(appsInDir);
                            foundInRoot += appsInDir.Count;
                        }
                        else
                        {
                            string expectedName = dirInfo.Name;

                            // Pega TODOS os executÃ¡veis dentro da pasta e de todas as subpastas dela de uma vez
                            var exes = new DirectoryInfo(gameDir).GetFiles("*.exe", options)
                                .Where(f => !junkTerms.Any(j => f.Name.Contains(j, StringComparison.OrdinalIgnoreCase)))
                                .ToList();

                            if (exes.Count > 0)
                            {
                                FileInfo? bestExe = null;
                                string cleanExpected = NormalizeGameName(expectedName);

                                // 1. Prioridade MAX: O Nome do Arquivo bate com a pasta?
                                bestExe = exes.FirstOrDefault(f =>
                                    NormalizeGameName(Path.GetFileNameWithoutExtension(f.Name)) == cleanExpected ||
                                    IsNameSimilar(Path.GetFileNameWithoutExtension(f.Name), expectedName));

                                // 2. Prioridade ALTA: Os Metadados batem com a pasta?
                                if (bestExe == null)
                                {
                                    foreach (var exe in exes)
                                    {
                                        try
                                        {
                                            var fi = FileVersionInfo.GetVersionInfo(exe.FullName);
                                            if (NormalizeGameName(fi.ProductName ?? "") == cleanExpected ||
                                                NormalizeGameName(fi.FileDescription ?? "") == cleanExpected ||
                                                IsNameSimilar(fi.ProductName ?? "", expectedName) ||
                                                IsNameSimilar(fi.FileDescription ?? "", expectedName))
                                            {
                                                bestExe = exe;
                                                break;
                                            }
                                        }
                                        catch { }
                                    }
                                }

                                // 3. Fallback: Pega o maior executÃ¡vel (Sempre serÃ¡ o jogo verdadeiro e nunca o CEF)
                                if (bestExe == null)
                                {
                                    bestExe = exes.OrderByDescending(f => f.Length).First();
                                }

                                // Define o nome bonitinho a partir dos metadados (se tiver)
                                string finalName = expectedName;
                                try
                                {
                                    var fi = FileVersionInfo.GetVersionInfo(bestExe.FullName);
                                    if (!string.IsNullOrWhiteSpace(fi.ProductName)) finalName = fi.ProductName;
                                    else if (!string.IsNullOrWhiteSpace(fi.FileDescription)) finalName = fi.FileDescription;
                                }
                                catch { }

                                newFolderApps.Add(new InstalledApp
                                {
                                    Name = finalName,
                                    Path = bestExe.FullName,
                                    Source = "Folder",
                                    IconBase64 = GetCachedIcon(bestExe.FullName)
                                });
                                foundInRoot++;
                            }
                        }
                    }

                    // Arquivos soltos diretamente na raiz da pasta vigiada (Jogos que nÃ£o estÃ£o dentro de subpastas)
                    var rootExes = new DirectoryInfo(rootFolder).GetFiles("*.exe", SearchOption.TopDirectoryOnly)
                        .Where(f => !junkTerms.Any(j => f.Name.Contains(j, StringComparison.OrdinalIgnoreCase)))
                        .ToList();

                    foreach (var rootExe in rootExes)
                    {
                        long lastWrite = rootExe.LastWriteTimeUtc.Ticks;
                        string key = rootExe.FullName;
                        newTimestamps[key] = lastWrite;

                        if (!forceFullScan &&
                            currentTimestamps.TryGetValue(key, out long oldWrite) &&
                            oldWrite == lastWrite)
                        {
                            var app = currentApps.FirstOrDefault(a => string.Equals(a.Path, key, StringComparison.OrdinalIgnoreCase));
                            if (app != null) { newFolderApps.Add(app); foundInRoot++; }
                        }
                        else
                        {
                            string finalName = Path.GetFileNameWithoutExtension(rootExe.Name);
                            try
                            {
                                var fi = FileVersionInfo.GetVersionInfo(rootExe.FullName);
                                if (!string.IsNullOrWhiteSpace(fi.ProductName)) finalName = fi.ProductName;
                                else if (!string.IsNullOrWhiteSpace(fi.FileDescription)) finalName = fi.FileDescription;
                            }
                            catch { }

                            newFolderApps.Add(new InstalledApp { Name = finalName, Path = rootExe.FullName, Source = "Folder", IconBase64 = GetCachedIcon(rootExe.FullName) });
                            foundInRoot++;
                        }
                    }
                }
                catch (Exception ex) { PreserveRoot(); Debug.WriteLine($"[ScanOptimized] Erro: {ex.Message}"); }
                onProgress?.Invoke(rootFolder, foundInRoot);
            }

            bool changed = currentTimestamps.Count != newTimestamps.Count ||
                currentTimestamps.Any(pair => !newTimestamps.TryGetValue(pair.Key, out var stamp) || stamp != pair.Value) ||
                !currentApps.Select(app => (app.Path, app.Name, app.IconBase64)).OrderBy(app => app.Path, StringComparer.Ordinal)
                    .SequenceEqual(newFolderApps.Select(app => (app.Path, app.Name, app.IconBase64)).OrderBy(app => app.Path, StringComparer.Ordinal));
            return (newFolderApps, newTimestamps, changed);
        }

        // ========================= WINDOWS APPS (scan) =========================
        private string? FindMainExecutable(string folderPath, string expectedName, EnumerationOptions options)
        {
            if (string.IsNullOrEmpty(folderPath) || !Directory.Exists(folderPath)) return null;

            // Filtro turbinado contra lixos de engines
            string[] junkTerms = { "unins", "crash", "setup", "redist", "update", "cefsubproc", "prereq", "vc_redist", "dxwebsetup", "support" };

            var exes = new DirectoryInfo(folderPath)
                .GetFiles("*.exe", options)
                .Where(f => !junkTerms.Any(j => f.Name.Contains(j, StringComparison.OrdinalIgnoreCase)))
                .ToList();

            if (exes.Count == 0) return null;

            string cleanExpected = NormalizeGameName(expectedName);

            // 1. Prioridade MAX: O Nome do Arquivo bate?
            var byName = exes.FirstOrDefault(f =>
                NormalizeGameName(Path.GetFileNameWithoutExtension(f.Name)) == cleanExpected ||
                IsNameSimilar(Path.GetFileNameWithoutExtension(f.Name), expectedName));
            if (byName != null) return byName.FullName;

            // 2. Prioridade ALTA: Os Metadados batem? (Independente do tamanho!)
            foreach (var exe in exes)
            {
                try
                {
                    var fi = FileVersionInfo.GetVersionInfo(exe.FullName);
                    if (NormalizeGameName(fi.ProductName ?? "") == cleanExpected ||
                        NormalizeGameName(fi.FileDescription ?? "") == cleanExpected ||
                        IsNameSimilar(fi.ProductName ?? "", expectedName) ||
                        IsNameSimilar(fi.FileDescription ?? "", expectedName))
                    {
                        return exe.FullName;
                    }
                }
                catch { }
            }

            // 3. Fallback: Retorna o MAIOR executÃ¡vel da pasta (seu sistema de antes)
            return exes.OrderByDescending(f => f.Length).First().FullName;
        }

        private List<InstalledApp> ScanWindowsApps(bool riotOnly = false)
        {
            var list = new List<InstalledApp>();
            var paths = new[]
            {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
    };

            var options = new EnumerationOptions { IgnoreInaccessible = true, RecurseSubdirectories = true, MaxRecursionDepth = 3 };

            var ignoredLaunchers = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    { "Steam", "Epic Games Launcher", "GOG Galaxy", "Riot Client", "Xbox", "Rockstar Games Launcher" };

            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    foreach (var rel in paths)
                    {
                        using var key = baseKey.OpenSubKey(rel);
                        if (key == null) continue;

                        foreach (var name in key.GetSubKeyNames())
                        {
                            try
                            {
                                using var sub = key.OpenSubKey(name);
                                if (sub == null) continue;

                                var displayName = sub.GetValue("DisplayName") as string;
                                if (string.IsNullOrWhiteSpace(displayName) || IsSystemComponent(displayName, sub)) continue;
                                if (ignoredLaunchers.Contains(displayName.Trim())) continue;

                                var publisher = sub.GetValue("Publisher") as string;
                                string uninstallString = sub.GetValue("UninstallString") as string ?? "";
                                bool isRiotEntry = publisher?.Contains("Riot Games", StringComparison.OrdinalIgnoreCase) == true ||
                                    name.StartsWith("Riot Game ", StringComparison.OrdinalIgnoreCase);
                                if (isRiotEntry)
                                {
                                    // A Riot continua sendo encontrada pelo detector de programas do
                                    // Windows, mas nunca Ã© adicionada como .exe genÃ©rico: o modal
                                    // recebe o comando oficial do Riot Client e a fonte correta.
                                    if (!TryResolveRiotGameLaunch(name, displayName, uninstallString, out var riotProduct, out var riotPatchline))
                                        continue;

                                    string? riotExe = ResolveRiotExe();
                                    if (string.IsNullOrWhiteSpace(riotExe)) continue;

                                    string displayIcon = sub.GetValue("DisplayIcon") as string ?? "";
                                    string iconPath = displayIcon.Split(',')[0].Replace("\"", "").Trim();
                                    string iconBase64 = File.Exists(iconPath)
                                        ? GetCachedIcon(iconPath)
                                        : GetCachedIcon(riotExe);
                                    list.Add(new InstalledApp
                                    {
                                        Name = RiotDisplayNameFromProduct(riotProduct, displayName),
                                        Path = riotProduct,
                                        LaunchUrl = $"riot:{riotExe} --launch-product={riotProduct} --launch-patchline={riotPatchline}",
                                        Source = "Riot",
                                        IconBase64 = iconBase64
                                    });
                                    continue;
                                }

                                if (riotOnly) continue;

                                string folder = GetAppFolder(sub);
                                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                                if (folder.Contains(@"\steamapps\", StringComparison.OrdinalIgnoreCase)) continue;

                                // CHAMA A FUNÃ‡ÃƒO INTELIGENTE
                                string? exePath = FindMainExecutable(folder, displayName, options);
                                if (exePath == null) continue;

                                list.Add(new InstalledApp
                                {
                                    Name = displayName,
                                    Path = exePath,
                                    Source = "Windows",
                                    IconBase64 = GetCachedIcon(exePath)
                                });
                            }
                            catch { }
                        }
                    }
                }
            }
            return list;
        }

        private static string ResolveCurrentVersionedAppDirectory(string? originalDirectory)
        {
            if (string.IsNullOrWhiteSpace(originalDirectory)) return "";

            string path = Environment.ExpandEnvironmentVariables(originalDirectory.Trim().Trim('"'));
            try { path = Path.GetFullPath(path); } catch { }

            try
            {
                var directory = new DirectoryInfo(path);
                if (!directory.Name.StartsWith("app-", StringComparison.OrdinalIgnoreCase) || directory.Parent == null)
                    return path;

                var searchOptions = new EnumerationOptions
                {
                    IgnoreInaccessible = true,
                    RecurseSubdirectories = true,
                    MaxRecursionDepth = 3
                };
                var candidates = new List<(string Path, Version Version, DateTime LastWrite)>();

                foreach (string candidateDirectory in Directory.EnumerateDirectories(
                             directory.Parent.FullName,
                             "app-*",
                             SearchOption.TopDirectoryOnly))
                {
                    if (!Directory.EnumerateFiles(candidateDirectory, "*.exe", searchOptions).Any())
                        continue;

                    string directoryName = Path.GetFileName(candidateDirectory);
                    string versionText = directoryName.Length > 4 ? directoryName[4..] : "";
                    if (!Version.TryParse(versionText, out var version))
                        version = new Version(0, 0);

                    DateTime lastWrite = DateTime.MinValue;
                    try { lastWrite = Directory.GetLastWriteTimeUtc(candidateDirectory); } catch { }
                    candidates.Add((candidateDirectory, version, lastWrite));
                }

                return candidates
                    .OrderByDescending(candidate => candidate.Version)
                    .ThenByDescending(candidate => candidate.LastWrite)
                    .Select(candidate => candidate.Path)
                    .FirstOrDefault() ?? path;
            }
            catch
            {
                return path;
            }
        }

        private static string ResolveCurrentVersionedExecutablePath(string? originalPath)
        {
            if (string.IsNullOrWhiteSpace(originalPath)) return "";

            string path = Environment.ExpandEnvironmentVariables(originalPath.Trim().Trim('"'));
            try { path = Path.GetFullPath(path); } catch { }

            try
            {
                var executableDirectory = Directory.GetParent(path);
                if (executableDirectory == null ||
                    !executableDirectory.Name.StartsWith("app-", StringComparison.OrdinalIgnoreCase) ||
                    executableDirectory.Parent == null)
                {
                    return path;
                }

                string relativeExecutable = Path.GetRelativePath(executableDirectory.FullName, path);
                var candidates = new List<(string Path, Version Version, DateTime LastWrite)>();

                foreach (string directory in Directory.EnumerateDirectories(executableDirectory.Parent.FullName, "app-*", SearchOption.TopDirectoryOnly))
                {
                    string candidate = Path.Combine(directory, relativeExecutable);
                    if (!File.Exists(candidate)) continue;

                    string versionText = Path.GetFileName(directory)[4..];
                    if (!Version.TryParse(versionText, out var version))
                        version = new Version(0, 0);

                    DateTime lastWrite = DateTime.MinValue;
                    try { lastWrite = File.GetLastWriteTimeUtc(candidate); } catch { }
                    candidates.Add((candidate, version, lastWrite));
                }

                return candidates
                    .OrderByDescending(candidate => candidate.Version)
                    .ThenByDescending(candidate => candidate.LastWrite)
                    .Select(candidate => candidate.Path)
                    .FirstOrDefault() ?? path;
            }
            catch
            {
                return path;
            }
        }

        private bool RepairCachedExecutablePaths(AppCacheModel cache)
        {
            bool changed = false;
            foreach (var app in cache.WindowsApps.Concat(cache.FolderApps))
            {
                string original = app.Path ?? "";
                if (string.IsNullOrWhiteSpace(original) || !Path.IsPathRooted(original) || File.Exists(original))
                    continue;

                string resolved = ResolveCurrentVersionedExecutablePath(original);
                if (!File.Exists(resolved) || string.Equals(original, resolved, StringComparison.OrdinalIgnoreCase))
                    continue;

                app.Path = resolved;
                if (string.Equals(app.LaunchUrl, original, StringComparison.OrdinalIgnoreCase))
                    app.LaunchUrl = resolved;
                app.IconBase64 = GetCachedIcon(resolved);
                changed = true;
            }

            return changed;
        }

        private static bool HasMissingCachedExecutable(IEnumerable<InstalledApp> apps)
        {
            return apps.Any(app =>
                !string.IsNullOrWhiteSpace(app.Path) &&
                Path.IsPathRooted(app.Path) &&
                !File.Exists(app.Path));
        }

        // ========================= CACHE DE APPS =========================

        private void SaveAppCache(AppCacheModel cache)
        {
            SaveVersionedAppCache(cache);
        }

        private AppCacheModel? LoadAppCache()
        {
            return LoadVersionedAppCache(appCacheFile, currentUserId);
        }

        private HashSet<string> GetWindowsRegistryFingerprint()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var paths = new[]
            {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    foreach (var rel in paths)
                    {
                        using var key = baseKey.OpenSubKey(rel);
                        if (key == null) continue;
                        foreach (var n in key.GetSubKeyNames())
                        {
                            using var sub = key.OpenSubKey(n);
                            string version = sub?.GetValue("DisplayVersion") as string ?? "";
                            string icon = sub?.GetValue("DisplayIcon") as string ?? "";
                            string location = sub?.GetValue("InstallLocation") as string ?? "";
                            keys.Add($"{hive}|{view}|{rel}|{n}|{version}|{icon}|{location}");
                        }
                    }
                }
            return keys;
        }

        // ========================= ENVIO DE APPS PRO UI =========================
        private void PostScanProgress(string folderPath, int foundCount)
        {
            string folderName = Path.GetFileName(folderPath.TrimEnd(Path.DirectorySeparatorChar, '/'));
            if (string.IsNullOrEmpty(folderName)) folderName = folderPath;

            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(
                    JsonSerializer.Serialize(new
                    {
                        type = "scanProgress",
                        folder = folderPath,
                        folderName,
                        foundCount
                    })));
        }
        private async Task UpdateAppCacheAsync(bool verifyFolderContents = false)
        {
            string targetOwner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            if (string.IsNullOrWhiteSpace(targetOwner)) return;
            string targetPath = Path.Combine(dataFolder, "users", targetOwner, "appcache.json");
            await _cacheLock.WaitAsync();
            try
            {


                if (!IsCurrentSession(targetOwner, generation)) return;
                var cache = LoadVersionedAppCache(targetPath, targetOwner);
                bool cachePathsRepaired = RepairCachedExecutablePaths(cache);

                var steamPrint = GetSteamFingerprint();
                var epicPrint = GetEpicFingerprint();
                var gogPrint = GetGogFingerprint();
                var riotPrint = GetRiotFingerprint();
                var xboxPackages = EnumerateXboxPackages().ToList();
                var xboxPrint = XboxFingerprint(xboxPackages);
                var winPrint = GetWindowsRegistryFingerprint();

                bool steamStale = !steamPrint.SetEquals(cache.SteamFingerprint) || (cache.SteamApps.Count == 0 && steamPrint.Count > 0);
                bool epicStale = !epicPrint.SetEquals(cache.EpicFingerprint) || (cache.EpicApps.Count == 0 && epicPrint.Count > 0);
                bool gogStale = !gogPrint.SetEquals(cache.GogFingerprint) || (cache.GogApps.Count == 0 && gogPrint.Count > 0);
                bool riotStale = !riotPrint.SetEquals(cache.RiotFingerprint) || (cache.RiotApps.Count == 0 && riotPrint.Count > 0);
                bool xboxStale = !xboxPrint.SetEquals(cache.XboxFingerprint) || cache.XboxFilterVersion < 2;
                bool windowsStale = !winPrint.SetEquals(cache.WindowsFingerprint)
                                 || cache.WindowsApps.Count == 0
                                 || HasMissingCachedExecutable(cache.WindowsApps);
                var riotTask = Task.Run(() =>
    riotStale
        ? (GetRiotGames(), true)
        : (cache.RiotApps, false));

                var steamTask = Task.Run(() =>
                    steamStale
                        ? (GetSteamGames().Select(a => { a.Source = "Steam"; return a; }).ToList(), true)
                        : (cache.SteamApps, false));

                var epicTask = Task.Run(() =>
                    epicStale
                        ? (GetEpicGames().Select(a => { a.Source = "Epic"; return a; }).ToList(), true)
                        : (cache.EpicApps, false));

                var gogTask = Task.Run(() =>
                    gogStale
                        ? (GetGOGGames().Select(a => { a.Source = "GOG"; return a; }).ToList(), true)
                        : (cache.GogApps, false));

                var xboxTask = Task.Run(() =>
                    xboxStale
                        ? (GetXboxGames(packages: xboxPackages).Select(a => { a.Source = "Xbox"; return a; }).ToList(), true)
                        : (cache.XboxApps, false));

                var winTask = Task.Run(() =>
                    windowsStale
                        ? (ScanWindowsApps(), true)
                        : (cache.WindowsApps, false));

                var folderTask = Task.Run(() =>
                {
                    var result = ScanWatchedFoldersOptimized(cache, PostScanProgress, forceFullScan: verifyFolderContents);
                    result.Apps.ForEach(a => a.Source = "Folder");
                    return result;
                });

                await Task.WhenAll(steamTask, epicTask, gogTask, riotTask, xboxTask, winTask, folderTask);

                if (!IsCurrentSession(targetOwner, generation)) return;

                var (steamApps, steamChanged) = steamTask.Result;
                var (epicApps, epicChanged) = epicTask.Result;
                var (gogApps, gogChanged) = gogTask.Result;
                var (riotApps, riotChanged) = riotTask.Result;
                var (xboxApps, xboxChanged) = xboxTask.Result;
                var (windowsApps, windowsChanged) = winTask.Result;
                (List<InstalledApp> folderApps, Dictionary<string, long> folderTimestamps, bool folderChanged) = folderTask.Result;

                if (cache.XboxFilterVersion < 2)
                {
                    cache.XboxFilterVersion = 2;
                    xboxChanged = true;
                }

                bool anythingChanged = cachePathsRepaired || steamChanged || epicChanged || gogChanged || riotChanged || xboxChanged
                    || windowsChanged || folderChanged;


                if (anythingChanged)
                {
                    var knownEpic = cache.EpicApps.SelectMany(AutoAddKeysForApp).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var newlyInstalledEpic = epicChanged && !_isStoreLauncherSession
                        ? epicApps.Where(app => !AutoAddKeysForApp(app).Any(knownEpic.Contains)).ToList()
                        : new List<InstalledApp>();
                    if (steamChanged) { cache.SteamApps = steamApps; cache.SteamFingerprint = steamPrint; }
                    if (epicChanged) { cache.EpicApps = epicApps; cache.EpicFingerprint = epicPrint; }
                    if (gogChanged) { cache.GogApps = gogApps; cache.GogFingerprint = gogPrint; }
                    if (riotChanged) { cache.RiotApps = riotApps; cache.RiotFingerprint = riotPrint; }
                    if (xboxChanged) { cache.XboxApps = xboxApps; cache.XboxFingerprint = xboxPrint; }
                    if (windowsChanged)
                    {
                        cache.WindowsApps = windowsApps; cache.WindowsFingerprint = winPrint;
                    }
                    if (folderChanged) { cache.FolderApps = folderApps; cache.FolderTimestamps = folderTimestamps; }

                    RepairCachedExecutablePaths(cache);

                    RefreshAutoAddSuppressions(cache);
                    SaveAppCache(cache);
                    if (newlyInstalledEpic.Count > 0)
                    {
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (!IsCurrentSession(targetOwner, generation) || IsStoreBlockedForCurrentUser("Epic") ||
                                !IsStoreAutoAddEnabled(GetStoreAutoAddSettings(), "Epic")) return;
                            var eligible = newlyInstalledEpic.Where(app => !IsAutoAddSuppressed(app, cache)).ToList();
                            if (UpsertAutoAddedPlatformGames(eligible))
                            {
                                LoadGamesIntoUI();
                                StartStoreArtworkRefresh();
                            }
                        });
                    }
                }
                else if (RefreshAutoAddSuppressions(cache))
                {
                    SaveAppCache(cache);
                }

                _lastCacheBuilt = DateTime.Now;
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private void ScheduleWatchedFolderRefresh(
            string reason,
            int delayMs = 1400,
            bool requireAfterRunning = false)
            => ScheduleWatchedFolderRefresh(new FolderRefresh(currentUserId,
                Interlocked.Read(ref _themeProfileGeneration), reason, Math.Max(0, delayMs)), requireAfterRunning);

        private void ScheduleWatchedFolderRefresh(FolderRefresh request, bool requireAfterRunning)
        {
            CancellationTokenSource scheduleCts;
            lock (_watchedFolderRefreshScheduleLock)
            {
                if (!IsCurrentSession(request.Owner, request.Generation)) return;
                if (_watchedFolderRefreshRunning)
                {
                    if (requireAfterRunning)
                    {
                        _pendingFolderRefresh = request with
                        {
                            DelayMs = Math.Min(_pendingFolderRefresh?.DelayMs ?? request.DelayMs, request.DelayMs)
                        };
                    }
                    Debug.WriteLine($"[WatchedFolders] Varredura já ativa; gatilho agrupado: {request.Reason}.");
                    return;
                }

                if (!requireAfterRunning &&
                    (DateTime.UtcNow - _lastWatchedFolderRefreshCompletedUtc).TotalSeconds < 8)
                {
                    Debug.WriteLine($"[WatchedFolders] Varredura recente; gatilho ignorado: {request.Reason}.");
                    return;
                }

                try { _watchedFolderRefreshScheduleCts?.Cancel(); }
                catch { }
                try { _watchedFolderRefreshScheduleCts?.Dispose(); }
                catch { }

                scheduleCts = new CancellationTokenSource();
                _watchedFolderRefreshScheduleCts = scheduleCts;
            }

            _ = RunScheduledWatchedFolderRefreshAsync(scheduleCts, request);
        }

        private async Task RunScheduledWatchedFolderRefreshAsync(
            CancellationTokenSource scheduleCts,
            FolderRefresh request)
        {
            try
            {
                await Task.Delay(request.DelayMs, scheduleCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }

            lock (_watchedFolderRefreshScheduleLock)
            {
                if (!ReferenceEquals(_watchedFolderRefreshScheduleCts, scheduleCts) ||
                    _watchedFolderRefreshRunning)
                    return;

                _watchedFolderRefreshScheduleCts = null;
                _watchedFolderRefreshRunning = true;
            }

            try
            {
                Debug.WriteLine($"[WatchedFolders] Atualizando após {request.Reason}.");
                await RefreshWatchedFoldersAfterFileActivityAsync(request).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WatchedFolders] Falha na atualização após {request.Reason}: {ex.Message}");
            }
            finally
            {
                FolderRefresh? pending;
                lock (_watchedFolderRefreshScheduleLock)
                {
                    _watchedFolderRefreshRunning = false;
                    if (IsCurrentSession(request.Owner, request.Generation))
                        _lastWatchedFolderRefreshCompletedUtc = DateTime.UtcNow;
                    pending = _pendingFolderRefresh;
                    _pendingFolderRefresh = null;
                }
                scheduleCts.Dispose();
                if (pending != null) ScheduleWatchedFolderRefresh(pending, requireAfterRunning: true);
            }
        }

        private async Task ReconcileMissingWatchedFolderGamesAfterFileOperationAsync()
        {
            List<GameModel> removedGames = new();
            try
            {
                await _cacheLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    removedGames.AddRange(await Task.Run(ReconcileMissingWatchedFolderGames)
                        .ConfigureAwait(false));
                }
                finally
                {
                    _cacheLock.Release();
                }

                if (removedGames.Count > 0)
                    PublishRemovedGamesToUI(removedGames);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WatchedFolders] Falha na reconciliação imediata: " + ex.Message);
            }
        }

        private async Task RefreshWatchedFoldersAfterFileActivityAsync(FolderRefresh request)
        {
            bool Current() => IsCurrentSession(request.Owner, request.Generation);
            if (!Current()) return;
            string targetPath = Path.Combine(dataFolder, "users", request.Owner, "appcache.json");
            List<GameModel> removedGames = new();
            bool changed;
            await _cacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!Current()) return;
                var roots = GetWatchedFolderPaths();
                if (roots.Count == 0 || !Current()) return;
                var cache = LoadVersionedAppCache(targetPath, request.Owner);
                var result = await Task.Run(() =>
                    ScanWatchedFoldersOptimized(cache, forceFullScan: true, watchedFolders: roots))
                    .ConfigureAwait(false);
                if (!Current()) return;
                result.Apps.ForEach(app => app.Source = "Folder");
                cache.FolderApps = result.Apps;
                cache.FolderTimestamps = result.Timestamps;
                changed = RefreshAutoAddSuppressions(cache) || result.Changed;
                if (!Current()) return;
                if (changed) SaveAppCache(cache);
                _lastCacheBuilt = DateTime.Now;

                if (!Current()) return;
                removedGames.AddRange(ReconcileDoorpiGamesWithPlatformCache(cache));
                if (!Current()) return;
                removedGames.AddRange(ReconcileMissingWatchedFolderGames());
            }
            finally
            {
                _cacheLock.Release();
            }

            if (!Current()) return;
            if (removedGames.Count > 0)
                PublishRemovedGamesToUI(removedGames);
            else if (changed)
                SendInstalledAppsToUI();
        }

        private List<GameModel> ReconcileMissingWatchedFolderGames()
        {
            var watchedFolders = GetWatchedFolderPaths()
                .Where(path => !string.IsNullOrWhiteSpace(path))
                .Select(path =>
                {
                    try { return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)); }
                    catch { return ""; }
                })
                .Where(Directory.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (watchedFolders.Count == 0) return new List<GameModel>();

            var games = LoadGames();
            var removed = games
                .Where(game => TryGetMissingWatchedGamePath(game, watchedFolders, out _))
                .ToList();

            if (removed.Count == 0) return removed;

            foreach (GameModel game in removed)
            {
                DeleteGameImages(game);
                games.Remove(game);
            }
            SaveGames(games);
            return removed;
        }

        private static bool TryGetMissingWatchedGamePath(
            GameModel game,
            IReadOnlyCollection<string> watchedFolders,
            out string missingPath)
        {
            missingPath = "";
            string candidate = !string.IsNullOrWhiteSpace(game.Path)
                ? game.Path
                : game.LaunchUrl;
            candidate = candidate.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(candidate) || !Path.IsPathRooted(candidate))
                return false;

            string fullPath;
            try { fullPath = Path.GetFullPath(candidate); }
            catch { return false; }
            if (File.Exists(fullPath) || Directory.Exists(fullPath))
                return false;

            bool belongsToWatchedFolder = watchedFolders.Any(root =>
                fullPath.Equals(root, StringComparison.OrdinalIgnoreCase) ||
                fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            if (!belongsToWatchedFolder || !StorageUninstallEvidence.HasNoInstallFiles(fullPath))
                return false;

            missingPath = fullPath;
            return true;
        }

        private void SendInstalledAppsToUI()
        {
            var cache = LoadAppCache() ?? new AppCacheModel();
            bool cacheChanged = false;
            if (!string.Equals(_lastPlatformIconHydrationCacheFile, appCacheFile, StringComparison.OrdinalIgnoreCase))
            {
                _lastPlatformIconHydrationCacheFile = appCacheFile;
                cacheChanged |= HydrateMissingPlatformIcons(cache);
            }
            if (RepairCachedExecutablePaths(cache))
                cacheChanged = true;
            if (cacheChanged)
                SaveAppCache(cache);

            var availableWindowsApps = cache.WindowsApps
                .Where(app => string.IsNullOrWhiteSpace(app.Path) || !Path.IsPathRooted(app.Path) || File.Exists(app.Path))
                .ToList();
            var availableFolderApps = cache.FolderApps
                .Where(app => string.IsNullOrWhiteSpace(app.Path) || !Path.IsPathRooted(app.Path) || File.Exists(app.Path))
                .ToList();

            var existingMap = BuildExistingAppsMap(); // Agora Ã© um Map
            var finalList = BuildFinalList(
                cache.SteamApps, cache.EpicApps, cache.GogApps, cache.RiotApps,
                cache.XboxApps,
                availableWindowsApps, availableFolderApps, existingMap);
            finalList.AddRange(BuildEmulatorInstalledApps());
            finalList = finalList.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

            var payload = new { type = "installedAppsList", apps = finalList };
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(payload)));
        }

        private async Task RefreshRiotAppsForModalAsync()
        {
            await _cacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                var cache = LoadAppCache() ?? new AppCacheModel();
                var currentApps = GetRiotGames()
                    .Concat(ScanWindowsApps(riotOnly: true)
                        .Where(app => app.Source.Equals("Riot", StringComparison.OrdinalIgnoreCase)))
                    .GroupBy(app => app.LaunchUrl, StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToList();
                var currentFingerprint = GetRiotFingerprint();
                bool appsChanged = InstalledAppListChanged(cache.RiotApps, currentApps);
                bool fingerprintChanged = !currentFingerprint.SetEquals(cache.RiotFingerprint);
                if (!appsChanged && !fingerprintChanged) return;

                cache.RiotApps = currentApps;
                cache.RiotFingerprint = currentFingerprint;
                RefreshAutoAddSuppressions(cache);
                SaveAppCache(cache);
                Debug.WriteLine($"[InstalledApps] Cache Riot atualizado para o modal: {currentApps.Count} jogo(s).");
            }
            finally
            {
                _cacheLock.Release();
            }
        }

        private bool RefreshPlatformFingerprints(AppCacheModel cache)
        {
            bool changed = false;

            bool RefreshStore(
                string source,
                List<InstalledApp> cachedApps,
                HashSet<string> cachedFingerprint,
                Func<HashSet<string>> getFingerprint,
                Func<List<InstalledApp>> getApps,
                Action<List<InstalledApp>> setApps,
                Action<HashSet<string>> setFingerprint,
                bool force = false)
            {
                var currentFingerprint = getFingerprint();
                bool mustRebuildEmptyCache =
                    cachedApps.Count == 0 &&
                    currentFingerprint.Count > 0;
                if (!force && !mustRebuildEmptyCache && currentFingerprint.SetEquals(cachedFingerprint))
                    return false;

                var currentApps = getApps();
                foreach (var app in currentApps) app.Source = source;

                bool storeChanged = InstalledAppListChanged(cachedApps, currentApps);
                if (storeChanged)
                    setApps(currentApps);

                setFingerprint(currentFingerprint);
                return true;
            }

            try
            {
                changed |= RefreshStore(
                    "Steam",
                    cache.SteamApps,
                    cache.SteamFingerprint,
                    GetSteamFingerprint,
                    () => GetSteamGames(includeIcons: true),
                    apps => cache.SteamApps = apps,
                    fingerprint => cache.SteamFingerprint = fingerprint);

                changed |= RefreshStore(
                    "Epic",
                    cache.EpicApps,
                    cache.EpicFingerprint,
                    GetEpicFingerprint,
                    () => GetEpicGames(includeIcons: true),
                    apps => cache.EpicApps = apps,
                    fingerprint => cache.EpicFingerprint = fingerprint);

                changed |= RefreshStore(
                    "GOG",
                    cache.GogApps,
                    cache.GogFingerprint,
                    GetGogFingerprint,
                    () => GetGOGGames(includeIcons: true),
                    apps => cache.GogApps = apps,
                    fingerprint => cache.GogFingerprint = fingerprint);


                changed |= RefreshStore(
                    "Riot",
                    cache.RiotApps,
                    cache.RiotFingerprint,
                    GetRiotFingerprint,
                    GetRiotGames,
                    apps => cache.RiotApps = apps,
                    fingerprint => cache.RiotFingerprint = fingerprint);

                var xboxPackages = EnumerateXboxPackages().ToList();
                changed |= RefreshStore(
                    "Xbox",
                    cache.XboxApps,
                    cache.XboxFingerprint,
                    () => XboxFingerprint(xboxPackages),
                    () => GetXboxGames(packages: xboxPackages),
                    apps => cache.XboxApps = apps,
                    fingerprint => cache.XboxFingerprint = fingerprint, force: cache.XboxFilterVersion < 2);
                cache.XboxFilterVersion = 2;
            }
            catch (Exception ex)
            {
                throw new IOException("Não foi possível atualizar o catálogo das lojas.", ex);
            }

            return changed;
        }

        private static bool IsPlatformSource(string source)
        {
            return source.Equals("Steam", StringComparison.OrdinalIgnoreCase)
                || source.Equals("Epic", StringComparison.OrdinalIgnoreCase)
                || source.Equals("GOG", StringComparison.OrdinalIgnoreCase)
                || source.Equals("Riot", StringComparison.OrdinalIgnoreCase)
                || source.Equals("Xbox", StringComparison.OrdinalIgnoreCase);
        }

        private static bool MergeMissingIconsByAppKey(List<InstalledApp> target, IEnumerable<InstalledApp> source)
        {
            var iconByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var app in source)
            {
                if (string.IsNullOrWhiteSpace(app.IconBase64)) continue;
                foreach (var key in AutoAddKeysForApp(app))
                {
                    if (!iconByKey.ContainsKey(key))
                        iconByKey[key] = app.IconBase64;
                }
            }

            bool changed = false;
            foreach (var app in target)
            {
                if (!string.IsNullOrWhiteSpace(app.IconBase64)) continue;
                foreach (var key in AutoAddKeysForApp(app))
                {
                    if (!iconByKey.TryGetValue(key, out var icon) || string.IsNullOrWhiteSpace(icon)) continue;
                    app.IconBase64 = icon;
                    changed = true;
                    break;
                }
            }
            return changed;
        }

        private bool HydrateMissingPlatformIcons(AppCacheModel cache)
        {
            bool changed = false;
            try
            {
                if (cache.SteamApps.Any(a => string.IsNullOrWhiteSpace(a.IconBase64)))
                    changed |= MergeMissingIconsByAppKey(cache.SteamApps, GetSteamGames(includeIcons: true));
                if (cache.EpicApps.Any(a => string.IsNullOrWhiteSpace(a.IconBase64)))
                    changed |= MergeMissingIconsByAppKey(cache.EpicApps, GetEpicGames(includeIcons: true));
                if (cache.GogApps.Any(a => string.IsNullOrWhiteSpace(a.IconBase64)))
                    changed |= MergeMissingIconsByAppKey(cache.GogApps, GetGOGGames(includeIcons: true));
                if (cache.RiotApps.Any(a => string.IsNullOrWhiteSpace(a.IconBase64)))
                    changed |= MergeMissingIconsByAppKey(cache.RiotApps, GetRiotGames());
                if (cache.XboxApps.Any(a => string.IsNullOrWhiteSpace(a.IconBase64)))
                    changed |= MergeMissingIconsByAppKey(cache.XboxApps, GetXboxGames(includeIcons: true));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[InstalledApps] Falha ao hidratar Ã­cones leves: " + ex.Message);
            }
            return changed;
        }

        private static string NormalizeAutoAddKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return "";
            try
            {
                if (Path.IsPathRooted(key)) key = Path.GetFullPath(key);
            }
            catch { }
            return key.Trim();
        }

        private static string AutoAddKeyForApp(InstalledApp app)
            => NormalizeAutoAddKey(!string.IsNullOrWhiteSpace(app.LaunchUrl) ? app.LaunchUrl : app.Path);

        private static string AutoAddKeyForGame(GameModel game)
            => NormalizeAutoAddKey(!string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.LaunchUrl : game.Path);

        private static IEnumerable<string> AutoAddKeysForApp(InstalledApp app)
            => new[] { app.LaunchUrl, app.Path }
                .Select(NormalizeAutoAddKey)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase);

        private static IEnumerable<string> AutoAddKeysForGame(GameModel game)
            => new[] { game.LaunchUrl, game.Path }
                .Select(NormalizeAutoAddKey)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .Distinct(StringComparer.OrdinalIgnoreCase);

        private static bool IsDoorpiInternalExecutable(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;

            try
            {
                string candidate = path.Trim().Trim('"');

                // Identificadores lógicos de plataformas (por exemplo, "valorant" ou
                // "league_of_legends") não são caminhos de executáveis. Resolvê-los
                // com Path.GetFullPath os transforma em caminhos relativos ao processo
                // e pode fazê-los parecer arquivos internos do Doorpi.
                if (!Path.IsPathRooted(candidate))
                    return false;

                string fullPath = Path.GetFullPath(candidate);
                string fileName = Path.GetFileName(fullPath);

                var internalExecutables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                {
                    "Doorpi.exe",
                    "Updater.exe",
                    "DoorpiInputBridge.exe",
                    "DoorpiWindowsUpdateHelper.exe"
                };

                if (internalExecutables.Contains(fileName))
                    return true;

                string currentExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (!string.IsNullOrWhiteSpace(currentExe) &&
                    PathsEqual(fullPath, Path.GetFullPath(currentExe)))
                    return true;

                string baseDir = Path.GetFullPath(AppDomain.CurrentDomain.BaseDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;

                return fullPath.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private bool IsDoorpiInternalName(string? name)
        {
            if (string.IsNullOrWhiteSpace(name)) return false;

            string normalized = NormalizeGameName(name);
            return normalized.StartsWith("doorpi", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("updater", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("doorpiinputbridge", StringComparison.OrdinalIgnoreCase)
                || normalized.Equals("doorpiwindowsupdatehelper", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsDoorpiInternalLaunchUrl(string? launchUrl)
        {
            if (string.IsNullOrWhiteSpace(launchUrl)) return false;
            string value = launchUrl.Trim();
            return value.StartsWith("doorpi:", StringComparison.OrdinalIgnoreCase)
                || value.StartsWith("doorpi://", StringComparison.OrdinalIgnoreCase);
        }

        private bool IsDoorpiInternalApp(InstalledApp app)
            => IsDoorpiInternalName(app.Name)
               || IsDoorpiInternalExecutable(app.Path)
               || IsDoorpiInternalLaunchUrl(app.LaunchUrl);

        private static bool IsAutoAddEligiblePlatformGame(InstalledApp app)
        {
            string haystack = $"{app.Name} {app.Path} {app.LaunchUrl}".Trim();
            if (string.IsNullOrWhiteSpace(haystack)) return false;

            string[] deniedFragments =
            {
                "steamworks",
                "common redistributables",
                "unreal engine"
            };

            return !deniedFragments.Any(fragment =>
                haystack.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }

        private static bool InstalledAppMatchesGame(InstalledApp app, GameModel game)
        {
            var gameKeys = AutoAddKeysForGame(game).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return AutoAddKeysForApp(app).Any(gameKeys.Contains);
        }

        private List<InstalledApp> CollectCachedPlatformApps(AppCacheModel cache)
        {
            return cache.SteamApps
                .Concat(cache.EpicApps)
                .Concat(cache.GogApps)
                .Concat(cache.RiotApps)
                .Concat(cache.XboxApps)
                .Where(a => IsPlatformSource(a.Source))
                .ToList();
        }

        private static bool IsPlatformManagedLaunchUrl(string launchUrl)
        {
            if (string.IsNullOrWhiteSpace(launchUrl)) return false;
            return launchUrl.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("goggalaxy://", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("xbox://", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("ms-xbl-", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("riotclient://", StringComparison.OrdinalIgnoreCase)
                || launchUrl.StartsWith("riot:", StringComparison.OrdinalIgnoreCase);
        }

        private static string StorePolicyKeyFromLaunchUrl(string launchUrl)
        {
            if (string.IsNullOrWhiteSpace(launchUrl)) return "";
            if (launchUrl.StartsWith("steam://", StringComparison.OrdinalIgnoreCase)) return "Steam";
            if (launchUrl.StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase)) return "Epic";
            if (launchUrl.StartsWith("goggalaxy://", StringComparison.OrdinalIgnoreCase)) return "GOG";
            if (launchUrl.StartsWith("xbox://", StringComparison.OrdinalIgnoreCase) ||
                launchUrl.StartsWith("ms-xbl-", StringComparison.OrdinalIgnoreCase)) return "Xbox";
            if (launchUrl.StartsWith("riotclient://", StringComparison.OrdinalIgnoreCase) ||
                launchUrl.StartsWith("riot:", StringComparison.OrdinalIgnoreCase)) return "Riot";
            return "";
        }

        private string StorePolicyKeyForGame(GameModel game)
        {
            if (!string.IsNullOrWhiteSpace(game.Source))
                return NormalizeStorePolicyKey(game.Source);
            return StorePolicyKeyFromLaunchUrl(game.LaunchUrl);
        }

        private bool IsGameBlockedForCurrentUser(GameModel game)
        {
            var storeKey = StorePolicyKeyForGame(game);
            return !string.IsNullOrWhiteSpace(storeKey) && IsStoreBlockedForCurrentUser(storeKey);
        }

        private void SendAdminPolicyBlocked(string kind, string name, string storeId)
        {
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "adminPolicyBlocked",
                    kind,
                    name,
                    storeId = NormalizeStorePolicyKey(storeId)
                })));
        }

        private List<GameModel> ReconcileDoorpiGamesWithPlatformCache(AppCacheModel cache)
        {
            var installedKeys = CollectCachedPlatformApps(cache)
                .SelectMany(AutoAddKeysForApp)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (installedKeys.Count == 0) return new List<GameModel>();

            var games = LoadGames();
            var removed = games
                .Where(g =>
                    (g.AutoAddedByBootstrap || IsPlatformManagedLaunchUrl(g.LaunchUrl)) &&
                    !AutoAddKeysForGame(g).Any(installedKeys.Contains))
                .ToList();

            if (removed.Count == 0) return removed;

            foreach (var game in removed)
            {
                DeleteGameImages(game);
                games.Remove(game);
            }

            SaveGames(games);
            return removed;
        }

        private void PublishRemovedGamesToUI(List<GameModel> removedGames)
        {
            if (removedGames.Count == 0) return;

            LoadGamesIntoUI();
            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                {
                    type = "gamesRemoved",
                    games = removedGames.Select(g => new
                    {
                        g.Name,
                        g.LaunchUrl,
                        g.Path
                    }).ToList()
                })));
            SendInstalledAppsToUI();
        }

        private bool RefreshAutoAddSuppressions(AppCacheModel cache)
        {
            cache.AutoAddSuppressions ??= new List<AutoAddSuppression>();
            if (cache.AutoAddSuppressions.Count == 0) return false;

            var installedKeys = CollectCachedPlatformApps(cache)
                .SelectMany(AutoAddKeysForApp)
                .Where(k => !string.IsNullOrWhiteSpace(k))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            bool changed = false;
            for (int i = cache.AutoAddSuppressions.Count - 1; i >= 0; i--)
            {
                var suppression = cache.AutoAddSuppressions[i];
                string key = NormalizeAutoAddKey(suppression.Key);
                if (string.IsNullOrWhiteSpace(key))
                {
                    cache.AutoAddSuppressions.RemoveAt(i);
                    changed = true;
                    continue;
                }

                bool installed = installedKeys.Contains(key);
                if (!installed)
                {
                    if (!suppression.MissingSinceDeletion)
                    {
                        suppression.MissingSinceDeletion = true;
                        changed = true;
                    }
                    continue;
                }

                if (suppression.MissingSinceDeletion)
                {
                    cache.AutoAddSuppressions.RemoveAt(i);
                    changed = true;
                }
            }

            return changed;
        }

        private bool IsAutoAddSuppressed(InstalledApp app, AppCacheModel cache)
        {
            var appKeys = AutoAddKeysForApp(app).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (appKeys.Count == 0) return false;
            return cache.AutoAddSuppressions?.Any(s =>
                !s.MissingSinceDeletion &&
                appKeys.Contains(NormalizeAutoAddKey(s.Key))) == true;
        }

        private void ClearAutoAddSuppressionForApp(InstalledApp app)
        {
            var cache = LoadAppCache() ?? new AppCacheModel();
            var appKeys = AutoAddKeysForApp(app).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (appKeys.Count == 0 || cache.AutoAddSuppressions == null) return;

            int removed = cache.AutoAddSuppressions.RemoveAll(s =>
                appKeys.Contains(NormalizeAutoAddKey(s.Key)));
            if (removed > 0) SaveAppCache(cache);
        }

        private void SuppressAutoAddForDeletedGame(GameModel game)
        {
            string key = AutoAddKeyForGame(game);
            if (string.IsNullOrWhiteSpace(key)) return;

            var cache = LoadAppCache() ?? new AppCacheModel();
            var match = CollectCachedPlatformApps(cache)
                .FirstOrDefault(a => AutoAddKeysForApp(a).Contains(key, StringComparer.OrdinalIgnoreCase));
            if (match == null) return;

            cache.AutoAddSuppressions ??= new List<AutoAddSuppression>();
            if (!cache.AutoAddSuppressions.Any(s =>
                string.Equals(NormalizeAutoAddKey(s.Key), key, StringComparison.OrdinalIgnoreCase)))
            {
                cache.AutoAddSuppressions.Add(new AutoAddSuppression
                {
                    Key = key,
                    Source = match.Source,
                    Name = game.Name,
                    MissingSinceDeletion = false,
                    DeletedAt = DateTime.Now
                });
                SaveAppCache(cache);
            }
        }

        private Dictionary<string, string> BuildExistingAppsMap()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            // LÃª os Jogos
            foreach (var g in LoadGames())
            {
                string state = g.IsPendingArtwork ? "preparing-game" : "game";
                foreach (var key in AutoAddKeysForGame(g))
                    map[key] = state;
            }

            // LÃª as MÃ­dias
            foreach (var m in LoadMediaApps())
            {
                if (m.Type == "exe" && !string.IsNullOrEmpty(m.Url))
                {
                    map[m.Url] = "media";
                    try { if (Path.IsPathRooted(m.Url)) map[Path.GetFullPath(m.Url)] = "media"; } catch { }
                }
            }
            return map;
        }

        private List<InstalledApp> BuildFinalList(
            List<InstalledApp> steam,
            List<InstalledApp> epic,
            List<InstalledApp> gog,
            List<InstalledApp> riot,
            List<InstalledApp> xbox,
            List<InstalledApp> windows,
            List<InstalledApp> folders,
            Dictionary<string, string> existingMap)
        {
            var all = new List<InstalledApp>();
            all.AddRange(steam);
            all.AddRange(epic);
            all.AddRange(gog);
            all.AddRange(riot);
            all.AddRange(xbox);
            all.AddRange(windows);
            all.AddRange(folders);
            all = all
                .Where(app => !IsDoorpiInternalApp(app))
                .Where(IsAutoAddEligiblePlatformGame)
                .ToList();

            var blockedStores = GetEffectiveBlockedStores();
            foreach (var app in all)
            {
                var appKeys = AutoAddKeysForApp(app).ToList();
                app.IsAdminLocked = blockedStores.Contains(NormalizeStorePolicyKey(app.Source));
                app.AdminLockReason = app.IsAdminLocked ? "blocked-store" : "";

                // Reutiliza sua chave original IsAdded e alimenta o AddedTo
                if (appKeys.Select(k => existingMap.TryGetValue(k, out var mappedType) ? mappedType : null)
                    .FirstOrDefault(v => !string.IsNullOrEmpty(v)) is string addedToType)
                {
                    app.IsAdded = true;
                    app.AddedTo = addedToType;
                    app.AddState = addedToType == "preparing-game" ? "preparing" : "added";
                }
                else
                {
                    app.IsAdded = false;
                    app.AddedTo = "";
                    app.AddState = "";
                }
            }

            return all
                .OrderBy(a => GetSourcePriority(a.Source))
                .GroupBy(a => NormalizeGameName(a.Name))
                .Select(g => g.First())
                .OrderBy(a => a.Name)
                .ToList();
        }

        private HashSet<string> BuildExistingGamesSet()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in LoadGames())
            {
                foreach (var key in AutoAddKeysForGame(g))
                    set.Add(key);
            }
            return set;
        }
        private void ForceDeleteDirectory(string path)
        {
            Doorpi.Storage.StateStorage.DeletePrefix(path);
            if (!Directory.Exists(path)) return;
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Directory.Delete(path, true);
            }
            catch
            {
                try
                {
                    // Se o WebView2 estiver segurando arquivos (travando a exclusÃ£o),
                    // NÃ³s movemos e renomeamos a pasta. Isso a desconecta da conta,
                    // resolvendo o bug. O Windows apagarÃ¡ esse "lixo" quando fechar o app.
                    string trashPath = path + "_deleted_" + Guid.NewGuid().ToString("N");
                    Directory.Move(path, trashPath);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[ForceDelete] Falha ao mover pasta travada: {ex.Message}");
                }
            }
        }
        private List<InstalledApp> BuildFinalList(
            List<InstalledApp> steam,
            List<InstalledApp> epic,
            List<InstalledApp> gog,
            List<InstalledApp> riot,
            List<InstalledApp> xbox,
            List<InstalledApp> windows,
            List<InstalledApp> folders,
            HashSet<string> existingGames)
        {
            var all = new List<InstalledApp>();
            all.AddRange(steam);
            all.AddRange(epic);
            all.AddRange(gog);
            all.AddRange(riot);
            all.AddRange(xbox);
            all.AddRange(windows);
            all.AddRange(folders);
            all = all
                .Where(app => !IsDoorpiInternalApp(app))
                .Where(IsAutoAddEligiblePlatformGame)
                .ToList();

            var blockedStores = GetEffectiveBlockedStores();
            foreach (var app in all)
            {
                app.IsAdded = AutoAddKeysForApp(app).Any(existingGames.Contains);
                app.IsAdminLocked = blockedStores.Contains(NormalizeStorePolicyKey(app.Source));
                app.AdminLockReason = app.IsAdminLocked ? "blocked-store" : "";
            }

            return all
                .OrderBy(a => GetSourcePriority(a.Source))
                .GroupBy(a => NormalizeGameName(a.Name))
                .Select(g => g.First())
                .OrderBy(a => a.Name)
                .ToList();
        }

        // ========================= WEBVIEW MESSAGES =========================

        private void DeleteGameImages(GameModel game)
        {
            // Grids de jogos pertencem ao historico permanente do perfil. Hero e logo
            // continuam sendo dados da biblioteca ativa e podem ser descartados.
            var imageUrls = new[]
            {
                game.HeroImage,
                game.HeroStaticImage,
                game.LogoImage,
                game.LogoStaticImage,
            };

            foreach (var url in imageUrls)
            {
                if (string.IsNullOrEmpty(url)) continue;

                try
                {
                    var uri = new Uri(url);
                    string relativePath = uri.AbsolutePath.TrimStart('/');
                    string fullPath = Path.Combine(dataFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));

                    if (File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                        Debug.WriteLine($"[deleteGame] Imagem deletada: {fullPath}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[deleteGame] Erro ao deletar imagem {url}: {ex.Message}");
                }
            }
        }

        private void DeleteMediaImages(MediaAppModel media)
        {
            var imageUrls = new[]
            {
        media.GridImage, media.GridStaticImage, media.GridHorizontalImage,
        media.GridHorizontalStaticImage, media.HeroImage, media.HeroStaticImage,
        media.LogoImage, media.LogoStaticImage,
    };

            foreach (var url in imageUrls)
            {
                if (string.IsNullOrEmpty(url)) continue;
                try
                {
                    var uri = new Uri(url);
                    string relativePath = uri.AbsolutePath.TrimStart('/');
                    string fullPath = Path.Combine(dataFolder, relativePath.Replace('/', Path.DirectorySeparatorChar));

                    if (File.Exists(fullPath)) File.Delete(fullPath);
                }
                catch { /* Ignora se imagem nÃ£o existir */ }
            }
        }
        private async Task PollInstalledAppsAsync()
        {
            // Snapshot dos fingerprints no momento em que o modal abriu
            var lastSteam = GetSteamFingerprint();
            var lastEpic = GetEpicFingerprint();
            var lastGog = GetGogFingerprint();
            var lastRiot = GetRiotFingerprint();
            var lastXbox = GetXboxFingerprint();
            var lastWin = GetWindowsRegistryFingerprint();

            while (_pollingActive)
            {
                await Task.Delay(5_000); // checa a cada 5 segundos
                if (!_pollingActive) break;

                var curSteam = GetSteamFingerprint();
                var curEpic = GetEpicFingerprint();
                var curGog = GetGogFingerprint();
                var curRiot = GetRiotFingerprint();
                var curXbox = GetXboxFingerprint();
                var curWin = GetWindowsRegistryFingerprint();

                bool changed = !curSteam.SetEquals(lastSteam)
                            || !curEpic.SetEquals(lastEpic)
                            || !curGog.SetEquals(lastGog)
                            || !curRiot.SetEquals(lastRiot)
                            || !curXbox.SetEquals(lastXbox)
                            || !curWin.SetEquals(lastWin);

                if (changed)
                {
                    lastSteam = curSteam;
                    lastEpic = curEpic;
                    lastGog = curGog;
                    lastRiot = curRiot;
                    lastXbox = curXbox;
                    lastWin = curWin;

                    await UpdateAppCacheAsync();
                    var cache = LoadAppCache() ?? new AppCacheModel();
                    var existingMap = BuildExistingAppsMap();
                    var apps = BuildFinalList(
                        cache.SteamApps, cache.EpicApps, cache.GogApps, cache.RiotApps,
                        cache.XboxApps,
                        cache.WindowsApps, cache.FolderApps, existingMap);
                    apps.AddRange(BuildEmulatorInstalledApps());
                    apps = apps.OrderBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase).ToList();

                    Dispatcher.Invoke(() =>
                        webView.CoreWebView2.PostWebMessageAsString(
                            JsonSerializer.Serialize(new { type = "installedAppsUpdated", apps })));
                }
            }
        }

        // ========================= AUTO-ADD PLATAFORMAS =========================

        private bool IsCurrentUserSystemOwner()
        {
            var firstUser = LoadUserProfiles()
                .Where(u => !string.IsNullOrWhiteSpace(u.Id))
                .OrderBy(u => u.DateCreated)
                .FirstOrDefault();
            return firstUser != null && string.Equals(firstUser.Id, currentUserId, StringComparison.OrdinalIgnoreCase);
        }

        private static string StableAssetName(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) value = Guid.NewGuid().ToString("N");
            return Convert.ToHexString(
                System.Security.Cryptography.MD5.HashData(
                    System.Text.Encoding.UTF8.GetBytes(value))).ToLowerInvariant()[..16];
        }

        private static string? ExtractSteamAppId(InstalledApp app)
        {
            int id = Doorpi.Steam.SteamHistoryImport.AppIdFromUrl(app.LaunchUrl);
            if (id > 0) return id.ToString();

            return app.Source.Equals("Steam", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(app.Path ?? "", @"^\d+$")
                ? app.Path
                : null;
        }

        private static (string Grid, string Horizontal, string Hero, string Logo) BuildSteamCdnAssets(string appId)
        {
            return (
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_hero.jpg",
                $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/logo.png"
            );
        }

        private async Task WaitForGameSessionIdleAsync()
        {
            while (_gameSessionActive || _gameIsRunningAndDoorpiHidden)
                await Task.Delay(1500).ConfigureAwait(false);
        }

        private bool UpsertAutoAddedPlatformGames(List<InstalledApp> platformGames)
        {
            var games = LoadGames();
            bool changed = AddInstalledPlatformGames(games, platformGames);
            if (changed) SaveGames(games);
            return changed;
        }

        private bool AddInstalledPlatformGames(List<GameModel> games, IEnumerable<InstalledApp> platformGames)
        {
            bool changed = false;

            foreach (var app in platformGames)
            {
                if (!IsAutoAddEligiblePlatformGame(app))
                    continue;

                string key = !string.IsNullOrEmpty(app.LaunchUrl) ? app.LaunchUrl : app.Path;
                if (string.IsNullOrWhiteSpace(key)) continue;
                if (games.Any(g => InstalledAppMatchesGame(app, g)))
                    continue;

                games.Add(new GameModel
                {
                    Name = app.Name,
                    Path = app.Path,
                    LaunchUrl = app.LaunchUrl,
                    IconBase64 = app.IconBase64,
                    LastPlayed = DateTime.MinValue,
                    DateAdded = DateTime.Now,
                    IsPendingArtwork = true,
                    AutoAddedByBootstrap = true,
                    ArtworkSource = "pending",
                    Source = NormalizeStorePolicyKey(app.Source)
                });
                changed = true;
            }

            return changed;
        }

        private bool RemoveIneligibleAutoAddedPlatformGames()
        {
            var games = LoadGames();
            var removed = games
                .Where(g => g.AutoAddedByBootstrap)
                .Where(g => !IsAutoAddEligiblePlatformGame(new InstalledApp
                {
                    Name = g.Name,
                    Path = g.Path,
                    LaunchUrl = g.LaunchUrl,
                    Source = g.Source
                }))
                .ToList();

            if (removed.Count == 0)
                return false;

            foreach (var game in removed)
            {
                DeleteGameImages(game);
                games.Remove(game);
            }

            SaveGames(games);
            return true;
        }

#if false
        // Fora do beta: Microsoft Store precisa de launch/tracking prÃ³prio antes do auto-add.
        private Task<bool> UpsertAutoAddedMicrosoftStoreAppsAsync(List<InstalledApp> storeApps)
        {
            var mediaApps = LoadMediaApps();
            bool changed = false;

            foreach (var app in storeApps)
            {
                string key = !string.IsNullOrWhiteSpace(app.LaunchUrl) ? app.LaunchUrl : app.Path;
                if (string.IsNullOrWhiteSpace(key)) continue;

                var appKeys = AutoAddKeysForApp(app).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (mediaApps.Any(m => appKeys.Contains(NormalizeAutoAddKey(m.Url))))
                    continue;

                string id = "exe_" + Convert.ToHexString(
                    MD5.HashData(Encoding.UTF8.GetBytes(key)))[..10].ToLowerInvariant();

                mediaApps.Add(new MediaAppModel
                {
                    Id = id,
                    Name = app.Name,
                    Url = key,
                    Type = "exe",
                    MultiUser = false,
                    OwnerUserId = currentUserId,
                    ShareMode = "private",
                    DateAdded = DateTime.Now
                });
                changed = true;
            }

            if (changed)
            {
                SaveMediaApps(mediaApps);
                SendMediaAppsToUI(mediaApps);
            }

            return Task.FromResult(changed);
        }
#endif

        private async Task CacheSteamCdnImagesForExistingGamesAsync(string owner, long generation)
        {
            if (!IsCurrentSession(owner, generation)) return;
            var games = LoadGames();


            foreach (var game in games.Where(g => g.AutoAddedByBootstrap && g.ArtworkSource == "steam-cdn" && !g.IsPendingArtwork).ToList())
            {
                await WaitForGameSessionIdleAsync().ConfigureAwait(false);
                if (!IsCurrentSession(owner, generation)) return;

                if (!string.IsNullOrEmpty(game.GridImage) && game.GridImage.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase))
                    continue;

                string? appId = !string.IsNullOrEmpty(game.LaunchUrl) && game.LaunchUrl.StartsWith("steam://run/", StringComparison.OrdinalIgnoreCase)
                    ? game.LaunchUrl.Replace("steam://run/", "").Trim()
                    : null;
                if (string.IsNullOrWhiteSpace(appId)) continue;

                var safeName = "steam_" + StableAssetName(appId);
                var assets = BuildSteamCdnAssets(appId);

                var gridTask = DownloadImageAsync(assets.Grid, gridFolder, safeName);
                var horizontalTask = DownloadImageAsync(assets.Horizontal, gridHorizontalFolder, safeName + "_h");
                var heroTask = DownloadImageAsync(assets.Hero, heroFolder, safeName);
                var logoTask = DownloadImageAsync(assets.Logo, logoFolder, safeName + "_logo");

                await Task.WhenAll(gridTask, horizontalTask, heroTask, logoTask).ConfigureAwait(false);
                if (!IsCurrentSession(owner, generation)) return;

                if (gridTask.Result == null || heroTask.Result == null)
                {
                    game.GridImage = "";
                    game.GridStaticImage = "";
                    game.GridHorizontalImage = "";
                    game.GridHorizontalStaticImage = "";
                    game.HeroImage = "";
                    game.HeroStaticImage = "";
                    game.LogoImage = "";
                    game.LogoStaticImage = "";
                    game.IsPendingArtwork = true;
                    game.ArtworkSource = "pending";

                    SaveGameArtwork(games, game);
                    continue;
                }

                game.GridImage = $"https://data.local/images/grid/{Path.GetFileName(gridTask.Result)}";
                game.GridStaticImage = "";
                if (horizontalTask.Result != null)
                {
                    game.GridHorizontalImage = $"https://data.local/images/grid-horizontal/{Path.GetFileName(horizontalTask.Result)}";
                    game.GridHorizontalStaticImage = "";
                }
                game.GridSourceUrl = assets.Grid;
                game.GridHorizontalSourceUrl = assets.Horizontal;
                game.HeroSourceUrl = assets.Hero;
                game.HeroImage = $"https://data.local/images/hero/{Path.GetFileName(heroTask.Result)}";
                game.HeroStaticImage = "";
                if (logoTask.Result != null)
                {
                    game.LogoImage = $"https://data.local/images/logo/{Path.GetFileName(logoTask.Result)}";
                    game.LogoStaticImage = "";
                }
                game.ArtworkSource = "steam-cdn-local";

                SaveGameArtwork(games, game);
                _ = Dispatcher.BeginInvoke(() => { if (IsCurrentSession(owner, generation)) SendGameUpdateToUI(game); });
            }


        }

        private async Task EnrichPendingPlatformArtworkAsync(string owner, long generation)
        {
            if (!IsCurrentSession(owner, generation)) return;
            var pending = LoadGames().Where(g => g.AutoAddedByBootstrap && g.IsPendingArtwork).ToList();
            if (pending.Count == 0) return;
            bool useSteamGrid = LoadUserProfile().PreferredArtworkProvider == "steamgrid";
            foreach (var game in pending)
            {
                try
                {
                    await WaitForGameSessionIdleAsync().ConfigureAwait(false);
                    if (!IsCurrentSession(owner, generation)) return;
                    var steamAppId = ExtractSteamAppId(new InstalledApp { LaunchUrl = game.LaunchUrl, Source = game.Source, Path = game.Path });
                    var match = steamAppId == null
                        ? await IdentifyImportedGameAsync(game, "", owner, generation).ConfigureAwait(false) : null;
                    await CompleteImportArtworkAsync(owner, generation, game, match, useSteamGrid, steamAppId).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Artwork] Falha ao enriquecer {game.Name}: {ex.Message}");
                }
            }
        }

        private async Task RefreshSessionLibraryAsync(string owner, long generation)
        {
            if (!IsCurrentSession(owner, generation) || !IsCurrentUserSystemOwner()) return;
            string directory = Path.Combine(dataFolder, "users", owner);
            string path = Path.Combine(directory, "library-bootstrap.json");
            await _cacheLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (!IsCurrentSession(owner, generation)) return;
                var snapshot = Doorpi.Storage.StateStorage.ReadSnapshot(new[] { path });
                var state = snapshot.Documents[path] is string json
                    ? JsonSerializer.Deserialize<LibraryBootstrapState>(json) ?? throw new InvalidDataException("Bootstrap inválido.")
                    : new LibraryBootstrapState();
                if (state.PlatformAutoAddCompleted) return;

                using var phase = BootStartupTrace.Measure("session-platform-discovery");
                var cache = LoadVersionedAppCache(Path.Combine(directory, "appcache.json"), owner);
                bool changed = RefreshPlatformFingerprints(cache);
                if (!IsCurrentSession(owner, generation)) return;
                changed |= RefreshAutoAddSuppressions(cache);
                if (changed) SaveAppCache(cache);
                var eligible = CollectCachedPlatformApps(cache).Where(IsAutoAddEligiblePlatformGame).ToList();

                await Dispatcher.InvokeAsync(() =>
                {
                    if (!IsCurrentSession(owner, generation)) return;
                    bool removed = RemoveIneligibleAutoAddedPlatformGames();
                    bool added = UpsertAutoAddedPlatformGames(eligible);
                    state.LastRun = state.CompletedAt = DateTime.Now;
                    state.PlatformAutoAddCompleted = true;
                    Doorpi.Storage.StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [path] = JsonSerializer.Serialize(state) }, snapshot.Revisions);
                    if (added || removed) LoadGamesIntoUI();
                });
            }
            finally { _cacheLock.Release(); }
        }

        private async Task AddWebMediaAppAsync(string name, string url)
        {
            try
            {
                string owner = currentUserId, mediaPath = mediaFile;
                long generation = _themeProfileGeneration;
                long revision = Doorpi.Storage.StateStorage.GetRevision(mediaPath);
                var profile = LoadUserProfile();
                var existing = LoadMediaAppsForUser(owner);
                if (existing.Any(a => string.Equals(a.Url, url, StringComparison.OrdinalIgnoreCase)))
                {
                    Dispatcher.Invoke(() =>
                        webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"hideLoading\"}"));
                    return;
                }

                string id = "web_" + Convert.ToHexString(
                    System.Security.Cryptography.MD5.HashData(
                        System.Text.Encoding.UTF8.GetBytes(url)))[..10].ToLower();

                (string? gridUrl, string? horizontalUrl, string? heroUrl, string? logoUrl) =
                    profile.PreferredArtworkProvider == "steamgrid" ? await TryFetchByName(name) : default;

                string safeName = id;
                string? localGrid = gridUrl != null ? await DownloadImageAsync(gridUrl, gridFolder, safeName) : null;
                string? localHorizontal = horizontalUrl != null ? await DownloadImageAsync(horizontalUrl, gridHorizontalFolder, safeName + "_h") : null;
                string? localHero = heroUrl != null ? await DownloadImageAsync(heroUrl, heroFolder, safeName) : null;
                string? localLogo = logoUrl != null ? await DownloadImageAsync(logoUrl, logoFolder, safeName + "_logo") : null;

                string grid = localGrid != null ? $"https://data.local/images/grid/{Path.GetFileName(localGrid)}" : "";
                string hero = localHero != null ? $"https://data.local/images/hero/{Path.GetFileName(localHero)}" : "";
                if (grid.Length == 0 || hero.Length == 0)
                {
                    var site = await WebsiteArtworkAsync(url, id);
                    if (hero.Length == 0 && site.Banner != null) hero = $"https://data.local/images/hero/{Path.GetFileName(site.Banner)}";
                    if (grid.Length == 0) grid = site.Icon == null ? hero : $"https://data.local/images/grid/{Path.GetFileName(site.Icon)}";
                }
                if (!IsCurrentSession(owner, generation)) return;

                var app = new MediaAppModel
                {
                    Id = id,
                    Name = name,
                    Url = url,
                    Type = "browser",
                    MultiUser = true,
                    OwnerUserId = owner,
                    ShareMode = "private",
                    GridImage = grid,
                    GridHorizontalImage = localHorizontal != null ? $"https://data.local/images/grid-horizontal/{Path.GetFileName(localHorizontal)}" : hero.Length > 0 ? hero : grid,
                    HeroImage = hero,
                    LogoImage = localLogo != null ? $"https://data.local/images/logo/{Path.GetFileName(localLogo)}" : "",
                    DateAdded = DateTime.Now
                };

                existing.Add(app);
                SaveMediaAppsForSpecificUser(existing, owner, mediaPath, revision);
                SendMediaAppsToUI(existing);
            }
            finally
            {
                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"hideLoading\"}"));
            }
        }

        private async Task AddMultipleMediaAppsAsync(List<InstalledApp> selectedApps)
        {
            try
            {
                string owner = currentUserId, mediaPath = mediaFile;
                long generation = _themeProfileGeneration;
                long revision = Doorpi.Storage.StateStorage.GetRevision(mediaPath);
                bool useSteamGrid = !string.IsNullOrWhiteSpace(GetSteamGridApiKey());
                var existing = LoadMediaAppsForUser(owner);
                int initialCount = existing.Count;

                foreach (var app in selectedApps)
                {
                    if (!IsCurrentSession(owner, generation)) return;
                    if (IsDoorpiInternalApp(app))
                        continue;

                    string key = !string.IsNullOrWhiteSpace(app.LaunchUrl) ? app.LaunchUrl : (app.Path ?? "");
                    if (string.IsNullOrWhiteSpace(key)) continue;
                    if (Path.IsPathRooted(key))
                    {
                        key = ResolveCurrentVersionedExecutablePath(key);
                        if (!File.Exists(key)) continue;
                        app.Path = key;
                    }
                    if (existing.Any(a => string.Equals(a.Url, key, StringComparison.OrdinalIgnoreCase)))
                        continue;

                    string id = "exe_" + Convert.ToHexString(
                        System.Security.Cryptography.MD5.HashData(
                            System.Text.Encoding.UTF8.GetBytes(key)))[..10].ToLower();

                    string? gridUrl = null, horizontalUrl = null, heroUrl = null, logoUrl = null;

                    try
                    {
                        (gridUrl, horizontalUrl, heroUrl, logoUrl) = useSteamGrid ? await TryFetchByName(app.Name) : default;
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine($"[MediaExe] Arte nÃ£o encontrada para {app.Name}: {ex.Message}");
                    }

                    string safeName = id;

                    // DOWNLOAD EM PARALELO DOS 4 ASSETS
                    var tGrid = gridUrl != null ? DownloadImageAsync(gridUrl, gridFolder, safeName) : Task.FromResult<string?>(null);
                    var tHoriz = horizontalUrl != null ? DownloadImageAsync(horizontalUrl, gridHorizontalFolder, safeName + "_h") : Task.FromResult<string?>(null);
                    var tHero = heroUrl != null ? DownloadImageAsync(heroUrl, heroFolder, safeName) : Task.FromResult<string?>(null);
                    var tLogo = logoUrl != null ? DownloadImageAsync(logoUrl, logoFolder, safeName + "_logo") : Task.FromResult<string?>(null);

                    await Task.WhenAll(tGrid, tHoriz, tHero, tLogo);

                    if (!IsCurrentSession(owner, generation)) return;
                    if (useSteamGrid) NotifySteamGridArtworkFallback(app.Name, gridUrl != null, tGrid.Result != null);

                    string iconBase64 = !string.IsNullOrWhiteSpace(app.IconBase64)
                        ? app.IconBase64
                        : (!string.IsNullOrWhiteSpace(app.Path) && File.Exists(app.Path) ? GetCachedIcon(app.Path) : "");

                    existing.Add(new MediaAppModel
                    {
                        Id = id,
                        Name = app.Name,
                        Url = key,
                        Type = "exe",
                        MultiUser = false,
                        OwnerUserId = owner,
                        ShareMode = "private",
                        GridImage = tGrid.Result != null ? $"https://data.local/images/grid/{Path.GetFileName(tGrid.Result)}" : "",
                        GridHorizontalImage = tHoriz.Result != null ? $"https://data.local/images/grid-horizontal/{Path.GetFileName(tHoriz.Result)}" : "",
                        HeroImage = tHero.Result != null ? $"https://data.local/images/hero/{Path.GetFileName(tHero.Result)}" : "",
                        LogoImage = tLogo.Result != null ? $"https://data.local/images/logo/{Path.GetFileName(tLogo.Result)}" : "",
                        IconBase64 = iconBase64,
                        DateAdded = DateTime.Now
                    });


                }

                if (existing.Count == initialCount || !IsCurrentSession(owner, generation)) return;
                SaveMediaAppsForSpecificUser(existing, owner, mediaPath, revision);
                SendMediaAppsToUI(existing);
            }
            finally
            {
                Dispatcher.Invoke(() =>
                    webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"hideLoading\"}"));
            }
        }
        // ========================= ADICIONAR JOGOS =========================

        private readonly SemaphoreSlim _gameAdditionLock = new(1,1);

        private async Task<(int Added, List<string> Existing)> AddMultipleGamesAsync(List<InstalledApp> selectedApps)
        {
            string owner = currentUserId;
            long generation = _themeProfileGeneration;
            string dir = Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
            long revision = Doorpi.Storage.StateStorage.GetRevision(Path.Combine(dir,"user.json"));
            bool Current() => IsCurrentSession(owner, generation);
            var unresolved = new List<GameModel>();
            (int Added, List<string> Existing) result = (0, new List<string>());
            await _gameAdditionLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (Current())
                    result = await Task.Run(() => AddSelectedGamesAsync(selectedApps, dir, owner, generation, revision, unresolved)).ConfigureAwait(false);
            }
            finally
            {
                try { await Dispatcher.InvokeAsync(() => {
                    if (Current())
                    {
                        webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"clearLoadingCards\",\"tab\":\"games\"}");
                        QueueImportReview(unresolved, adoptTitle: true, context: "addition");
                        if (result.Added == 0 && result.Existing.Count > 0 && unresolved.Count == 0)
                        {
                            // showDoorpiToast não existe no frontend padrão. O centro
                            // de notificações é o canal real para avisar que o jogo
                            // já estava na biblioteca e nada foi adicionado.
                            string notice = "Este jogo já está na biblioteca: " + result.Existing[0] + ".";
                            _ = webView.CoreWebView2.ExecuteScriptAsync(
                                "window.DoorpiNotifications?.remove('library-duplicate');" +
                                "window.DoorpiNotifications?.upsert({id:'library-duplicate',title:'Biblioteca',message:" +
                                JsonSerializer.Serialize(notice) + "});");
                        }
                    }
                }); }
                finally { _gameAdditionLock.Release(); }
            }
            return result;
        }

        private async Task<(int Added, List<string> Existing)> AddSelectedGamesAsync(List<InstalledApp> selectedApps, string dir, string owner, long generation,
            long revision, List<GameModel> unresolved)
        {
            int addedCount = 0;
            var existingNames = new List<string>();
            bool current() => IsCurrentSession(owner, generation);
            foreach (var app in selectedApps)
            {
                if (!current()) return (addedCount, existingNames);
                var existingGames = LoadGames();
                if (IsDoorpiInternalApp(app))
                    continue;

                if (!string.IsNullOrWhiteSpace(app.Source) && IsStoreBlockedForCurrentUser(app.Source))
                    continue;

                bool isEmulatorGame = !string.IsNullOrWhiteSpace(app.EmulatorId) &&
                    !string.IsNullOrWhiteSpace(app.RomPath);
                var appEmulatorPaths = (app.EmulatorDiscPaths?.Count > 0
                        ? app.EmulatorDiscPaths
                        : new List<string> { app.RomPath })
                    .Select(NormalizeEmulatorRomPath)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var alreadyExisting = isEmulatorGame
                    ? existingGames.Where(game =>
                        game.EmulatorId.Equals(app.EmulatorId, StringComparison.OrdinalIgnoreCase) &&
                        (game.EmulatorDiscPaths?.Count > 0 ? game.EmulatorDiscPaths : new List<string> { game.RomPath })
                            .Select(NormalizeEmulatorRomPath)
                            .Any(appEmulatorPaths.Contains)).ToList()
                    : existingGames.Where(game => InstalledAppMatchesGame(app, game)).ToList();
                if (alreadyExisting.Count > 0)
                {
                    // O arquivo já está na biblioteca. Ainda assim, uma identidade
                    // pendente precisa passar pela mesma revisão do IGDB em vez de
                    // ficar escondida atrás de um "adicionado" que não mudou nada.
                    unresolved.AddRange(alreadyExisting.Where(Social.LegacyCatalog.NeedsImportCheck)
                        .DistinctBy(game => game.Id));
                    string existingName = alreadyExisting.Select(game => game.Name)
                        .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? app.Name;
                    if (!string.IsNullOrWhiteSpace(existingName) &&
                        !existingNames.Contains(existingName, StringComparer.OrdinalIgnoreCase))
                        existingNames.Add(existingName);
                    continue;
                }

                EmulatorConfigModel? emulatorConfig = null;
                if (isEmulatorGame)
                {
                    emulatorConfig = LoadEmulatorConfigs().FirstOrDefault(item =>
                        item.Id.Equals(app.EmulatorId, StringComparison.OrdinalIgnoreCase));
                    if (emulatorConfig == null || (!File.Exists(app.RomPath) && !Directory.Exists(app.RomPath)))
                        continue;
                }

                var identity = new GameModel
                {
                    Name = app.Name,
                    Path = app.Path,
                    LaunchUrl = app.LaunchUrl,
                    Source = isEmulatorGame ? "emulator" : NormalizeStorePolicyKey(app.Source),
                    EmulatorId = isEmulatorGame ? app.EmulatorId : "",
                    RomPath = isEmulatorGame ? app.RomPath : "",
                    EmulatorDetectedName = isEmulatorGame
                        ? (string.IsNullOrWhiteSpace(app.EmulatorDetectedName) ? app.Name : app.EmulatorDetectedName)
                        : "",
                    LaunchCommand = isEmulatorGame ? app.LaunchCommand : ""
                };
                string stamp = Social.GameExecutable.Stamp(identity);
                void Progress(string stage) => Dispatcher.Invoke(() => {
                    if (current()) webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new {type="gameAdditionProgress",stage,name=app.Name}));
                });
                Progress("addingGameArtwork");
                var result = await Task.Run(()=>ReadAdditionTrophiesAsync(identity,dir)).ConfigureAwait(false);
                if (!current()) return (addedCount, existingNames);
                identity.LocalSteamAppId = result?.App ?? 0;
                int steamId = Social.SocialSnapshot.SteamId(identity);
                string? steamAppId = steamId > 0 ? steamId.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
                string catalogId = emulatorConfig?.CatalogId ?? "";
                var match = steamId > 0 ? null : await MatchIgdbForAdditionAsync(identity, catalogId).ConfigureAwait(false);
                if (!current()) return (addedCount, existingNames);
                var (initialName, originalCatalogTitle) = ResolveInitialAdditionNames(app, identity, catalogId, match);
                string iconBase64 = isEmulatorGame ? "" : !string.IsNullOrWhiteSpace(app.IconBase64)
                    ? app.IconBase64
                    : (!string.IsNullOrWhiteSpace(app.Path) && File.Exists(app.Path) ? GetCachedIcon(app.Path) : "");

                var game = new GameModel
                {
                    Name = initialName,
                    OriginalCatalogTitle = originalCatalogTitle,
                    IgdbId = match?.Id ?? 0,
                    IgdbExecutableStamp = match == null ? "" : stamp,
                    Path = app.Path,
                    LaunchUrl = app.LaunchUrl,
                    IsPendingArtwork = true,
                    ArtworkSource = "pending",
                    IconBase64 = iconBase64,
                    LastPlayed = DateTime.MinValue,
                    DateAdded = DateTime.Now,
                    Source = isEmulatorGame ? "emulator" : NormalizeStorePolicyKey(app.Source),
                    EmulatorId = isEmulatorGame ? app.EmulatorId : "",
                    RomPath = isEmulatorGame ? app.RomPath : "",
                    EmulatorDiscPaths = isEmulatorGame
                        ? (app.EmulatorDiscPaths?.Where(File.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                           ?? new List<string>())
                        : new List<string>(),
                    EmulatorDetectedName = isEmulatorGame
                        ? (string.IsNullOrWhiteSpace(app.EmulatorDetectedName) ? app.Name : app.EmulatorDetectedName)
                        : "",
                    LaunchCommand = isEmulatorGame ? app.LaunchCommand : ""
                };

                if (emulatorConfig != null) RefreshEmulatorGameIcon(game, emulatorConfig);
                bool added = await Dispatcher.InvokeAsync(() => {
                    if (!current()) return false;
                    var latest=LoadGames();
                    if (isEmulatorGame ? latest.Any(g => g.EmulatorId == game.EmulatorId && g.RomPath == game.RomPath)
                        : latest.Any(g=>InstalledAppMatchesGame(app,g))) return false;
                    if (match != null && stamp != Social.GameExecutable.Stamp(game)) throw new OperationCanceledException();
                    CommitGameAddition(latest,game,result,dir,owner,revision);
                    if (isEmulatorGame)
                    {
                        foreach (var discPath in app.EmulatorDiscPaths?.Count > 0 ? app.EmulatorDiscPaths : new List<string>{app.RomPath})
                            UnsuppressEmulatorGame(app.EmulatorId,discPath);
                    }
                    LoadGamesIntoUI();
                    return true;
                });
                if (!added || !current()) continue;
                addedCount++;
                // Storage assigns the persistent key on insertion. Artwork may fail independently.
                var saved = LoadGames().FirstOrDefault(g => g.Path == game.Path && g.LaunchUrl == game.LaunchUrl &&
                    g.EmulatorId == game.EmulatorId && g.RomPath == game.RomPath);
                if (saved == null || !current()) continue;
                if (Social.LegacyCatalog.Unidentified(saved))
                {
                    unresolved.Add(saved);
                    continue;
                }
                try
                {
                    await CompleteImportArtworkAsync(owner, generation, saved, match,
                        LoadUserProfile().PreferredArtworkProvider == "steamgrid", steamAppId, notify: true).ConfigureAwait(false);
                }
                catch (Exception ex) { Debug.WriteLine("[Import] " + ex.Message); }
            }
            return (addedCount, existingNames);
        }
        // ========================= STEAMGRID =========================

        private string PrepareSearchName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return name;
            if (name.Trim().Contains(' ')) return name.Trim();

            string result = Regex.Replace(name, @"([a-z])([A-Z])", "$1 $2");
            result = Regex.Replace(result, @"([A-Z])([A-Z][a-z])", "$1 $2");
            result = Regex.Replace(result, @"([a-zA-Z])(\d)", "$1 $2");
            result = Regex.Replace(result, @"(\d)([a-zA-Z])", "$1 $2");
            return Regex.Replace(result, @"\s+", " ").Trim();
        }

        private async Task<(string?, string?, string?, string?)> FetchGameArtworkAsync(string gameName, string? steamAppId = null)
        {
            bool useSteamGrid = LoadUserProfile().PreferredArtworkProvider == "steamgrid";
            var match = string.IsNullOrEmpty(steamAppId) ? await MatchIgdbAsync(gameName, "").ConfigureAwait(false) : null;
            return await FetchMatchedArtworkAsync(gameName, steamAppId, match, useSteamGrid).ConfigureAwait(false);
        }

        private async Task<(string? Grid, string? Horizontal, string? Hero, string? Logo)> FetchMatchedArtworkAsync(
            string gameName, string? steamAppId, Social.IgdbGame? game, bool useSteamGrid, string? igdbBanner = null,
            string? fallbackGameName = null)
        {
            string title = PrepareSearchName(gameName);
            (string? Grid, string? Horizontal, string? Hero, string? Logo) community = default;
            if (useSteamGrid)
            {
                if (!string.IsNullOrEmpty(steamAppId))
                    community = await TryFetchBySteamAppId(steamAppId);
                if (community == default)
                    community = await TryFetchByName(title);
                if (community == default && !string.IsNullOrWhiteSpace(fallbackGameName))
                {
                    string fallbackTitle = PrepareSearchName(fallbackGameName);
                    if (!string.Equals(fallbackTitle, title, StringComparison.OrdinalIgnoreCase))
                        community = await TryFetchByName(fallbackTitle);
                }
            }
            var vertical = community.Grid ?? IgdbImage(game?.Cover, "cover_big_2x");
            var banner = community.Hero ?? igdbBanner ?? IgdbImage(game?.Landscapes.FirstOrDefault(), "1080p");
            var horizontal = community.Horizontal ?? IgdbImage(game?.Landscapes.FirstOrDefault(), "720p");
            (string? Grid, string? Horizontal, string? Hero, string? Logo) steam = default;
            if (!string.IsNullOrEmpty(steamAppId) && (vertical == null || banner == null || community.Horizontal == null || community.Logo == null))
                steam = await TryFetchFromSteamCDN(steamAppId);
            return (vertical ?? steam.Grid, horizontal ?? steam.Horizontal, banner ?? steam.Hero, community.Logo ?? steam.Logo);
        }

        private async Task<List<int>> ResolveSteamGridGameIdsAsync(string gameName)
        {
            try
            {
                string safe = Uri.EscapeDataString(PrepareSearchName(gameName));
                var json = await SgdbGetStringAsync($"https://www.steamgriddb.com/api/v2/search/autocomplete/{safe}");
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.GetProperty("success").GetBoolean()) return new List<int>();

                var results = doc.RootElement.GetProperty("data");
                if (results.GetArrayLength() == 0) return new List<int>();
                return results.EnumerateArray()
                    .Take(1)
                    .Select(item => item.GetProperty("id").GetInt32())
                    .Distinct()
                    .ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[SGDB] Resolve id falhou: " + ex.Message);
                return new List<int>();
            }
        }

        private async Task<List<SteamGridArtworkResult>> FetchSteamGridImageListAsync(string query, string category)
        {
            var ids = await ResolveSteamGridGameIdsAsync(query).ConfigureAwait(false);
            if (ids.Count == 0) return new List<SteamGridArtworkResult>();

            var artworks = new List<SteamGridArtworkResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (int gameId in ids)
            {
                foreach (string endpoint in SteamGridArtworkEndpoints(gameId, category))
                {
                    foreach (var artwork in await FetchSteamGridArtworkEndpointAsync(endpoint, category).ConfigureAwait(false))
                    {
                        if (!seen.Add(artwork.Url)) continue;
                        artworks.Add(artwork);
                        if (artworks.Count >= 36) return artworks;
                    }
                }
            }

            return artworks;
        }

        private static IEnumerable<string> SteamGridArtworkEndpoints(int gameId, string category)
        {
            if (category == "vertical")
            {
                yield return $"grids/game/{gameId}?dimensions=600x900,342x482,660x930&types=static,animated&sort=score&nsfw=false&humor=any";
                yield return $"grids/game/{gameId}?dimensions=600x900&types=static,animated&sort=score&nsfw=false&humor=any";
                yield return $"grids/game/{gameId}?types=static,animated&sort=score&nsfw=false&humor=any";
            }
            else if (category == "horizontal")
            {
                yield return $"grids/game/{gameId}?dimensions=460x215,920x430&types=static,animated&sort=score&nsfw=false&humor=any";
                yield return $"grids/game/{gameId}?dimensions=920x430&types=static,animated&sort=score&nsfw=false&humor=any";
                yield return $"grids/game/{gameId}?dimensions=460x215&types=static,animated&sort=score&nsfw=false&humor=any";
                yield return $"grids/game/{gameId}?types=static,animated&sort=score&nsfw=false&humor=any";
            }
            else if (category == "banner")
            {
                yield return $"heroes/game/{gameId}?types=static,animated&sort=score&nsfw=false&humor=any";
            }
            else if (category == "logo")
            {
                yield return $"logos/game/{gameId}?types=static,animated&sort=score&nsfw=false&humor=any";
            }
        }

        private async Task<List<SteamGridArtworkResult>> FetchSteamGridArtworkEndpointAsync(string endpoint, string category)
        {
            try
            {
                var json = await SgdbGetStringAsync($"https://www.steamgriddb.com/api/v2/{endpoint}");
                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.GetProperty("success").GetBoolean()) return new List<SteamGridArtworkResult>();

                var results = new List<SteamGridArtworkResult>();
                foreach (var item in doc.RootElement.GetProperty("data").EnumerateArray())
                {
                    // Defesa em profundidade: mesmo que uma resposta de cache ou da API
                    // ignore o filtro da URL, o Doorpi nunca entrega arte marcada como NSFW.
                    if (SteamGridArtworkIsNsfw(item)) continue;
                    if (!SteamGridArtworkMatchesCategory(item, category)) continue;
                    if (!item.TryGetProperty("url", out var urlEl)) continue;

                    string url = urlEl.GetString() ?? "";
                    if (string.IsNullOrWhiteSpace(url)) continue;
                    string thumb = item.TryGetProperty("thumb", out var thumbEl)
                        ? thumbEl.GetString() ?? ""
                        : "";
                    if (string.IsNullOrWhiteSpace(thumb)) thumb = url;

                    bool isAnimated = thumb.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)
                        || url.EndsWith(".webm", StringComparison.OrdinalIgnoreCase);
                    if (item.TryGetProperty("type", out var typeEl))
                        isAnimated |= string.Equals(typeEl.GetString(), "animated", StringComparison.OrdinalIgnoreCase);

                    results.Add(new SteamGridArtworkResult
                    {
                        Url = url,
                        Thumb = thumb,
                        Width = item.TryGetProperty("width", out var w) && w.TryGetInt32(out int width) ? width : 0,
                        Height = item.TryGetProperty("height", out var h) && h.TryGetInt32(out int height) ? height : 0,
                        IsAnimated = isAnimated
                    });
                }

                return results;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[SGDB] Lista de imagens falhou: " + ex.Message);
                return new List<SteamGridArtworkResult>();
            }
        }

        private static bool SteamGridArtworkMatchesCategory(JsonElement item, string category)
        {
            if (category is "banner" or "logo") return true;
            if (!item.TryGetProperty("width", out var widthEl) ||
                !item.TryGetProperty("height", out var heightEl) ||
                !widthEl.TryGetInt32(out int width) ||
                !heightEl.TryGetInt32(out int height) ||
                width <= 0 || height <= 0)
            {
                return true;
            }

            double ratio = width / (double)height;
            return category == "horizontal"
                ? ratio >= 1.85 && ratio <= 2.35
                : ratio < 1.0;
        }

        private static bool SteamGridArtworkIsNsfw(JsonElement item)
            => item.TryGetProperty("nsfw", out var nsfwEl) &&
               nsfwEl.ValueKind == JsonValueKind.True;

        private async Task<(string?, string?, string?, string?)> TryFetchFromSteamCDN(string appId)
        {
            try
            {
                string grid = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_600x900.jpg";
                string horizontal = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/header.jpg";
                string hero = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/library_hero.jpg";
                string logo = $"https://cdn.cloudflare.steamstatic.com/steam/apps/{appId}/logo.png";

                using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(1200));
                var response = await httpClient.SendAsync(
                    new HttpRequestMessage(HttpMethod.Head, grid),
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode) return (null, null, null, null);

                return (grid, horizontal, hero, logo);
            }
            catch { return (null, null, null, null); }
        }

        private async Task<(string?, string?, string?, string?)> TryFetchBySteamAppId(string steamAppId)
        {
            try
            {
                var json = await SgdbGetStringAsync($"https://www.steamgriddb.com/api/v2/games/steam/{steamAppId}");


                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.GetProperty("success").GetBoolean()) return (null, null, null, null);

                int id = doc.RootElement.GetProperty("data").GetProperty("id").GetInt32();
                return await FetchAssetsByGameId(id);
            }
            catch { return (null, null, null, null); }
        }

        private async Task<(string?, string?, string?, string?)> TryFetchByName(
            string gameName,
            int preferredArtworkIndex = 0)
        {
            try
            {
                string safe = Uri.EscapeDataString(gameName);
                var json = await SgdbGetStringAsync($"https://www.steamgriddb.com/api/v2/search/autocomplete/{safe}");

                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.GetProperty("success").GetBoolean()) return (null, null, null, null);

                var results = doc.RootElement.GetProperty("data");
                if (results.GetArrayLength() == 0) return (null, null, null, null);

                int id = results[0].GetProperty("id").GetInt32();
                return await FetchAssetsByGameId(id, preferredArtworkIndex).ConfigureAwait(false);
            }
            catch { return (null, null, null, null); }
        }

        private async Task<(string?, string?, string?, string?)> FetchAssetsByGameId(
            int id,
            int preferredArtworkIndex = 0)
        {
            var gridTask = GetFirstImageUrl(
                $"grids/game/{id}?dimensions=600x900,342x482,660x930&types=static&sort=score&nsfw=false",
                preferredArtworkIndex);
            var horizontalTask = GetFirstImageUrl(
                $"grids/game/{id}?dimensions=460x215,920x430&types=static&sort=score&nsfw=false",
                preferredArtworkIndex);
            var heroTask = GetFirstImageUrl(
                $"heroes/game/{id}?types=static&sort=score&nsfw=false",
                preferredArtworkIndex);
            var logoTask = GetFirstImageUrl(
                $"logos/game/{id}?types=static&sort=score&nsfw=false",
                preferredArtworkIndex);

            await Task.WhenAll(gridTask, horizontalTask, heroTask, logoTask).ConfigureAwait(false);

            return (gridTask.Result, horizontalTask.Result, heroTask.Result, logoTask.Result);
        }

        private async Task<string?> GetFirstImageUrl(string endpoint, int preferredArtworkIndex = 0)
        {
            try
            {
                string url = $"https://www.steamgriddb.com/api/v2/{endpoint}";
                var json = await SgdbGetStringAsync(url);


                using var doc = JsonDocument.Parse(json);
                if (!doc.RootElement.GetProperty("success").GetBoolean()) return null;

                var data = doc.RootElement.GetProperty("data");
                var urls = new List<string>();
                foreach (var item in data.EnumerateArray())
                {
                    if (SteamGridArtworkIsNsfw(item)) continue;
                    if (item.TryGetProperty("url", out var urlEl) &&
                        !string.IsNullOrWhiteSpace(urlEl.GetString()))
                    {
                        urls.Add(urlEl.GetString()!);
                    }
                }
                if (urls.Count == 0) return null;
                return preferredArtworkIndex >= 0 && preferredArtworkIndex < urls.Count
                    ? urls[preferredArtworkIndex]
                    : urls[0];
            }
            catch (Exception ex) { Debug.WriteLine("Erro ao buscar imagem: " + ex.Message); return null; }
        }

        private async Task<string?> TryGetSteamGridImageUrlByIdAsync(int gridId)
        {
            foreach (string endpoint in new[] { $"grids/id/{gridId}", $"grids/{gridId}" })
            {
                try
                {
                    var json = await SgdbGetStringAsync($"https://www.steamgriddb.com/api/v2/{endpoint}").ConfigureAwait(false);
                    using var doc = JsonDocument.Parse(json);
                    if (!doc.RootElement.TryGetProperty("success", out var successEl) || !successEl.GetBoolean())
                        continue;
                    if (!doc.RootElement.TryGetProperty("data", out var dataEl))
                        continue;

                    if (dataEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in dataEl.EnumerateArray())
                            if (!SteamGridArtworkIsNsfw(item) && item.TryGetProperty("url", out var urlEl))
                                return urlEl.GetString();
                    }
                    else if (dataEl.ValueKind == JsonValueKind.Object &&
                             !SteamGridArtworkIsNsfw(dataEl) &&
                             dataEl.TryGetProperty("url", out var urlEl))
                    {
                        return urlEl.GetString();
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[SGDB] Grid por ID {gridId} falhou em {endpoint}: {ex.Message}");
                }
            }

            return null;
        }

        private static bool IsLocalFileAnimated(string localFilePath)
        {
            if (string.IsNullOrEmpty(localFilePath) || !File.Exists(localFilePath))
                return false;
            try
            {
                var header = new byte[256];
                using var fs = new FileStream(localFilePath, FileMode.Open,
                                               FileAccess.Read, FileShare.Read);
                int read = fs.Read(header, 0, header.Length);

                // GIF: magic bytes G I F
                if (read >= 3 && header[0] == 0x47 && header[1] == 0x49 && header[2] == 0x46)
                    return true;

                // APNG: chunk acTL | WebP ANIM
                byte[] ACTL = { 0x61, 0x63, 0x54, 0x4C };
                byte[] ANIM = { 0x41, 0x4E, 0x49, 0x4D };
                for (int i = 0; i < read - 4; i++)
                {
                    if (header[i] == ACTL[0] && header[i + 1] == ACTL[1] &&
                        header[i + 2] == ACTL[2] && header[i + 3] == ACTL[3]) return true;
                    if (header[i] == ANIM[0] && header[i + 1] == ANIM[1] &&
                        header[i + 2] == ANIM[2] && header[i + 3] == ANIM[3]) return true;
                }
            }
            catch { }
            return false;
        }

        private (string Folder, string UrlFolder, string Suffix) ArtworkTargetForCategory(string category)
            => category switch
            {
                "horizontal" => (gridHorizontalFolder, "grid-horizontal", "_h"),
                "banner" => (heroFolder, "hero", "_hero"),
                "logo" => (logoFolder, "logo", "_logo"),
                _ => (gridFolder, "grid", "_grid")
            };

        private static string ExtensionForImagePath(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext is ".png" or ".jpg" or ".jpeg" or ".webp" or ".gif" ? ext : ".png";
        }

        private async Task<string?> CopyLocalArtworkAsync(string sourcePath, string folder, string name)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath)) return null;
                Directory.CreateDirectory(folder);
                string fullPath = Path.Combine(folder, name + ExtensionForImagePath(sourcePath));
                await using var source = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                await using var target = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.None);
                await source.CopyToAsync(target);
                return fullPath;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Artwork] Copia local falhou: " + ex.Message);
                return null;
            }
        }

        private static readonly HashSet<string> SupportedTrailerExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".mp4", ".webm", ".mov", ".m4v", ".ogv", ".ogg"
        };

        private void DeleteManagedTrailer(string source)
        {
            try
            {
                if (!Uri.TryCreate(source, UriKind.Absolute, out var uri) ||
                    !uri.Host.Equals("data.local", StringComparison.OrdinalIgnoreCase) ||
                    !uri.AbsolutePath.Contains("/trailers/", StringComparison.OrdinalIgnoreCase))
                    return;

                string root = Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string relative = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'))
                    .Replace('/', Path.DirectorySeparatorChar);
                string fullPath = Path.GetFullPath(Path.Combine(dataFolder, relative));
                if (fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(fullPath))
                    File.Delete(fullPath);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Trailer] Não foi possível remover o arquivo anterior: " + ex.Message);
            }
        }

        private async Task<(bool Success, string Source, string Type)> SaveGameTrailerAsync(
            string gameId,
            string requestedSource,
            string requestedType,
            string previousSource)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(requestedSource))
                {
                    DeleteManagedTrailer(previousSource);
                    return (true, "", "");
                }

                if (requestedType.Equals("local", StringComparison.OrdinalIgnoreCase))
                {
                    string sourcePath = Path.GetFullPath(requestedSource);
                    string extension = Path.GetExtension(sourcePath).ToLowerInvariant();
                    if (!File.Exists(sourcePath) || !SupportedTrailerExtensions.Contains(extension))
                        return (false, "", "");

                    string trailerFolder = Path.Combine(dataFolder, "users", currentUserId, "trailers");
                    Directory.CreateDirectory(trailerFolder);
                    string hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(gameId)))[..16].ToLowerInvariant();
                    string destination = Path.Combine(trailerFolder, hash + extension);

                    if (string.Equals(sourcePath, destination, StringComparison.OrdinalIgnoreCase))
                    {
                        string existingSource = $"https://data.local/users/{Uri.EscapeDataString(currentUserId)}/trailers/{Uri.EscapeDataString(Path.GetFileName(destination))}";
                        return (true, existingSource, "local");
                    }

                    await using (var sourceStream = new FileStream(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read))
                    await using (var destinationStream = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
                        await sourceStream.CopyToAsync(destinationStream).ConfigureAwait(false);

                    string savedSource = $"https://data.local/users/{Uri.EscapeDataString(currentUserId)}/trailers/{Uri.EscapeDataString(Path.GetFileName(destination))}";
                    if (!string.Equals(previousSource, savedSource, StringComparison.OrdinalIgnoreCase))
                        DeleteManagedTrailer(previousSource);
                    return (true, savedSource, "local");
                }

                if (!Uri.TryCreate(requestedSource, UriKind.Absolute, out var remoteUri) ||
                    (remoteUri.Scheme != Uri.UriSchemeHttp && remoteUri.Scheme != Uri.UriSchemeHttps))
                    return (false, "", "");

                bool isYoutube = remoteUri.Host.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
                                 remoteUri.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase);
                DeleteManagedTrailer(previousSource);
                return (true, remoteUri.AbsoluteUri, isYoutube ? "youtube" : "url");
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Trailer] Falha ao salvar: " + ex.Message);
                return (false, "", "");
            }
        }

        private static void ApplyArtworkUrlToGame(GameModel game, string category, string url)
        {
            if (category == "horizontal")
            {
                game.GridHorizontalImage = url;
                game.GridHorizontalStaticImage = "";
                game.GridHorizontalSourceUrl = IsRemoteArtworkUrl(url) ? url : "";
            }
            else if (category == "banner")
            {
                game.HeroImage = url;
                game.HeroStaticImage = "";
                game.HeroSourceUrl = IsRemoteArtworkUrl(url) ? url : "";
            }
            else if (category == "logo") { game.LogoImage = url; game.LogoStaticImage = ""; }
            else
            {
                game.GridImage = url;
                game.GridStaticImage = "";
                game.GridSourceUrl = IsRemoteArtworkUrl(url) ? url : "";
            }
        }

        private static void ApplyArtworkUrlToMedia(MediaAppModel media, string category, string url)
        {
            if (category == "horizontal") { media.GridHorizontalImage = url; media.GridHorizontalStaticImage = ""; }
            else if (category == "banner") { media.HeroImage = url; media.HeroStaticImage = ""; }
            else if (category == "logo") { media.LogoImage = url; media.LogoStaticImage = ""; }
            else { media.GridImage = url; media.GridStaticImage = ""; }
        }

        private static void ApplyArtworkUrlToStore(MediaAppModel store, string category, string url)
        {
            if (category == "horizontal") { store.GridHorizontalImage = url; store.GridHorizontalStaticImage = ""; }
            else if (category == "banner") { store.HeroImage = url; store.HeroStaticImage = ""; }
            else if (category == "logo") { store.LogoImage = url; store.LogoStaticImage = ""; }
            else { store.GridImage = url; store.GridStaticImage = ""; }
        }

        private static string StaticTypeForArtworkCategory(string category)
            => category switch
            {
                "horizontal" => "HorizontalStatic",
                "banner" => "HeroStatic",
                "logo" => "LogoStatic",
                _ => "GridStatic"
            };

        private static IEnumerable<string> ArtworkUrlsForCategory(GameModel game, string category)
            => category switch
            {
                "horizontal" => new[] { game.GridHorizontalImage, game.GridHorizontalStaticImage },
                "banner" => new[] { game.HeroImage, game.HeroStaticImage },
                "logo" => new[] { game.LogoImage, game.LogoStaticImage },
                _ => new[] { game.GridImage, game.GridStaticImage }
            };

        private static IEnumerable<string> ArtworkUrlsForCategory(MediaAppModel app, string category)
            => category switch
            {
                "horizontal" => new[] { app.GridHorizontalImage, app.GridHorizontalStaticImage },
                "banner" => new[] { app.HeroImage, app.HeroStaticImage },
                "logo" => new[] { app.LogoImage, app.LogoStaticImage },
                _ => new[] { app.GridImage, app.GridStaticImage }
            };

        private static string ArtworkReplacementKey(string entityId, string imageType)
            => entityId + "\n" + imageType;

        private void QueuePendingArtworkReplacement(string entityId, string imageType, IEnumerable<string> oldUrls)
        {
            string key = ArtworkReplacementKey(entityId, imageType);
            lock (_artworkReplacementLock)
            {
                if (!_pendingArtworkCleanup.TryGetValue(key, out var pending))
                {
                    pending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    _pendingArtworkCleanup[key] = pending;
                }

                foreach (string url in oldUrls.Where(url => !string.IsNullOrWhiteSpace(url)))
                    pending.Add(url);
            }
        }

        private List<string> GetPendingArtworkTypes(string entityId)
        {
            string prefix = entityId + "\n";
            lock (_artworkReplacementLock)
            {
                return _pendingArtworkCleanup.Keys
                    .Where(key => key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    .Select(key => key[prefix.Length..])
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }

        private void CompletePendingArtworkReplacement(string entityId, string imageType)
        {
            HashSet<string>? oldUrls = null;
            lock (_artworkReplacementLock)
            {
                string key = ArtworkReplacementKey(entityId, imageType);
                if (_pendingArtworkCleanup.TryGetValue(key, out oldUrls))
                    _pendingArtworkCleanup.Remove(key);
            }

            if (oldUrls != null)
                CleanupSupersededHomeArtwork(oldUrls);
        }

        private void CleanupSupersededHomeArtwork(IEnumerable<string> urls)
        {
            foreach (string url in urls
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
                        !uri.Host.Equals("data.local", StringComparison.OrdinalIgnoreCase))
                        continue;

                    // Qualquer referência JSON, inclusive as artes dedicadas do histórico
                    // de todos os perfis, torna o arquivo permanente e impede sua remoção.
                    bool referenced = Doorpi.Storage.StateStorage.EnumerateDocuments(dataFolder, "*.json", recursive: true)
                        .Any(file =>
                        {
                            try
                            {
                                return SafeReadAllText(file).Contains(url, StringComparison.OrdinalIgnoreCase);
                            }
                            catch
                            {
                                return true;
                            }
                        });
                    if (referenced) continue;

                    string relativePath = Uri.UnescapeDataString(uri.AbsolutePath).TrimStart('/');
                    string fullPath = Path.GetFullPath(Path.Combine(
                        dataFolder,
                        relativePath.Replace('/', Path.DirectorySeparatorChar)));
                    string dataRoot = Path.GetFullPath(dataFolder)
                        .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    if (!fullPath.StartsWith(dataRoot, StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (File.Exists(fullPath))
                    {
                        File.Delete(fullPath);
                        Debug.WriteLine($"[Artwork] Arte substituída removida: {fullPath}");
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Artwork] Falha ao limpar arte substituída '{url}': {ex.Message}");
                }
            }
        }


        private async Task<Dictionary<string, string>> SaveSelectedStoreArtworkAsync(
            string storeId,
            JsonElement imagesEl,
            bool localFiles,
            Action<string, long, long?>? reportProgress = null)
        {
            var patch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string safeName = "store_edit_" + StableAssetName(storeId + DateTime.UtcNow.Ticks);

            var selected = imagesEl.EnumerateObject()
                .Where(p => !string.IsNullOrWhiteSpace(p.Value.GetString()))
                .Select(p => (Category: p.Name, Value: p.Value.GetString() ?? ""))
                .ToList();

            if (selected.Count == 0) return patch;

            var stores = LoadStoreLaunchers();
            var store = stores.FirstOrDefault(s =>
                string.Equals(s.Id, storeId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(s.Url, storeId, StringComparison.OrdinalIgnoreCase));
            if (store == null) return patch;
            var immediateCleanup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in selected)
            {
                var target = ArtworkTargetForCategory(item.Category);
                string? local = localFiles
                    ? await CopyLocalArtworkAsync(item.Value, target.Folder, safeName + target.Suffix).ConfigureAwait(false)
                    : await DownloadImageAsync(
                        item.Value,
                        target.Folder,
                        safeName + target.Suffix,
                        SelectedArtworkDownloadTimeoutMs,
                        (received, total) => reportProgress?.Invoke(
                            item.Category,
                            received,
                            total)).ConfigureAwait(false);
                if (local == null) continue;

                string url = $"https://data.local/images/{target.UrlFolder}/{Path.GetFileName(local)}";
                var oldUrls = ArtworkUrlsForCategory(store, item.Category).ToList();
                ApplyArtworkUrlToStore(store, item.Category, url);
                if (IsLocalFileAnimated(local))
                    QueuePendingArtworkReplacement(storeId, StaticTypeForArtworkCategory(item.Category), oldUrls);
                else
                    immediateCleanup.UnionWith(oldUrls);
                patch[item.Category] = url;
            }

            if (patch.Count > 0)
            {
                SaveStoreLaunchers(stores);
                CleanupSupersededHomeArtwork(immediateCleanup);
            }
            return patch;
        }

        private async Task<Dictionary<string, string>> SaveSelectedArtworkAsync(
            string entityId,
            string entityName,
            bool isMedia,
            JsonElement imagesEl,
            bool localFiles,
            Action<string, long, long?>? reportProgress = null)
        {
            var patch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string safeName = "edit_" + StableAssetName(entityId + DateTime.UtcNow.Ticks);

            var selected = imagesEl.EnumerateObject()
                .Where(p => !string.IsNullOrWhiteSpace(p.Value.GetString()))
                .Select(p => (Category: p.Name, Value: p.Value.GetString() ?? ""))
                .ToList();

            if (selected.Count == 0) return patch;

            if (!isMedia)
            {
                var games = LoadGames();
                var game = games.FirstOrDefault(g =>
                    string.Equals(g.Path, entityId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(g.LaunchUrl, entityId, StringComparison.OrdinalIgnoreCase));
                string normalizedEntityName = NormalizeGameName(entityName);
                if (!string.IsNullOrWhiteSpace(normalizedEntityName) &&
                    (game == null || NormalizeGameName(game.Name) != normalizedEntityName))
                {
                    game = games.FirstOrDefault(g => NormalizeGameName(g.Name) == normalizedEntityName);
                }
                if (game == null) return patch;
                var immediateCleanup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in selected)
                {
                    var target = ArtworkTargetForCategory(item.Category);
                    string? local = localFiles
                        ? await CopyLocalArtworkAsync(item.Value, target.Folder, safeName + target.Suffix).ConfigureAwait(false)
                        : await DownloadImageAsync(
                            item.Value,
                            target.Folder,
                            safeName + target.Suffix,
                            SelectedArtworkDownloadTimeoutMs,
                            (received, total) => reportProgress?.Invoke(
                                item.Category,
                                received,
                                total)).ConfigureAwait(false);
                    if (local == null) continue;
                    string url = $"https://data.local/images/{target.UrlFolder}/{Path.GetFileName(local)}";
                    var oldUrls = ArtworkUrlsForCategory(game, item.Category).ToList();
                    ApplyArtworkUrlToGame(game, item.Category, url);
                    if (IsLocalFileAnimated(local))
                        QueuePendingArtworkReplacement(entityId, StaticTypeForArtworkCategory(item.Category), oldUrls);
                    else
                        immediateCleanup.UnionWith(oldUrls);
                    if (!localFiles && item.Category == "vertical") game.GridSourceUrl = item.Value;
                    if (!localFiles && item.Category == "horizontal") game.GridHorizontalSourceUrl = item.Value;
                    if (!localFiles && item.Category == "banner") game.HeroSourceUrl = item.Value;
                    patch[item.Category] = url;
                }

                if (patch.Count > 0)
                {
                    SaveGames(games);
                    CleanupSupersededHomeArtwork(immediateCleanup);
                }
            }
            else
            {
                var medias = LoadMediaAppsForUser(currentUserId);
                var media = medias.FirstOrDefault(m =>
                    string.Equals(m.Id, entityId, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(m.Url, entityId, StringComparison.OrdinalIgnoreCase));
                if (media == null || media.IsSharedFromOtherUser) return patch;
                var immediateCleanup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in selected)
                {
                    var target = ArtworkTargetForCategory(item.Category);
                    string? local = localFiles
                        ? await CopyLocalArtworkAsync(item.Value, target.Folder, safeName + target.Suffix).ConfigureAwait(false)
                        : await DownloadImageAsync(
                            item.Value,
                            target.Folder,
                            safeName + target.Suffix,
                            SelectedArtworkDownloadTimeoutMs,
                            (received, total) => reportProgress?.Invoke(
                                item.Category,
                                received,
                                total)).ConfigureAwait(false);
                    if (local == null) continue;
                    string url = $"https://data.local/images/{target.UrlFolder}/{Path.GetFileName(local)}";
                    var oldUrls = ArtworkUrlsForCategory(media, item.Category).ToList();
                    ApplyArtworkUrlToMedia(media, item.Category, url);
                    if (IsLocalFileAnimated(local))
                        QueuePendingArtworkReplacement(entityId, StaticTypeForArtworkCategory(item.Category), oldUrls);
                    else
                        immediateCleanup.UnionWith(oldUrls);
                    patch[item.Category] = url;
                }

                if (patch.Count > 0)
                {
                    SaveMediaApps(medias);
                    CleanupSupersededHomeArtwork(immediateCleanup);
                }
            }

            return patch;
        }

        private Task<Dictionary<string, string>> SaveSelectedHistoryArtworkAsync(string gameId, string gameName, JsonElement imagesEl)
        {
            var patch = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string profileId = currentUserId;

            var selected = imagesEl.EnumerateObject()
                .Where(property => property.Name is "vertical" or "horizontal" or "banner")
                .Select(property => (Category: property.Name, Value: property.Value.GetString() ?? ""))
                .Where(item => Uri.TryCreate(item.Value, UriKind.Absolute, out var uri) &&
                               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                .ToList();

            if (selected.Count == 0) return Task.FromResult(patch);
            GameHistoryEntry? sourceGame;

            lock (_gameHistoryFileLock)
            {
                List<GameHistoryEntry> history;
                try { history = LoadGameHistoryForOwner(profileId); }
                catch { return Task.FromResult(patch); }

                string key = NormalizeGameName(gameName);
                var entry = history.FirstOrDefault(item => !string.IsNullOrWhiteSpace(gameId) && item.Id == gameId)
                    ?? history.FirstOrDefault(item => NormalizeGameName(item.Name) == key);
                if (entry == null) return Task.FromResult(patch);
                sourceGame = entry;

                foreach (var item in selected)
                {
                    if (item.Category == "vertical")
                    {
                        entry.ShowcaseVerticalImageUrl = item.Value;
                        entry.ShowcaseVerticalLocalImage = "";
                    }
                    else if (item.Category == "horizontal")
                    {
                        entry.HistoryHorizontalImageUrl = item.Value;
                        entry.HistoryHorizontalLocalImage = "";
                    }
                    else
                    {
                        entry.ProfileBannerImageUrl = item.Value;
                        entry.ProfileBannerLocalImage = "";
                    }

                    patch[item.Category] = item.Value;
                    patch[item.Category + "SourceUrl"] = item.Value;
                }

                try { SaveGameHistory(history); }
                catch (OperationCanceledException) { return Task.FromResult(new Dictionary<string, string>()); }
            }

            ScheduleProfileSync(profileId, notifyFailure: true, delayMs: 100);
            _ = CacheSelectedHistoryArtworkAsync(profileId, sourceGame, selected);
            return Task.FromResult(patch);
        }

        private bool DeleteGameHistoryEntry(string profileId, string gameId, string gameName)
        {
            string key = NormalizeGameName(gameName);
            if (string.IsNullOrWhiteSpace(key)) return false;

            lock (_gameHistoryFileLock)
            {
                List<GameHistoryEntry> history;
                try { history = LoadGameHistoryForOwner(profileId); }
                catch
                {
                    return false;
                }

                var matches = history.Where(entry => !string.IsNullOrWhiteSpace(gameId)
                    ? entry.Id == gameId : NormalizeGameName(entry.Name) == key).Take(2).ToList();
                if (matches.Count != 1) return false;
                key = ProfileSync.ProfileSyncSnapshotFactory.HistoryKey(matches[0]);
                history.Remove(matches[0]);

                try { SaveGameHistory(history); }
                catch (OperationCanceledException) { return false; }
            }

            ResetLibraryPlaytimeForDeletedHistory(
                profileId,
                new HashSet<string>(StringComparer.Ordinal) { key });
            ScheduleProfileSync(profileId, notifyFailure: true, delayMs: 100);
            return true;
        }

        private void ResetLibraryPlaytimeForDeletedHistory(
            string profileId,
            IReadOnlySet<string> removedHistoryKeys)
        {
            if (removedHistoryKeys.Count == 0) return;

            lock (_gamesFileLock)
            {
                string profileGamesPath = Path.Combine(dataFolder, "users", profileId, "games.json");
                List<GameModel> games;
                long revision;
                try
                {
                    var snapshot = Doorpi.Storage.StateStorage.ReadEntitySnapshot(profileGamesPath);
                    revision = snapshot.Revision;
                    games = snapshot.Entities.Select(entity => JsonSerializer.Deserialize<GameModel>(entity.Payload)
                        ?? throw new InvalidDataException("Biblioteca inválida.")).ToList();
                }
                catch
                {
                    return;
                }

                bool changed = false;
                foreach (GameModel game in games)
                {
                    string gameKey = ProfileSync.ProfileSyncSnapshotFactory.HistoryKey(new GameHistoryEntry {
                        Name = game.Name, LibraryGameKey = game.Id, StatisticsKey = game.StatisticsKey,
                        SteamAppId = HistoryAppId(game), IgdbId = game.IgdbId
                    });
                    if (!removedHistoryKeys.Contains(gameKey)) continue;
                    if (game.TotalPlaytimeMinutes == 0 &&
                        game.LastSessionMinutes == 0 &&
                        game.LastPlayed <= DateTime.MinValue) continue;

                    game.TotalPlaytimeMinutes = 0;
                    game.LastSessionMinutes = 0;
                    game.LastPlayed = DateTime.MinValue;
                    changed = true;
                }

                if (!changed) return;
                string json = JsonSerializer.Serialize(games, IndentedJsonOptions);
                Doorpi.Storage.StateStorage.ExecuteTransaction(() =>
                    Doorpi.Storage.StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [profileGamesPath] = json },
                        new Dictionary<string, long> { [profileGamesPath] = revision }));
            }
        }

        private async Task CacheSelectedHistoryArtworkAsync(
            string profileId,
            GameHistoryEntry sourceGame,
            IReadOnlyList<(string Category, string Value)> selected)
        {
            try
            {
                foreach (var item in selected)
                {
                    await DownloadProfileHistoryArtworkAsync(
                            profileId,
                            sourceGame,
                            item.Category,
                            item.Value,
                            "")
                        .ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[ProfileSync] Falha ao armazenar arte selecionada em cache: " + ex.Message);
            }
        }

        private async Task<string?> DownloadImageAsync(
            string url,
            string folder,
            string name,
            int timeoutMs = ArtworkDownloadTimeoutMs,
            Action<long, long?>? reportProgress = null)
        {
            string? temporaryPath = null;
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(timeoutMs));
                using var response = await downloadClient.GetAsync(
                    url,
                    HttpCompletionOption.ResponseHeadersRead,
                    timeout.Token).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    Debug.WriteLine($"[Download] HTTP {(int)response.StatusCode} | {url}");
                    return null;
                }

                long? declaredLength = response.Content.Headers.ContentLength;
                if (declaredLength > MaxArtworkDownloadBytes)
                {
                    Debug.WriteLine($"[Download] Arte excede o limite de {MaxArtworkDownloadBytes} bytes | {url}");
                    return null;
                }
                reportProgress?.Invoke(0, declaredLength);

                string ext = Uri.TryCreate(url, UriKind.Absolute, out var uri)
                    ? Path.GetExtension(uri.AbsolutePath).ToLowerInvariant()
                    : Path.GetExtension(url).Split('?')[0].ToLowerInvariant();

                if (string.IsNullOrEmpty(ext))
                {
                    string contentType = response.Content.Headers.ContentType?.MediaType ?? "";
                    ext = contentType switch
                    {
                        "image/png" => ".png",
                        "image/jpeg" => ".jpg",
                        "image/webp" => ".webp",
                        "image/gif" => ".gif",
                        _ => ".png"
                    };
                }

                Directory.CreateDirectory(folder);
                string fileName = name + (uri?.Host == "images.igdb.com" ? "_igdb" : "") + ext;
                string fullPath = Path.Combine(folder, fileName);
                temporaryPath = fullPath + ".download";

                await using (var source = await response.Content
                    .ReadAsStreamAsync(timeout.Token)
                    .ConfigureAwait(false))
                await using (var target = new FileStream(
                    temporaryPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    useAsync: true))
                {
                    var buffer = new byte[81920];
                    long total = 0;
                    var progressClock = Stopwatch.StartNew();
                    while (true)
                    {
                        int read = await source.ReadAsync(buffer.AsMemory(), timeout.Token).ConfigureAwait(false);
                        if (read == 0) break;

                        total += read;
                        if (total > MaxArtworkDownloadBytes)
                            throw new InvalidDataException(
                                $"Arte excede o limite de {MaxArtworkDownloadBytes} bytes.");

                        await target.WriteAsync(buffer.AsMemory(0, read), timeout.Token).ConfigureAwait(false);

                        if (progressClock.ElapsedMilliseconds >= 90 ||
                            (declaredLength.HasValue && total >= declaredLength.Value))
                        {
                            reportProgress?.Invoke(total, declaredLength);
                            progressClock.Restart();
                        }
                    }

                    reportProgress?.Invoke(total, declaredLength ?? total);
                }

                File.Move(temporaryPath, fullPath, overwrite: true);
                temporaryPath = null;
                return fullPath;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[Download ERRO] {url} | {ex.Message}");
                return null;
            }
            finally
            {
                if (!string.IsNullOrWhiteSpace(temporaryPath))
                {
                    try
                    {
                        if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
                    }
                    catch { }
                }
            }
        }

        // ========================= LAUNCH =========================

        private static bool IsGogLaunchUrl(string? launchUrl)
            => !string.IsNullOrWhiteSpace(launchUrl) &&
               launchUrl.StartsWith("goggalaxy://", StringComparison.OrdinalIgnoreCase);

        private static bool IsRiotLaunchUrl(string? launchUrl)
            => !string.IsNullOrWhiteSpace(launchUrl) &&
               (launchUrl.StartsWith("riot:", StringComparison.OrdinalIgnoreCase) ||
                launchUrl.StartsWith("riotclient://", StringComparison.OrdinalIgnoreCase));

        private static bool IsDirectRiotGameLaunch(GameModel? game)
            => IsRiotLaunchUrl(game?.LaunchUrl);

        private bool IsActiveDirectRiotGameSession()
            => string.Equals(_gameSessionParentKind, "doorpi", StringComparison.OrdinalIgnoreCase) &&
               IsRiotLaunchUrl(_activeSessionGameId);

        private static bool TryStartLocalGamePath(GameModel game, out Process? launched)
        {
            launched = null;

            string path = (game.Path ?? "").Replace("\"", "").Trim();
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            var startInfo = new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            };

            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                startInfo.WorkingDirectory = dir;

            launched = Process.Start(startInfo);
            return true;
        }

        private static bool TryStartShellAppsFolderLaunch(string launchUrl, out Process? launched)
        {
            launched = null;
            if (string.IsNullOrWhiteSpace(launchUrl)) return false;

            string raw = launchUrl.Trim();
            const string shellPrefix = "shell:AppsFolder\\";

            try
            {
                if (raw.StartsWith(shellPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    launched = Process.Start(new ProcessStartInfo(raw) { UseShellExecute = true });
                    return true;
                }

                int shellIndex = raw.IndexOf(shellPrefix, StringComparison.OrdinalIgnoreCase);
                if (shellIndex < 0) return false;

                string args = raw.Substring(shellIndex).Trim();
                string exePart = raw.Substring(0, shellIndex).Trim().Trim('"');
                if (string.IsNullOrWhiteSpace(exePart) ||
                    !exePart.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    exePart = "explorer.exe";
                }

                launched = Process.Start(new ProcessStartInfo
                {
                    FileName = exePart,
                    Arguments = args,
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                launched = null;
                return false;
            }
        }

        private async void LaunchGame(string? identifier, string errorMsg, string? requestedDiscPath = null)
        {
            if (string.IsNullOrEmpty(identifier) || _gameLaunchPreparing) return;
            _gameLaunchPreparing = true;

            try
            {
                ResumeExecutionLockWatch();

                if (_mediaExeModeActive) _mediaExeModeActive = false;

                var games = LoadGames();
                var game = games.FirstOrDefault(g => g.Path == identifier || g.LaunchUrl == identifier);

                if (game != null)
                {
                    if (IsGameBlockedForCurrentUser(game))
                    {
                        SendAdminPolicyBlocked("game", game.Name, StorePolicyKeyForGame(game));
                        SendGameLaunchStatus("gameLaunchDone");
                        return;
                    }

                    var launchOwner = currentUserId;
                    var launchGeneration = _themeProfileGeneration;
                    var file = Social.GameExecutable.Target(game);
                    if (!game.IsEmulated && Path.IsPathFullyQualified(file) &&
                        file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(file))
                    {
                        var priorKey = game.EvidenceKey;
                        var priorTarget = game.TargetFingerprint();
                        string stamp = Social.GameExecutable.Stamp(game);
                        string digest = await Task.Run(() => Social.GameExecutable.ContentDigest(game));
                        if (!IsCurrentSession(launchOwner, launchGeneration)) return;
                        bool replacedBinary = game.StatisticsDigest.Length > 0 && game.StatisticsDigest != digest;
                        bool legacyChange = game.StatisticsDigest.Length == 0 && game.IgdbExecutableStamp.Length > 0 &&
                                            stamp != game.IgdbExecutableStamp;
                        bool changedBinary = replacedBinary || legacyChange;
                        bool separate = false;
                        int detected = game.LocalSteamAppId;
                        if (changedBinary)
                        {
                            detected = await Task.Run(() => Doorpi.Steam.LocalSteamCatalog.Identify(new GameModel { Path = file }));
                            if (!IsCurrentSession(launchOwner, launchGeneration)) return;
                            if (game.LocalSteamAppId > 0)
                                separate = detected != game.LocalSteamAppId;
                            else if (game.IgdbId > 0 && detected == 0)
                            {
                                // A legitimate update may retain its confirmed game. Closing
                                // the review cannot silently accept the changed executable.
                                var reviewed = await ReviewReplacementAsync(game);
                                if (!IsCurrentSession(launchOwner, launchGeneration)) return;
                                if (reviewed != game.IgdbId)
                                {
                                    SendGameLaunchStatus("gameLaunchDone");
                                    return;
                                }
                            }
                            else separate = true;
                        }
                        if (game.StatisticsDigest != digest || !game.TargetIsCurrent)
                        {
                            if (changedBinary && digest != await Task.Run(() => Social.GameExecutable.ContentDigest(game)))
                            {
                                SendGameLaunchStatus("gameLaunchDone");
                                return;
                            }
                            if (!IsCurrentSession(launchOwner, launchGeneration)) return;
                            var latest = LoadGames();
                            var current = latest.SingleOrDefault(item => item.Id == game.Id);
                            if (current == null || current.EvidenceKey != priorKey || current.TargetFingerprint() != priorTarget ||
                                current.StatisticsDigest != game.StatisticsDigest || current.LocalSteamAppId != game.LocalSteamAppId ||
                                current.IgdbId != game.IgdbId || Social.GameExecutable.Stamp(current) != stamp)
                            {
                                SendGameLaunchStatus("gameLaunchDone");
                                return;
                            }
                            games = latest;
                            game = current;
                            if (separate)
                            {
                                // Route through the same transactional split as a changed launch command.
                                game.ReplacementDigest = digest;
                            }
                            else
                            {
                                game.StatisticsDigest = digest;
                                if (game.IgdbId > 0) game.IgdbExecutableStamp = stamp;
                            }
                            SaveGames(games);
                            if (separate) QueueImportReview([game]);
                        }
                    }
                    string launchCommandForSession = game.LaunchCommand;
                    if (!string.IsNullOrWhiteSpace(game.EmulatorId) &&
                        !string.IsNullOrWhiteSpace(requestedDiscPath))
                    {
                        string normalizedRequestedDisc = NormalizeEmulatorRomPath(requestedDiscPath);
                        var allowedDiscs = (game.EmulatorDiscPaths?.Count > 0
                                ? game.EmulatorDiscPaths
                                : new List<string> { game.RomPath })
                            .Where(File.Exists)
                            .ToList();
                        string? selectedDisc = allowedDiscs.FirstOrDefault(path =>
                            NormalizeEmulatorRomPath(path).Equals(normalizedRequestedDisc, StringComparison.OrdinalIgnoreCase));
                        if (selectedDisc == null)
                        {
                            SendGameLaunchStatus("gameLaunchDone");
                            return;
                        }

                        var emulatorConfig = LoadEmulatorConfigs().FirstOrDefault(config =>
                            config.Id.Equals(game.EmulatorId, StringComparison.OrdinalIgnoreCase));
                        if (emulatorConfig == null)
                        {
                            SendGameLaunchStatus("gameLaunchDone");
                            return;
                        }
                        launchCommandForSession = ExpandEmulatorLaunchTemplate(emulatorConfig, selectedDisc, selectedDisc);
                    }

                    // -- Verifica estado atual da sessÃ£o ------------------------------------
                    bool gameAlive = IsLockedGameProcessAlive();
                    bool isSameGame = (_gameSessionActive || gameAlive)
                        && string.Equals(_activeSessionGameId, identifier, StringComparison.OrdinalIgnoreCase);
                    bool differentGameRunning = (_gameSessionActive || gameAlive)
                        && !string.IsNullOrEmpty(_activeSessionGameId)
                        && !isSameGame;

                    // Trava: nÃ£o permite lanÃ§ar um segundo jogo simultaneamente
                    if (differentGameRunning)
                    {
                        SendGameLaunchStatus("gameLaunchDone");
                        webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "gameAlreadyRunning",
                            currentGameId = _activeSessionGameId
                        }));
                        return;
                    }

                    if (TryAdoptAlreadyRunningGame(game, identifier))
                    {
                        game.LastPlayed = DateTime.Now;
                        SaveGames(games);
                        LoadGamesIntoUI();
                        webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                        {
                            type = "updateFeaturedCard",
                            tab = "games",
                            id = identifier
                        }));
                        return;
                    }

                    SendGameLaunchStatus("gameLaunching", game.Name, game.HeroImage ?? "", game.GridImage ?? "");

                    game.LastPlayed = DateTime.Now;
                    SaveGames(games);
                    LoadGamesIntoUI();

                    webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(new
                    {
                        type = "updateFeaturedCard",
                        tab = "games",
                        id = identifier
                    }));

                    // -- RestauraÃ§Ã£o: mesmo jogo ainda estÃ¡ vivo ----------------------------
                    if (isSameGame)
                    {
                        Debug.WriteLine($"\n[RESTORE] Restaurando: {game.Name}");

                        if (TryGetHungCurrentGameWindow(out _))
                        {
                            ShowHungGameRestorePrompt(game);
                            return;
                        }

                        _gameSessionActive = true;  // re-estabelece se foi perdida via ForceFocus
                        _gameIsMinimized = false;

                        _ = Task.Run(async () =>
                        {
                            // Aguarda todos os controles soltarem os botÃµes
                            await WaitForPrimaryControllerReleaseAsync();
                            await Task.Delay(50);

                            Dispatcher.Invoke(() =>
                            {
                                ReleaseAllStuckKeys();
                                EnsureCursorVisible();
                                _mainScreenMouseVisible = true;

                                // Busca a janela: primeiro pelo handle salvo, depois pelo nome do processo
                                IntPtr hwndToRestore = ResolveCurrentGameWindow();
                                if (hwndToRestore != IntPtr.Zero && !IsWindowVisible(hwndToRestore) && !IsIconic(hwndToRestore))
                                    hwndToRestore = IntPtr.Zero; // handle invÃ¡lido, limpa

                                // 1. Tenta pelo processo travado (jogo real jÃ¡ identificado)
                                if (hwndToRestore == IntPtr.Zero && !string.IsNullOrEmpty(_lockedGameProcessName))
                                {
                                    foreach (var p in Process.GetProcessesByName(_lockedGameProcessName))
                                    {
                                        try
                                        {
                                            var h = FindAnyWindowForProcess(p.Id); // ? sem exigÃªncia de tÃ­tulo
                                            if (h == IntPtr.Zero) h = p.MainWindowHandle;
                                            if (h != IntPtr.Zero) { hwndToRestore = h; _currentGameHwnd = h; break; }
                                        }
                                        catch { }
                                    }
                                }

                                // 2. Fallback: processo do launcher original (estÃ¡gio antes do jogo abrir)
                                if (hwndToRestore == IntPtr.Zero && IsPendingLaunchProcessAlive())
                                {
                                    try
                                    {
                                        var h = FindAnyWindowForProcess(_pendingLaunchProcess!.Id);
                                        if (h == IntPtr.Zero) h = _pendingLaunchProcess.MainWindowHandle;
                                        if (h != IntPtr.Zero) hwndToRestore = h;
                                    }
                                    catch { }
                                }

                                // 3. Fallback final: Ãºltima janela visÃ­vel antes de minimizar
                                if (hwndToRestore == IntPtr.Zero && IsLastVisibleWindowStillValid())
                                    hwndToRestore = _lastVisibleWindowBeforeMinimize;
                                // Os trÃªs cases do restore, dentro do Dispatcher.Invoke:

                                if (hwndToRestore != IntPtr.Zero && (IsWindowVisible(hwndToRestore) || IsIconic(hwndToRestore)))
                                {
                                    Debug.WriteLine($"[RESTORE] Janela encontrada: {hwndToRestore}");
                                    RestoreGameCleanly(hwndToRestore);
                                    DiscordRpcManager.Instance.UpdateState("game", game.Name);

                                    _gameIsMinimized = false;          // ? permite monitor continuar rastreando

                                    if (string.IsNullOrWhiteSpace(_lockedGameProcessName))
                                    {
                                        _gameIsRunningAndDoorpiHidden = false;
                                        SendGameLaunchStatus("gameLaunching", game.Name,
                                            game.HeroImage ?? "", game.GridImage ?? "", "restore");
                                    }
                                    else
                                    {
                                        _gameIsRunningAndDoorpiHidden = false;
                                        SendGameLaunchStatus("gameLaunchDone");
                                        VerifyGameFocusOrPromptAsync(hwndToRestore, game);
                                    }
                                }
                                else if (IsLastVisibleWindowStillValid())
                                {
                                    IntPtr fb = _lastVisibleWindowBeforeMinimize;
                                    RestoreGameCleanly(fb);
                                    _gameIsMinimized = false;          // ? idem
                                    if (string.IsNullOrWhiteSpace(_lockedGameProcessName))
                                    {
                                        _gameIsRunningAndDoorpiHidden = false;
                                        SendGameLaunchStatus("gameLaunching", game.Name,
                                            game.HeroImage ?? "", game.GridImage ?? "", "restore");
                                    }
                                    else
                                    {
                                        _gameIsRunningAndDoorpiHidden = false;
                                        SendGameLaunchStatus("gameLaunchDone");
                                        VerifyGameFocusOrPromptAsync(fb, game);
                                    }
                                }
                                else
                                {
                                    // Processo nÃ£o encontrado â€” pode ter crashado.
                                    // Reseta o flag para o monitor detectar a morte e chamar ForceFocus.
                                    _gameIsMinimized = false;          // ? monitor retoma e detecta crash em ~1.2 s
                                    _gameIsRunningAndDoorpiHidden = false;
                                    SendGameLaunchStatus("gameLaunching", game.Name,
                                        game.HeroImage ?? "", game.GridImage ?? "", "restore");
                                }
                            });
                        });

                        return;
                    }
                    // ==============================================================

                    // 1. TRAVA A TELA DE "ABRINDO" IMEDIATAMENTE NA UI

                    // 2. AVISA O WATCHDOG PARA NÃƒO INTERFERIR ANTES MESMO DO JOGO ABRIR
                    var saveLaunchUser = currentUserId;
                    var saveLaunchGeneration = _themeProfileGeneration;
                    var saveUserPath = Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(saveLaunchUser),"user.json");
                    if (SaveStore.Get(SaveKey(game)) == null && SaveStore.HasOtherRegistration(game.Name,SaveKey(game)))
                    {
                        var answer = await PromptForSave("saveLink","saveNameMatch",game.Name,null,game.LaunchUrl.Length > 0 ? game.LaunchUrl : game.Path,
                            new("profileSavesChoose"), new("saveLaunchSeparate"), new("navBack"));
                        if (currentUserId != saveLaunchUser || _themeProfileGeneration != saveLaunchGeneration) return;
                        if (answer != "1")
                        {
                            ForceFocus();
                            if (answer == "0") await ConfigureGameSaves(identifier,saveLaunchUser);
                            return;
                        }
                    }
                    long saveLaunchRevision = SaveStore.Get(SaveKey(game)) == null ? 0 : Doorpi.Storage.StateStorage.GetRevision(saveUserPath);
                    await PrepareLocalTrophyLaunch(game, identifier);
                    SaveSessionJob? saveJob = null;
                    if (SaveStore.Get(SaveKey(game)) != null)
                    {
                        await ShowSaveStatus("profileSavesLoading");
                        try
                        {
                            if (currentUserId != saveLaunchUser || _themeProfileGeneration != saveLaunchGeneration || Doorpi.Storage.StateStorage.GetRevision(saveUserPath) != saveLaunchRevision) return;
                            saveJob = await PrepareProfileSaveLaunch(game);
                        }
                        catch (OperationCanceledException) { ForceFocus(); return; }
                        catch (Exception ex)
                        {
                            await ShowSaveStatus("");
                            await PromptForSave("profileSavesErrorTitle","profileSavesErrorBody",game.Name,null,ex.Message,new SaveChoice("navBack"));
                            ForceFocus();
                            return;
                        }
                        finally { await ShowSaveStatus(""); }
                    }

                    bool bindToActiveStoreContext = IsGameOwnedByActiveStore(game);

                    if (_preparedTrophySession is {} prepared && prepared.Identifier == identifier &&
                        prepared.Owner == currentUserId && prepared.Generation == _themeProfileGeneration)
                    {
                        _localSession = prepared.Session;
                        Interlocked.Exchange(ref _awaitingTrophyClock,prepared);
                        _trophySessionOwner = prepared.Owner;
                        _trophySessionGeneration = prepared.Generation;
                        _recentTrophyUntil = default;
                    }
                    _gameSessionActive = true;
                    _activeSessionGameId = identifier;
                    _activeSessionGameName = game.Name;
                    _gameSessionParentKind = bindToActiveStoreContext ? "store" : "doorpi";
                    _forceDoorpiReturnOnGameClose = !bindToActiveStoreContext;
                    _storeChildGameActive = bindToActiveStoreContext;
                    _storeChildGameStoreId = bindToActiveStoreContext ? (_activeStoreId ?? "") : "";
                    _storeChildGameId = bindToActiveStoreContext ? identifier : "";
                    if (bindToActiveStoreContext)
                    {
                        _storePausedByDoorpi = false;
                        _storeMinimizeState = StoreMinimizeState.StorePendingChild;
                    }
                    SuspendMainUiGamepadForGameLaunch();

                    // Os dois baselines precisam ser capturados antes de Process.Start.
                    // Mini-launchers podem criar a janela real do jogo imediatamente;
                    // fotografar as janelas depois faria o monitor ignorar esse HWND.
                    var processSnapshot = SnapshotProcessIds();
                    var windowSnapshot = SnapshotVisibleWindows();
                    _launchCancelled = false;
                    _pendingLaunchProcess = null;
                    // 3. JOGA A TENTATIVA DE ABRIR O LAUNCHER PARA SEGUNDO PLANO
                    _ = Task.Run(() =>
                    {
                        try
                        {
                            Process? launched = null;
                            bool launchAttempted = false;

                            // Posiciona o cursor uma vez antes de entregar o controle ao jogo.
                            // Depois do lançamento, o Doorpi não reposiciona o ponteiro.
                            Dispatcher.Invoke(ParkCursorAtPrimaryScreenBottomLeft);

                            bool SaveLaunchCurrent() => ReferenceEquals(saveJob,_saveJob) && currentUserId == saveLaunchUser &&
                                _themeProfileGeneration == saveLaunchGeneration && Doorpi.Storage.StateStorage.GetRevision(saveUserPath) == saveLaunchRevision &&
                                !_finishingSaves && !_launchCancelled;
                            if (saveJob != null && !Dispatcher.Invoke(SaveLaunchCurrent)) throw new OperationCanceledException();
                            if (!string.IsNullOrWhiteSpace(launchCommandForSession))
                            {
                                launchAttempted = true;
                                launched = LaunchCommand.Start(launchCommandForSession);
                            }
                            else if (IsGogLaunchUrl(game.LaunchUrl))
                            {
                                launchAttempted = TryStartLocalGamePath(game, out launched);
                            }
                            else if (!string.IsNullOrWhiteSpace(game.LaunchUrl) &&
                                                         game.LaunchUrl.StartsWith("riot:", StringComparison.OrdinalIgnoreCase))
                            {
                                string cmd = game.LaunchUrl.Substring(5).Trim();
                                string exePath = "";
                                string args = "";

                                if (cmd.StartsWith('"'))
                                {
                                    int endQuote = cmd.IndexOf('"', 1);
                                    if (endQuote > 0)
                                    {
                                        exePath = cmd.Substring(1, endQuote - 1);
                                        args = cmd.Substring(endQuote + 1).Trim();
                                    }
                                }
                                else
                                {
                                    int exeIndex = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                                    if (exeIndex > 0)
                                    {
                                        exePath = cmd.Substring(0, exeIndex + 4).Trim();
                                        args = cmd.Substring(exeIndex + 4).Trim();
                                    }
                                }

                                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                                {
                                    launchAttempted = true;
                                    launched = Process.Start(new ProcessStartInfo
                                    {
                                        FileName = exePath,
                                        Arguments = args,
                                        UseShellExecute = true,
                                        WorkingDirectory = Path.GetDirectoryName(exePath)
                                    });
                                }
                            }
                            // Substituir este bloco no mÃ©todo LaunchGame (linha ~2745 no seu cÃ³digo)
                            else if (!string.IsNullOrWhiteSpace(game.LaunchUrl))
                            {
                                bool isSteamRunLaunch = game.LaunchUrl.StartsWith("steam://run/", StringComparison.OrdinalIgnoreCase);
                                if (!isSteamRunLaunch || !IsSteamAccountSelectionForced())
                                    EnsureLauncherRunning(game.LaunchUrl);
                                launchAttempted = true;

                                // INTERCEPTA O JOGO DA STEAM PARA LANÃ‡AR DE FORMA DIRETA E SILENCIOSA
                                if (isSteamRunLaunch)
                                {
                                    string steamExe = GetSteamExePath();
                                    string appId = game.LaunchUrl.Replace("steam://run/", "").Trim();
                                    bool forceAccountSelection = IsSteamAccountSelectionForced();

                                    if (!string.IsNullOrEmpty(steamExe) && File.Exists(steamExe))
                                    {
                                        if (forceAccountSelection)
                                        {
                                            _steamAccountSelectionWindowGuardActive = true;
                                            StopSteamForAccountSelection(steamExe);
                                            launched = Process.Start(new ProcessStartInfo
                                            {
                                                FileName = steamExe,
                                                Arguments = $"-applaunch {appId} -silent",
                                                UseShellExecute = true,
                                                WindowStyle = ProcessWindowStyle.Minimized
                                            });
                                        }
                                        else
                                        {
                                            // -applaunch abre o jogo direto. 
                                            // -silent garante que nenhuma janela extra da Steam (como de propaganda ou biblioteca) apareÃ§a.
                                            launched = Process.Start(new ProcessStartInfo
                                            {
                                                FileName = steamExe,
                                                Arguments = $"-applaunch {appId} -silent",
                                                UseShellExecute = true,
                                                WindowStyle = ProcessWindowStyle.Minimized
                                            });
                                        }
                                    }
                                    else
                                    {
                                        // Fallback caso nÃ£o ache o exe da steam
                                        launched = Process.Start(new ProcessStartInfo(game.LaunchUrl) { UseShellExecute = true });
                                    }
                                }
                                else
                                {
                                    if (TryStartShellAppsFolderLaunch(game.LaunchUrl, out var shellLaunched))
                                    {
                                        launched = shellLaunched;
                                    }
                                    else
                                    {
                                        // Outros launchers (Epic, Riot, etc) continuam iguais
                                        launched = Process.Start(new ProcessStartInfo(game.LaunchUrl) { UseShellExecute = true });
                                    }
                                }
                            }
                            else if (File.Exists(game.Path))
                            {
                                launchAttempted = true;
                                launched = Process.Start(new ProcessStartInfo
                                {
                                    FileName = game.Path,
                                    UseShellExecute = true,
                                    WorkingDirectory = Path.GetDirectoryName(game.Path)
                                });
                            }

                            if (launchAttempted)
                            {
                                if (saveJob != null && launched != null && !processSnapshot.Contains(launched.Id) &&
                                    !SafeHasExited(launched) && launched.Id != Environment.ProcessId &&
                                    !string.Equals(SafeProcessName(launched), "explorer", StringComparison.OrdinalIgnoreCase))
                                    saveJob.Observe(launched.Id);
                                _pendingLaunchProcess = launched;
                                StartActiveSessionClock();
                                StartGameLaunchMonitor(game, launched, processSnapshot, windowSnapshot);
                            }
                            else
                            {
                                Dispatcher.Invoke(() => ForceFocus());
                            }
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.Invoke(() => {
                                System.Windows.MessageBox.Show(errorMsg + ex.Message);
                                ForceFocus();
                            });
                        }
                    });
                }
            }
            catch (OperationCanceledException) { SendGameLaunchStatus("gameLaunchDone"); }
            catch (Exception ex) { SendGameLaunchStatus("gameLaunchDone"); System.Windows.MessageBox.Show(errorMsg + ex.Message); ForceFocus(); }
            finally { _gameLaunchPreparing = false; }
        }
        private bool IsLockedGameProcessAlive()
        {
            if (string.IsNullOrEmpty(_lockedGameProcessName)) return false;
            try { return Process.GetProcessesByName(_lockedGameProcessName).Length > 0; }
            catch { return false; }
        }
        private bool IsPendingLaunchProcessAlive()
        {
            try { return _pendingLaunchProcess != null && !_pendingLaunchProcess.HasExited; }
            catch { return false; }
        }

        private bool IsLastVisibleWindowStillValid()
        {
            if (_lastVisibleWindowBeforeMinimize == IntPtr.Zero) return false;
            try
            {
                if (!IsWindowVisible(_lastVisibleWindowBeforeMinimize) && !IsIconic(_lastVisibleWindowBeforeMinimize))
                    return false;

                GetWindowProcessId(_lastVisibleWindowBeforeMinimize, out uint pidRaw);
                if (pidRaw == 0) return false;

                if (!string.IsNullOrWhiteSpace(_lockedGameProcessName))
                {
                    using var process = Process.GetProcessById((int)pidRaw);
                    return string.Equals(SafeProcessName(process), _lockedGameProcessName, StringComparison.OrdinalIgnoreCase);
                }

                if (IsPendingLaunchProcessAlive() && _pendingLaunchProcess != null)
                    return _pendingLaunchProcess.Id == (int)pidRaw;

                return _currentGameHwnd != IntPtr.Zero && _lastVisibleWindowBeforeMinimize == _currentGameHwnd;
            }
            catch { return false; }
        }

        // VersÃ£o sem exigÃªncia de tÃ­tulo (para jogos DirectX antigos)
        private IntPtr FindAnyWindowForProcess(int pid)
        {
            IntPtr withTitle = IntPtr.Zero;
            IntPtr withoutTitle = IntPtr.Zero;

            EnumWindows((hWnd, _) =>
            {
                GetWindowProcessId(hWnd, out uint wpid);
                if ((int)wpid != pid || !IsWindowVisible(hWnd)) return true;

                if (GetWindowTextLength(hWnd) > 0)
                {
                    withTitle = hWnd;
                    return false; // janela com tÃ­tulo tem prioridade
                }
                else if (withoutTitle == IntPtr.Zero && GetWindowRect(hWnd, out RECT r) && r.Width > 100 && r.Height > 100)
                {
                    withoutTitle = hWnd;
                }
                return true;
            }, IntPtr.Zero);

            return withTitle != IntPtr.Zero ? withTitle : withoutTitle;
        }
        private void EnsureLauncherRunning(string launchUrl)
        {
            try
            {
                string processName = "";
                string exePath = "";

                if (launchUrl.StartsWith("steam://", StringComparison.OrdinalIgnoreCase))
                {
                    processName = "steam";
                    exePath = GetSteamExePath(); // Usa o novo helper
                }
                else if (launchUrl.StartsWith("com.epicgames.launcher://", StringComparison.OrdinalIgnoreCase))
                {
                    processName = "EpicGamesLauncher";
                    exePath = ResolveEpicExe() ?? "";
                }
                else if (launchUrl.StartsWith("goggalaxy://", StringComparison.OrdinalIgnoreCase))
                {
                    processName = "GalaxyClient";
                    using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\GOG.com\GalaxyClient\paths");
                    if (key != null) exePath = key.GetValue("client") as string ?? "";
                }

                if (string.IsNullOrEmpty(processName)) return;

                if (Process.GetProcessesByName(processName).Length == 0 && !string.IsNullOrEmpty(exePath))
                {
                    exePath = exePath.Split(',')[0].Replace("\"", "").Trim();
                    if (File.Exists(exePath))
                    {
                        string args = processName == "steam" ? "-silent" : ""; // Inicia a Steam silenciada

                        Process.Start(new ProcessStartInfo
                        {
                            FileName = exePath,
                            Arguments = args,
                            UseShellExecute = true,
                            WindowStyle = ProcessWindowStyle.Hidden, // Esconde a janela
                            CreateNoWindow = true
                        });

                        // DÃ¡ um tempinho um pouco maior pra Steam fazer o login silencioso antes do jogo tentar abrir
                        System.Threading.Thread.Sleep(processName == "steam" ? 4000 : 3000);
                    }
                }
            }
            catch (Exception ex) { Debug.WriteLine("Erro ao garantir launcher: " + ex.Message); }
        }

        private void StopSteamForAccountSelection(string steamExe)
        {
            try
            {
                foreach (var name in new[] { "steam", "steamwebhelper" })
                {
                    foreach (var process in Process.GetProcessesByName(name))
                    {
                        try { process.Kill(entireProcessTree: true); }
                        catch { }
                    }
                }

                var deadline = DateTime.UtcNow.AddSeconds(10);
                while (DateTime.UtcNow < deadline)
                {
                    bool alive = Process.GetProcessesByName("steam").Length > 0 ||
                                 Process.GetProcessesByName("steamwebhelper").Length > 0;
                    if (!alive) break;
                    System.Threading.Thread.Sleep(150);
                }

            }
            catch (Exception ex)
            {
                Debug.WriteLine("[Steam] Falha ao encerrar para seleÃ§Ã£o de conta: " + ex.Message);
            }
        }

        // ========================= GAMES DB =========================


        private sealed record HistoryReconciliation(long Games, long History, long Catalog);

        private static HistoryReconciliation CaptureHistoryReconciliation(string directory)
        {
            string games = Path.Combine(directory, "games.json");
            string history = Path.Combine(directory, "game-history.json");
            string catalog = Path.Combine(directory, "local-steam-catalogs.json");
            var revisions = Doorpi.Storage.StateStorage.ReadRevisions(new[] { games, history, catalog });
            return new(revisions[games], revisions[history], revisions[catalog]);
        }

        private void InitializeGameHistoryForActiveUser()
        {
            RunOneTimePlaytimeRepairForActiveUser();
            bool historyExists = File.Exists(gameHistoryFile);
            if (!historyExists)
            {
                var legacyGames = LoadGames();
                // Use the same identity checks for bootstrap and subsequent saves.
                MergeGamesWithHistory(legacyGames, currentUserId);
                if (!File.Exists(gameHistoryFile)) SaveGameHistory(new List<GameHistoryEntry>());

            }

            // Reaplica horas antigas quando um titulo foi removido e cadastrado novamente.
            try
            {
                if (File.Exists(gamesFile))
                {
                    string checkpoint = Path.Combine(currentUserDataFolder, "game-history-reconciliation.json");
                    if (File.Exists(checkpoint) &&
                        JsonSerializer.Deserialize<HistoryReconciliation>(File.ReadAllText(checkpoint)) ==
                            CaptureHistoryReconciliation(currentUserDataFolder)) return;
                    SaveGames(LoadGames(), recordHistoryCheckpoint: true);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[GameHistory] Falha ao reconciliar biblioteca: " + ex.Message);
            }
        }

        private static bool HasGameBeenPlayed(GameModel game)
            => game.TotalPlaytimeMinutes >= 1;

        private static string FirstNotBlank(IEnumerable<string> values)
            => values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value)) ?? "";

        private static bool IsRemoteArtworkUrl(string value)
            => Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) &&
               !uri.Host.Equals("data.local", StringComparison.OrdinalIgnoreCase);

        private static bool EnsureDedicatedHistoryArtwork(GameHistoryEntry entry)
        {
            bool changed = false;
            if (string.IsNullOrWhiteSpace(entry.ShowcaseVerticalLocalImage))
            {
                entry.ShowcaseVerticalLocalImage = FirstNotBlank(new[] { entry.GridStaticImage, entry.GridImage });
                changed |= !string.IsNullOrWhiteSpace(entry.ShowcaseVerticalLocalImage);
            }
            if (string.IsNullOrWhiteSpace(entry.ShowcaseVerticalImageUrl))
            {
                string candidate = FirstNotBlank(new[] { entry.GridImage, entry.GridStaticImage });
                if (IsRemoteArtworkUrl(candidate))
                {
                    entry.ShowcaseVerticalImageUrl = candidate;
                    changed = true;
                }
            }
            if (string.IsNullOrWhiteSpace(entry.HistoryHorizontalLocalImage))
            {
                entry.HistoryHorizontalLocalImage = FirstNotBlank(new[] { entry.GridHorizontalStaticImage, entry.GridHorizontalImage });
                changed |= !string.IsNullOrWhiteSpace(entry.HistoryHorizontalLocalImage);
            }
            if (string.IsNullOrWhiteSpace(entry.HistoryHorizontalImageUrl))
            {
                string candidate = FirstNotBlank(new[] { entry.GridHorizontalImage, entry.GridHorizontalStaticImage });
                if (IsRemoteArtworkUrl(candidate))
                {
                    entry.HistoryHorizontalImageUrl = candidate;
                    changed = true;
                }
            }
            if (string.IsNullOrWhiteSpace(entry.ProfileBannerImageUrl) &&
                IsRemoteArtworkUrl(entry.ProfileBannerLocalImage))
            {
                entry.ProfileBannerImageUrl = entry.ProfileBannerLocalImage;
                changed = true;
            }
            return changed;
        }

        private List<GameHistoryEntry> LoadGameHistory()
        {
            lock (_gameHistoryFileLock)
                return LoadGameHistoryForOwner(currentUserId);
        }

        private void SaveGameHistory(List<GameHistoryEntry> history)
        {
            lock (_gameHistoryFileLock)
            {
                _historyStateRevisions.TryGetValue(history, out var captured);
                string owner = captured?.Owner ?? currentUserId;
                string path = captured?.Path ?? Path.Combine(dataFolder, "users", owner, "game-history.json");
                foreach (GameHistoryEntry entry in history)
                    if (string.IsNullOrWhiteSpace(entry.Id)) entry.Id = Guid.NewGuid().ToString("N");
                var ordered = history
                    .Where(entry => !string.IsNullOrWhiteSpace(entry.Name) && entry.TotalPlaytimeMinutes >= 1)
                    .OrderByDescending(entry => entry.LastPlayed)
                    .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                string json = JsonSerializer.Serialize(ordered, IndentedJsonOptions);
                long expected = captured?.Revision ?? Doorpi.Storage.StateStorage.GetRevision(path);
                long committedRevision = 0;
                Doorpi.Storage.StateStorage.ExecuteTransaction(() =>
                {
                    Doorpi.Storage.StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [path] = json },
                        new Dictionary<string, long> { [path] = expected });
                    committedRevision = Doorpi.Storage.StateStorage.GetRevision(path);
                });
                if (captured != null) captured.Revision = committedRevision;
                ScheduleProfileSync(owner);
            }
        }
        private Dictionary<string,int> ProfileGameNames(string directory, IEnumerable<GameHistoryEntry> history,
            Dictionary<int, Doorpi.Steam.SteamGameData>? catalogs = null)
        {
            catalogs ??= ReadProfileCatalogs(directory) ?? new();
            var names=history.Select(e=>(e.Name,e.SteamAppId))
                .Concat(catalogs.Values.Select(g=>(g.Name,g.AppId)));
            return names.Where(p=>p.Item2>0).GroupBy(p=>NormalizeGameName(p.Name))
                .Where(g=>g.Key.Length>0 && g.Select(p=>p.Item2).Distinct().Take(2).Count()==1)
                .ToDictionary(g=>g.Key,g=>g.First().Item2);
        }

        private int HistoryAppId(GameModel game, string? name = null, Dictionary<string,int>? names = null)
        {
            int official = Doorpi.Steam.SteamHistoryImport.AppIdFromUrl(
                string.IsNullOrWhiteSpace(game.LaunchCommand) ? game.LaunchUrl : game.LaunchCommand);
            return official > 0 ? official : Math.Max(game.LocalSteamAppId, 0);
        }

        private void MergeGamesWithHistory(List<GameModel> games, string owner)
        {
            var history = LoadGameHistoryForOwner(owner);
            var originalEntries = history.Select(entry => entry with { }).ToArray();
            foreach (var game in games)
            {
                string target = game.TargetFingerprint();
                int launchApp = Doorpi.Steam.SteamHistoryImport.AppIdFromUrl(
                    string.IsNullOrWhiteSpace(game.LaunchCommand) ? game.LaunchUrl : game.LaunchCommand);
                bool replacement = game.ReplacementDigest != null || !game.TargetIsCurrent;
                bool inconsistent = launchApp > 0 && game.LocalSteamAppId > 0 && game.LocalSteamAppId != launchApp;
                if (replacement || inconsistent)
                {
                    // The editor may already have verified a replacement. If it did not,
                    // a changed command/ROM must not reuse the previous game's identifiers.
                    foreach (var old in history.Where(h => h.LibraryGameKey.Length > 0 && h.LibraryGameKey == game.Id))
                    {
                        if (old.StatisticsKey.Length == 0) old.StatisticsKey = game.EvidenceKey;
                        old.LibraryGameKey = "";
                    }
                    game.StartNewStatistics();
                    game.StatisticsDigest = game.ReplacementDigest ?? "";
                    game.ReplacementDigest = null;
                    game.LocalSteamAppId = launchApp;
                    game.IgdbId = 0;
                    game.CatalogLookupHandled = launchApp > 0;
                    game.CatalogReviewDeferred = false;
                    game.IgdbExecutableStamp = "";
                }
                game.StatisticsTarget = target;
            }
            var historyByName = history
                .Where(entry => !string.IsNullOrWhiteSpace(NormalizeGameName(entry.Name)))
                .GroupBy(entry => NormalizeGameName(entry.Name))
                .ToDictionary(group => group.Key, group => group.ToList());
            // Build the identity indexes once per reconciliation, not once per library item.
            var historyBySteam = history.Where(h => h.SteamAppId > 0).ToLookup(h => h.SteamAppId);
            // Um jogo pode ter Steam e IGDB confirmados ao mesmo tempo. Indexar
            // apenas registros sem Steam escondia a identidade IGDB do vínculo.
            var historyByIgdb = history.Where(h => h.IgdbId > 0).ToLookup(h => h.IgdbId);
            var historyByLocalKey = history.Where(h => !string.IsNullOrEmpty(h.LibraryGameKey))
                .ToLookup(h => h.LibraryGameKey);
            // Itens duplicados da biblioteca podem ter perdido LocalSteamAppId.
            // O vínculo local no histórico ainda identifica o mesmo jogo Steam.
            var steamByLibraryKey = history
                .Where(entry => entry.SteamAppId > 0 && !string.IsNullOrEmpty(entry.LibraryGameKey))
                .GroupBy(entry => entry.LibraryGameKey)
                .ToDictionary(group => group.Key, group => group.First().SteamAppId);

            string Identity(GameModel game)
            {
                int appId = HistoryAppId(game);
                if (appId == 0 && game.Id.Length > 0)
                    appId = steamByLibraryKey.GetValueOrDefault(game.Id);
                if (appId > 0) return "steam:" + appId;
                if (game.IgdbId > 0) return "igdb:" + game.IgdbId;
                return "local:" + (game.Id.Length > 0 ? game.Id :
                    string.Join('\u001f', game.Path, game.LaunchUrl, game.EmulatorId, game.RomPath));
            }
            var ambiguousNames = games.GroupBy(g => NormalizeGameName(g.Name))
                .Where(group => group.Select(Identity).Distinct().Skip(1).Any()).Select(group => group.Key).ToHashSet();
            var gameGroups = games.Where(game => !string.IsNullOrWhiteSpace(game.Name)).GroupBy(Identity).ToList();
            foreach (var gameGroup in gameGroups)
            {
                if (string.IsNullOrWhiteSpace(gameGroup.Key)) continue;
                var group = gameGroup.ToList();
                bool played = group.Any(HasGameBeenPlayed);
                var newest = group.OrderByDescending(game => game.LastPlayed).First();
                string nameKey = NormalizeGameName(newest.Name);
                // O vínculo com o item local é a identidade mais confiável.
                // O mapa por nome só serve para dados legados ainda sem vínculo;
                // usá-lo depois de uma renomeação permitia adotar as horas de
                // outro jogo que por acaso tinha o novo nome.
                var localKeys = group.Select(g => g.Id).Where(id => !string.IsNullOrEmpty(id)).ToHashSet();
                var linked = history
                    .Where(entry => localKeys.Contains(entry.LibraryGameKey))
                    .ToList();
                int steamAppId = group.Select(game => HistoryAppId(game)).FirstOrDefault(id => id > 0);
                if (steamAppId == 0)
                    steamAppId = linked
                        .Where(entry => entry.SteamAppId > 0 &&
                            (newest.IgdbId == 0 || entry.IgdbId == newest.IgdbId))
                        .Select(entry => entry.SteamAppId)
                        .FirstOrDefault();
                // Identidade confirmada é irreversível para o mesmo item local.
                // Se o executável/ID mudou, o registro antigo fica no histórico e
                // um novo registro começa do zero. Horas nunca trocam de jogo.
                // Um registro IGDB ligado ao mesmo item confirma que o Steam
                // legado pertence ao mesmo jogo. Sem essa confirmação, limpar
                // o Steam e definir outro IGDB continua sendo troca de jogo.
                bool confirmedIgdbLink = newest.IgdbId > 0 &&
                    linked.Any(entry => entry.IgdbId == newest.IgdbId);
                var detached = new List<GameHistoryEntry>();
                bool Conflicts(GameHistoryEntry entry) =>
                    (entry.StatisticsKey.Length > 0 && !group.Any(g => g.EvidenceKey == entry.StatisticsKey)) ||
                    (steamAppId > 0 && entry.SteamAppId > 0 && entry.SteamAppId != steamAppId) ||
                    (newest.IgdbId > 0 && entry.IgdbId > 0 && entry.IgdbId != newest.IgdbId) ||
                    // Um registro IGDB sem Steam só é outro jogo quando o item
                    // local não confirma esse mesmo IGDB. Steam e IGDB do mesmo
                    // jogo podem coexistir e precisam ser unificados.
                    (steamAppId > 0 && entry.SteamAppId == 0 && entry.IgdbId > 0 &&
                     (newest.IgdbId == 0 || entry.IgdbId != newest.IgdbId)) ||
                    // Steam -> IGDB (ou o inverso) é troca de identidade. Um
                    // registro legado que já aponta para o mesmo IGDB continua
                    // sendo o mesmo jogo e não pode ser separado pelo nome.
                    (entry.SteamAppId > 0 && steamAppId == 0 && newest.IgdbId > 0 &&
                     entry.IgdbId != newest.IgdbId && !confirmedIgdbLink);
                foreach (GameHistoryEntry old in linked.Where(Conflicts))
                {
                    if (old.StatisticsKey.Length == 0) old.StatisticsKey = old.LibraryGameKey;
                    old.LibraryGameKey = "";
                    detached.Add(old);
                }
                if (detached.Count > 0)
                {
                    foreach (GameModel item in group)
                    {
                        if (detached.Any(h => h.StatisticsKey == item.EvidenceKey))
                            item.StartNewStatistics();
                    }
                    played = false;
                }
                List<GameHistoryEntry> matches;
                if (steamAppId > 0)
                {
                    matches = historyBySteam[steamAppId].ToList();
                }
                else if (newest.IgdbId > 0)
                {
                    matches = historyByIgdb[newest.IgdbId].ToList();
                }
                else
                {
                    matches = new List<GameHistoryEntry>();
                }
                // O mesmo jogo pode estar dividido em um registro Steam e outro
                // IGDB. Os dois IDs compatíveis formam uma única identidade.
                if (newest.IgdbId > 0)
                {
                    foreach (GameHistoryEntry igdbEntry in historyByIgdb[newest.IgdbId])
                        if (!matches.Contains(igdbEntry)) matches.Add(igdbEntry);
                }
                if (confirmedIgdbLink)
                {
                    var linkedSteamIds = linked
                        .Where(entry => entry.SteamAppId > 0)
                        .Select(entry => entry.SteamAppId)
                        .Distinct()
                        .Take(2)
                        .ToArray();
                    if (linkedSteamIds.Length == 1)
                        foreach (GameHistoryEntry steamEntry in linked.Where(entry =>
                                     entry.SteamAppId == linkedSteamIds[0]))
                            if (!matches.Contains(steamEntry)) matches.Add(steamEntry);
                }
                if (matches.Count == 0 && steamAppId == 0)
                {
                    var local = localKeys.SelectMany(key => historyByLocalKey[key]).ToList();
                    matches = local.Where(h => h.IgdbId == 0 || h.IgdbId == newest.IgdbId).ToList();
                }
                // O vínculo local identifica a mesma instalação mesmo quando o
                // histórico já tem Steam e o IGDB acabou de ser definido.
                if (matches.Count == 0 && linked.Count > 0)
                    matches = linked.Where(entry => !detached.Any(old => ReferenceEquals(old, entry)) &&
                        (entry.SteamAppId == 0 || steamAppId == 0 || entry.SteamAppId == steamAppId) &&
                        (entry.IgdbId == 0 || newest.IgdbId == 0 || entry.IgdbId == newest.IgdbId)).ToList();
                if (matches.Count == 0 && historyByName.TryGetValue(nameKey, out var sameName) &&
                    !ambiguousNames.Contains(nameKey))
                    matches = sameName.Where(entry => entry.SteamAppId == 0 && entry.IgdbId == 0 &&
                        (localKeys.Contains(entry.LibraryGameKey) || entry.LibraryGameKey.Length == 0 && group.Any(entry.MatchesLegacySession))).ToList();

                // A legacy match also requires the same session. A title alone is never evidence.
                if (matches.Count == 0 && linked.Count == 0 && steamAppId == 0 && newest.IgdbId == 0 &&
                    !ambiguousNames.Contains(nameKey) && historyByName.TryGetValue(nameKey, out var legacyName))
                {
                    var legacy = legacyName.Where(entry => entry.LibraryGameKey.Length == 0 &&
                        entry.SteamAppId > 0 && entry.IgdbId == 0 && entry.LastPlayed > DateTime.MinValue &&
                        group.Any(entry.MatchesLegacySession)).Take(2).ToArray();
                    if (legacy.Length == 1) matches = [legacy[0]];
                }
                matches.RemoveAll(item =>
                    (steamAppId > 0 && item.SteamAppId > 0 && item.SteamAppId != steamAppId) ||
                    (newest.IgdbId > 0 && item.IgdbId > 0 && item.IgdbId != newest.IgdbId));

                // Nenhuma heurística pode trazer de volta um registro que foi
                // desligado por troca de identidade. O antigo permanece no
                // histórico, mas não recebe nem fornece horas para o novo item.
                if (detached.Count > 0)
                    matches.RemoveAll(item => detached.Any(old => ReferenceEquals(old, item)));

                GameHistoryEntry? entry = matches
                    .OrderByDescending(item => item.TotalPlaytimeMinutes)
                    .ThenByDescending(item => item.LastPlayed)
                    .FirstOrDefault();
                if (entry == null)
                {
                    if (!played) continue;
                    entry = new GameHistoryEntry
                    {
                        Id = Guid.NewGuid().ToString("N"),
                        SteamAppId = steamAppId,
                        Name = newest.Name,
                        // Duplicatas da biblioteca com a mesma identidade são o mesmo jogo.
                        // Somá-las criava horas extras antes de qualquer sincronização.
                        TotalPlaytimeMinutes = group.Max(game => Math.Max(0, game.TotalPlaytimeMinutes)),
                        LastSessionMinutes = newest.LastSessionMinutes,
                        FirstPlayed = newest.LastPlayed > DateTime.MinValue ? newest.LastPlayed : DateTime.Now,
                        LastPlayed = newest.LastPlayed,
                        ShowcaseVerticalImageUrl = FirstNotBlank(group.Select(game => game.GridSourceUrl)),
                        ShowcaseVerticalLocalImage = FirstNotBlank(group.Select(game => game.GridStaticImage).Concat(group.Select(game => game.GridImage))),
                        HistoryHorizontalImageUrl = FirstNotBlank(group.Select(game => game.GridHorizontalSourceUrl)),
                        HistoryHorizontalLocalImage = FirstNotBlank(group.Select(game => game.GridHorizontalStaticImage).Concat(group.Select(game => game.GridHorizontalImage))),
                        ProfileBannerImageUrl = FirstNotBlank(group.Select(game => game.HeroSourceUrl)
                            .Concat(group.Select(game => IsRemoteArtworkUrl(game.HeroImage) ? game.HeroImage : ""))),
                        ProfileBannerLocalImage = FirstNotBlank(group.Select(game => game.HeroStaticImage).Concat(group.Select(game => game.HeroImage)))
                    };
                    history.Add(entry);
                }
                if (!string.IsNullOrEmpty(newest.Id)) entry.LibraryGameKey = newest.Id;
                if (string.IsNullOrWhiteSpace(entry.OriginalCatalogTitle)) entry.OriginalCatalogTitle = newest.CatalogTitle;
                if (entry.StatisticsKey.Length == 0 && newest.StatisticsKey.Length > 0) entry.StatisticsKey = newest.StatisticsKey;
                if (steamAppId > 0) entry.SteamAppId = steamAppId;
                if (newest.IgdbId > 0) entry.IgdbId = newest.IgdbId;
                // O histórico é a fonte da identidade já confirmada. Se o item
                // local perdeu o ID (restauração, edição ou versão antiga),
                // devolva o vínculo em vez de pedir uma nova confirmação.
                if (group.All(item => item.LocalSteamAppId <= 0) && entry.SteamAppId > 0)
                    foreach (GameModel item in group) item.LocalSteamAppId = entry.SteamAppId;
                if (group.All(item => item.IgdbId == 0) && entry.IgdbId > 0)
                    foreach (GameModel item in group) item.IgdbId = entry.IgdbId;
                foreach (GameHistoryEntry duplicate in matches.Where(item => !ReferenceEquals(item, entry)))
                {
                    entry.TotalPlaytimeMinutes = Math.Max(entry.TotalPlaytimeMinutes, duplicate.TotalPlaytimeMinutes);
                    if (entry.SteamAppId == 0) entry.SteamAppId = duplicate.SteamAppId;
                    if (entry.IgdbId == 0) entry.IgdbId = duplicate.IgdbId;
                    if (entry.LibraryGameKey.Length == 0) entry.LibraryGameKey = duplicate.LibraryGameKey;
                    if (entry.LastPlayed < duplicate.LastPlayed) entry.LastPlayed = duplicate.LastPlayed;
                    if (entry.FirstPlayed == DateTime.MinValue || (duplicate.FirstPlayed > DateTime.MinValue && duplicate.FirstPlayed < entry.FirstPlayed)) entry.FirstPlayed = duplicate.FirstPlayed;
                    entry.ShowcaseVerticalImageUrl = FirstNotBlank(new[] { entry.ShowcaseVerticalImageUrl, duplicate.ShowcaseVerticalImageUrl });
                    entry.ShowcaseVerticalLocalImage = FirstNotBlank(new[] { entry.ShowcaseVerticalLocalImage, duplicate.ShowcaseVerticalLocalImage });
                    entry.HistoryHorizontalImageUrl = FirstNotBlank(new[] { entry.HistoryHorizontalImageUrl, duplicate.HistoryHorizontalImageUrl });
                    entry.HistoryHorizontalLocalImage = FirstNotBlank(new[] { entry.HistoryHorizontalLocalImage, duplicate.HistoryHorizontalLocalImage });
                    entry.ProfileBannerImageUrl = FirstNotBlank(new[] { entry.ProfileBannerImageUrl, duplicate.ProfileBannerImageUrl });
                    entry.ProfileBannerLocalImage = FirstNotBlank(new[] { entry.ProfileBannerLocalImage, duplicate.ProfileBannerLocalImage });
                    history.RemoveAll(item => ReferenceEquals(item, duplicate));
                }

                var latestGame = group.OrderByDescending(game => game.LastPlayed).First();
                long currentTotal = group.Max(game => Math.Max(0, game.TotalPlaytimeMinutes));
                if (currentTotal > entry.TotalPlaytimeMinutes)
                {
                    entry.TotalPlaytimeMinutes = currentTotal;
                    entry.LastSessionMinutes = latestGame.LastSessionMinutes;
                }
                if (latestGame.LastPlayed > entry.LastPlayed)
                {
                    entry.LastPlayed = latestGame.LastPlayed;
                    entry.LastSessionMinutes = latestGame.LastSessionMinutes;
                }
                if (entry.FirstPlayed == DateTime.MinValue && entry.LastPlayed > DateTime.MinValue)
                    entry.FirstPlayed = entry.LastPlayed;

                entry.Name = latestGame.Name;
                entry.GridImage = FirstNotBlank(new[] { entry.GridImage }.Concat(group.Select(game => game.GridImage)));
                entry.GridStaticImage = FirstNotBlank(new[] { entry.GridStaticImage }.Concat(group.Select(game => game.GridStaticImage)));
                entry.GridHorizontalImage = FirstNotBlank(new[] { entry.GridHorizontalImage }.Concat(group.Select(game => game.GridHorizontalImage)));
                entry.GridHorizontalStaticImage = FirstNotBlank(new[] { entry.GridHorizontalStaticImage }.Concat(group.Select(game => game.GridHorizontalStaticImage)));
                if (string.IsNullOrWhiteSpace(entry.ShowcaseVerticalImageUrl))
                    entry.ShowcaseVerticalImageUrl = FirstNotBlank(group.Select(game => game.GridSourceUrl));
                if (string.IsNullOrWhiteSpace(entry.ShowcaseVerticalLocalImage))
                    entry.ShowcaseVerticalLocalImage = FirstNotBlank(group.Select(game => game.GridStaticImage).Concat(group.Select(game => game.GridImage)));
                if (string.IsNullOrWhiteSpace(entry.HistoryHorizontalImageUrl))
                    entry.HistoryHorizontalImageUrl = FirstNotBlank(group.Select(game => game.GridHorizontalSourceUrl));
                if (string.IsNullOrWhiteSpace(entry.HistoryHorizontalLocalImage))
                    entry.HistoryHorizontalLocalImage = FirstNotBlank(group.Select(game => game.GridHorizontalStaticImage).Concat(group.Select(game => game.GridHorizontalImage)));
                if (string.IsNullOrWhiteSpace(entry.ProfileBannerImageUrl))
                    entry.ProfileBannerImageUrl = FirstNotBlank(group.Select(game => game.HeroSourceUrl)
                        .Concat(group.Select(game => IsRemoteArtworkUrl(game.HeroImage) ? game.HeroImage : "")));
                if (string.IsNullOrWhiteSpace(entry.ProfileBannerLocalImage))
                    entry.ProfileBannerLocalImage = FirstNotBlank(group.Select(game => game.HeroStaticImage).Concat(group.Select(game => game.HeroImage)));
                entry.IconBase64 = FirstNotBlank(group.Select(game => game.DisplayIcon)
                    .Append(group.All(game => game.IsEmulated) ? "" : entry.IconBase64));
                entry.Source = FirstNotBlank(group.Select(game => game.Source).Append(entry.Source));

                foreach (var game in group)
                {
                    if (entry.StatisticsKey.Length > 0 && game.Id == entry.LibraryGameKey)
                        game.StatisticsKey = entry.StatisticsKey;
                    game.TotalPlaytimeMinutes = entry.TotalPlaytimeMinutes;
                    game.LastSessionMinutes = entry.LastSessionMinutes;
                    if (entry.LastPlayed > game.LastPlayed) game.LastPlayed = entry.LastPlayed;
                }
            }

            // A new revision here invalidates the verified Drive profile, even if only the library changed.
            if (!_historyStateRevisions.TryGetValue(history, out var source) || source.Revision == 0 ||
                history.Any(entry => string.IsNullOrWhiteSpace(entry.Name) || entry.TotalPlaytimeMinutes < 1) ||
                !history.SequenceEqual(originalEntries))
                SaveGameHistory(history);
        }

        private void RenameGameHistoryEntry(string owner, GameModel game, string oldName, string newName)
        {
            lock (_gameHistoryFileLock)
            {
                List<GameHistoryEntry> history = LoadGameHistoryForOwner(owner);
                int steamAppId = HistoryAppId(game);
                var matches = history.Where(entry => game.Id.Length > 0 && entry.LibraryGameKey == game.Id).ToList();
                if (matches.Count == 0 && steamAppId > 0)
                    matches = history.Where(entry => entry.SteamAppId == steamAppId).ToList();
                else if (matches.Count == 0 && game.IgdbId > 0)
                    matches = history.Where(entry => entry.IgdbId == game.IgdbId).ToList();
                // Never consider the new display name as an identity lookup.
                if (matches.Count == 0 && game.LastPlayed > DateTime.MinValue)
                {
                    var legacy = history.Where(entry => entry.LibraryGameKey.Length == 0 &&
                        NormalizeGameName(entry.Name) == NormalizeGameName(oldName) &&
                        entry.LastPlayed == game.LastPlayed && entry.TotalPlaytimeMinutes == game.TotalPlaytimeMinutes &&
                        entry.TotalPlaytimeMinutes > 0).Take(2).ToList();
                    if (legacy.Count == 1) matches = legacy;
                }
                // Uma identidade confirmada nunca é absorvida por outra. Sem
                // este filtro, renomear um item sem ID podia escolher o maior
                // histórico homônimo e levar 10 mil horas para outro jogo.
                matches.RemoveAll(item =>
                    (steamAppId > 0 ? item.SteamAppId > 0 && item.SteamAppId != steamAppId : item.SteamAppId > 0) ||
                    (game.IgdbId > 0 ? item.IgdbId > 0 && item.IgdbId != game.IgdbId : item.IgdbId > 0));
                if (matches.Count == 0) return;

                GameHistoryEntry target = matches
                    .OrderByDescending(entry => entry.TotalPlaytimeMinutes)
                    .ThenByDescending(entry => entry.LastPlayed)
                    .First();
                // Renomear é só apresentação. Se o executável/ID mudou, a
                // reconciliação precisa separar os registros; nunca transfira
                // horas para outra identidade por causa do nome.
                bool compatible =
                    (target.SteamAppId == 0 || target.SteamAppId == steamAppId) &&
                    (target.IgdbId == 0 || target.IgdbId == game.IgdbId);
                if (!compatible) return;
                // Preserve a identidade Steam no item local. Sem isso, um
                // histórico legado dependia do nome antigo e uma renomeação
                // podia parecer troca de jogo na próxima reconciliação.
                if (string.IsNullOrWhiteSpace(target.OriginalCatalogTitle)) target.OriginalCatalogTitle = oldName;
                if (game.LocalSteamAppId == 0 && target.SteamAppId > 0)
                    game.LocalSteamAppId = target.SteamAppId;
                foreach (GameHistoryEntry other in matches.Where(entry => !ReferenceEquals(entry, target)))
                {
                    target.TotalPlaytimeMinutes = Math.Max(target.TotalPlaytimeMinutes, other.TotalPlaytimeMinutes);
                    target.LastPlayed = target.LastPlayed > other.LastPlayed ? target.LastPlayed : other.LastPlayed;
                    if (target.FirstPlayed == DateTime.MinValue || (other.FirstPlayed > DateTime.MinValue && other.FirstPlayed < target.FirstPlayed)) target.FirstPlayed = other.FirstPlayed;
                    target.ShowcaseVerticalImageUrl = FirstNotBlank(new[] { target.ShowcaseVerticalImageUrl, other.ShowcaseVerticalImageUrl });
                    target.ShowcaseVerticalLocalImage = FirstNotBlank(new[] { target.ShowcaseVerticalLocalImage, other.ShowcaseVerticalLocalImage });
                    target.HistoryHorizontalImageUrl = FirstNotBlank(new[] { target.HistoryHorizontalImageUrl, other.HistoryHorizontalImageUrl });
                    target.HistoryHorizontalLocalImage = FirstNotBlank(new[] { target.HistoryHorizontalLocalImage, other.HistoryHorizontalLocalImage });
                    target.ProfileBannerImageUrl = FirstNotBlank(new[] { target.ProfileBannerImageUrl, other.ProfileBannerImageUrl });
                    target.ProfileBannerLocalImage = FirstNotBlank(new[] { target.ProfileBannerLocalImage, other.ProfileBannerLocalImage });
                    history.RemoveAll(item => ReferenceEquals(item, other));
                }
                target.Name = newName;
                // Renomear não altera SteamAppId nem IgdbId. A identidade é
                // definida uma única vez e permanece irreversível.
                SaveGameHistory(history);
            }
        }


        private static long SaturatingAddPlaytimeMinutes(long current, long increment)
        {
            current = Math.Max(0, current);
            increment = Math.Max(0, increment);
            return current > long.MaxValue - increment ? long.MaxValue : current + increment;
        }

        private static long SaturatingSumPlaytimeMinutes(IEnumerable<long> values)
        {
            long total = 0;
            foreach (long value in values)
                total = SaturatingAddPlaytimeMinutes(total, value);
            return total;
        }


        private void SaveGames(List<GameModel> games,
            IReadOnlyDictionary<string, string?>? relatedWrites = null,
            IReadOnlyDictionary<string, long>? relatedRevisions = null, bool recordHistoryCheckpoint = false)
        {
            lock (_gamesFileLock)
            lock (_gameHistoryFileLock)
            {
                string owner = currentUserId;
                string path = Path.Combine(dataFolder, "users", owner, "games.json");
                _gameStateRevisions.TryGetValue(games, out var captured);
                if (captured != null &&
                    (!string.Equals(captured.Path, path, StringComparison.OrdinalIgnoreCase) ||
                     !string.Equals(captured.Owner, owner, StringComparison.OrdinalIgnoreCase)))
                    throw new OperationCanceledException("O perfil mudou antes da confirmação da biblioteca.");

                long expected = captured?.Revision ?? Doorpi.Storage.StateStorage.GetRevision(path);
                long committedRevision = 0;
                Doorpi.Storage.StateStorage.ExecuteTransaction(() =>
                {
                    var revisions = relatedRevisions == null ? new Dictionary<string, long>() :
                        relatedRevisions.ToDictionary(item => item.Key, item => item.Value);
                    revisions[path] = expected;
                    Doorpi.Storage.StateStorage.WriteBatchIfRevision(new Dictionary<string, string?>(), revisions);
                    // Library and history are committed together; a conflict cannot partially update history.
                    MergeGamesWithHistory(games, owner);
                    string json = JsonSerializer.Serialize(games, IndentedJsonOptions);
                    var writes = relatedWrites == null ? new Dictionary<string, string?>() :
                        relatedWrites.ToDictionary(item => item.Key, item => item.Value);
                    writes[path] = json;
                    Doorpi.Storage.StateStorage.WriteBatchIfRevision(writes, revisions);
                    committedRevision = Doorpi.Storage.StateStorage.GetRevision(path);
                    if (recordHistoryCheckpoint)
                    {
                        string directory = Path.GetDirectoryName(path)!;
                        Doorpi.Storage.StateStorage.WriteAllText(Path.Combine(directory, "game-history-reconciliation.json"),
                            JsonSerializer.Serialize(CaptureHistoryReconciliation(directory)), keepBackup: false);
                    }
                });
                TrackGameState(games, path, owner, committedRevision);
            }
        }

        private List<GameModel> LoadGames()
        {
            lock (_gamesFileLock)
            {
                string owner = currentUserId;
                string path = Path.Combine(dataFolder, "users", owner, "games.json");
                var snapshot = Doorpi.Storage.StateStorage.ReadEntitySnapshot(path);
                var games = snapshot.Entities.Select(entity => JsonSerializer.Deserialize<GameModel>(entity.Payload)
                    ?? throw new InvalidDataException("Biblioteca inválida.")).ToList();
                TrackGameState(games, path, owner, snapshot.Revision);
                return games;
            }
        }
        // 1. NOVA FUNÃ‡ÃƒO AUXILIAR: Detecta se o jogo Ã© realmente novo ou se Ã© um falso-positivo de migraÃ§Ã£o
        private bool IsGameActuallyNew(DateTime dateAdded, DateTime lastPlayed)
        {
            // Se a data for nula/mÃ­nima (arquivos de save antigos sem data), nÃ£o Ã© novo
            if (dateAdded <= DateTime.MinValue.AddDays(1)) return false;

            // Se jÃ¡ passou de 48 horas reais, definitivamente nÃ£o Ã© novo
            if ((DateTime.Now - dateAdded).TotalHours >= 48) return false;

            // A MÃGICA AQUI: Se o jogo foi jogado ANTES de ser "adicionado",
            // significa que Ã© um jogo legado que o sistema tentou colocar a data de hoje. Tira o badge!
            if (lastPlayed > DateTime.MinValue && lastPlayed < dateAdded.AddMinutes(-5)) return false;

            return true;
        }

        private static string FormatEmulatorDisplayName(string emulatorId)
        {
            string id = (emulatorId ?? "").Trim();
            if (string.IsNullOrWhiteSpace(id)) return "";

            var catalog = EmulatorCatalog.FirstOrDefault(item =>
                item.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
            if (catalog != null && !string.IsNullOrWhiteSpace(catalog.Name))
                return catalog.Name;

            return string.Join(" ", Regex.Split(id, @"[-_\s]+")
                .Where(part => !string.IsNullOrWhiteSpace(part))
                .Select(part => part.Length <= 4
                    ? part.ToUpperInvariant()
                    : char.ToUpperInvariant(part[0]) + part[1..]));
        }

        private Dictionary<string, string> LoadEmulatorDisplayNames()
            => LoadEmulatorConfigs()
                .Where(config => !string.IsNullOrWhiteSpace(config.Id))
                .GroupBy(config => config.Id, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(
                    group => group.Key,
                    group =>
                    {
                        string configuredName = group
                            .Select(config => config.Name)
                            .FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? "";
                        return !string.IsNullOrWhiteSpace(configuredName)
                            ? configuredName
                            : FormatEmulatorDisplayName(group.Key);
                    },
                    StringComparer.OrdinalIgnoreCase);

        private object MapGameToAnonObject(
            GameModel game,
            bool isFeatured,
            IReadOnlyDictionary<string, string>? emulatorNames = null,
            HashSet<string>? blockedStores = null, Lazy<AppCacheModel?>? iconCatalog = null)
        {
            string localGridPath = string.IsNullOrEmpty(game.GridImage) ? "" :
                Path.Combine(dataFolder,
                    new Uri(game.GridImage).AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            string iconBase64 = ResolveGameIconBase64(game, iconCatalog);

            return new
            {
                id = !string.IsNullOrEmpty(game.LaunchUrl) ? game.LaunchUrl : game.Path,
                steamAppId = Social.SocialSnapshot.SteamId(game),
                name = game.Name,
                path = game.Path,
                launchUrl = game.LaunchUrl,
                launchCommand = game.LaunchCommand,
                emulatorId = game.EmulatorId,
                emulatorName = !string.IsNullOrWhiteSpace(game.EmulatorId) &&
                               emulatorNames != null &&
                               emulatorNames.TryGetValue(game.EmulatorId, out string? configuredEmulatorName)
                    ? configuredEmulatorName
                    : FormatEmulatorDisplayName(game.EmulatorId),
                emulatorDiscPaths = game.EmulatorDiscPaths,
                type = "game",
                imageData = game.GridImage,
                staticImageData = game.GridStaticImage,
                horizontalImage = game.GridHorizontalImage,
                staticHorizontalImage = game.GridHorizontalStaticImage,
                hero = game.HeroImage,
                heroSourceUrl = game.HeroSourceUrl,
                staticHero = game.HeroStaticImage,
                logo = game.LogoImage,
                staticLogo = game.LogoStaticImage,
                trailerSource = game.TrailerSource,
                trailerType = game.TrailerType,
                iconBase64,
                totalPlaytimeMinutes = game.TotalPlaytimeMinutes,
                lastSessionMinutes = game.LastSessionMinutes,
                lastPlayed = game.LastPlayed,
                hasBeenPlayed = HasGameBeenPlayed(game),
                source = StorePolicyKeyForGame(game),
                isAdminLocked = blockedStores?.Contains(StorePolicyKeyForGame(game)) ?? IsGameBlockedForCurrentUser(game),
                adminLockReason = "blocked-store",
                isFeatured = isFeatured,
                isNew = false, // <--- CORREÃ‡ÃƒO APLICADA
                isAnimated = IsLocalFileAnimated(localGridPath),
            };
        }

        private void LoadGamesIntoUI(Lazy<AppCacheModel?>? iconCatalog = null)
        {
            if (!_interactiveUserSessionStarted) return;
            var allGames = LoadGames();
            var emulatorNames = LoadEmulatorDisplayNames();
            var blockedStores = GetEffectiveBlockedStores();

            var featured = allGames
                .Where(g => g.LastPlayed > DateTime.MinValue)
                .OrderByDescending(g => g.LastPlayed)
                .FirstOrDefault()
                ?? allGames.OrderByDescending(g => g.DateAdded).FirstOrDefault();

            var sortedGames = new List<object>();
            iconCatalog ??= new Lazy<AppCacheModel?>(LoadAppCache);

            if (featured != null)
            {
                // Adiciona o Featured primeiro (posiÃ§Ã£o 0)
                sortedGames.Add(MapGameToAnonObject(featured, true, emulatorNames, blockedStores, iconCatalog));


                var others = allGames.Where(g => g != featured)
                    .OrderByDescending(g => g.LastPlayed > g.DateAdded ? g.LastPlayed : g.DateAdded)
                    .Take(11);

                foreach (var game in others)
                {
                    sortedGames.Add(MapGameToAnonObject(game, false, emulatorNames, blockedStores, iconCatalog));
                }
            }

            var payload = new { type = "renderGames", games = sortedGames };

            Dispatcher.Invoke(() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(payload))
            );
        }
        private void SendGameUpdateToUI(GameModel game, string? previousGameId = null)
        {
            string gameId = !string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.LaunchUrl : game.Path;
            if (string.IsNullOrWhiteSpace(gameId)) return;
            string previousId = (previousGameId ?? "").Trim();
            if (string.Equals(previousId, gameId, StringComparison.OrdinalIgnoreCase)) previousId = "";

            var payload = new
            {
                type = "gameUpdated",
                gameId,
                previousGameId = previousId,
                game = MapGameToAnonObject(game, isFeatured: false, LoadEmulatorDisplayNames())
            };
            void PostUpdate() =>
                webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(payload));

            if (Dispatcher.CheckAccess()) PostUpdate();
            else Dispatcher.Invoke(PostUpdate);
        }

        private void SendMediaAppUpdateToUI(MediaAppModel app, string? existingId = null)
        {
            string appId = !string.IsNullOrWhiteSpace(existingId)
                ? existingId
                : (!string.IsNullOrWhiteSpace(app.Id) ? app.Id : app.Url);
            if (string.IsNullOrWhiteSpace(appId)) return;

            if (string.IsNullOrWhiteSpace(app.IconBase64))
                app.IconBase64 = ResolveMediaIconBase64(app);

            void PostUpdate() => webView.CoreWebView2.PostWebMessageAsString(
                JsonSerializer.Serialize(new
                {
                    type = "mediaUpdated",
                    appId,
                    app
                }));

            if (Dispatcher.CheckAccess()) PostUpdate();
            else Dispatcher.Invoke(PostUpdate);
        }

        private string ResolveMediaIconBase64(MediaAppModel app, Lazy<AppCacheModel?>? iconCatalog = null)
        {
            if (!string.IsNullOrWhiteSpace(app.IconBase64)) return app.IconBase64;

            if (string.Equals(app.Type, "exe", StringComparison.OrdinalIgnoreCase))
            {
                foreach (string candidate in new[]
                         {
                             ResolveMediaExecutablePath(app, app.Url),
                             LaunchCommand.ExecutablePathOrName(app.LaunchCommand)
                         })
                {
                    string resolved = ResolveCurrentVersionedExecutablePath(candidate);
                    if (!File.Exists(resolved)) continue;
                    string icon = GetCachedIcon(resolved);
                    if (!string.IsNullOrWhiteSpace(icon)) return icon;
                }
            }

            try
            {
                string mediaKey = NormalizeAutoAddKey(app.Url);
                if (string.IsNullOrWhiteSpace(mediaKey)) return "";

                AppCacheModel? cache = iconCatalog == null ? LoadAppCache() : iconCatalog.Value;
                if (cache == null) return "";
                InstalledApp? match = cache.WindowsApps
                    .Concat(cache.FolderApps)
                    .Concat(cache.SteamApps)
                    .Concat(cache.EpicApps)
                    .Concat(cache.GogApps)
                    .Concat(cache.RiotApps)
                    .Concat(cache.XboxApps)
                    .FirstOrDefault(candidate =>
                        !string.IsNullOrWhiteSpace(candidate.IconBase64) &&
                        AutoAddKeysForApp(candidate).Contains(mediaKey, StringComparer.OrdinalIgnoreCase));
                return match?.IconBase64 ?? "";
            }
            catch
            {
                return "";
            }
        }

        private string ResolveGameIconBase64(GameModel game, Lazy<AppCacheModel?>? iconCatalog = null)
        {
            if (game.IsEmulated || !string.IsNullOrWhiteSpace(game.IconBase64)) return game.DisplayIcon;

            foreach (string candidate in new[]
                     {
                         game.Path,
                         LaunchCommand.ExecutablePathOrName(game.LaunchCommand)
                     })
            {
                string resolved = ResolveCurrentVersionedExecutablePath(candidate);
                if (!File.Exists(resolved)) continue;
                string icon = GetCachedIcon(resolved);
                if (!string.IsNullOrWhiteSpace(icon)) return icon;
            }

            try
            {
                AppCacheModel? cache = iconCatalog == null ? LoadAppCache() : iconCatalog.Value;
                if (cache == null) return "";
                InstalledApp? match = cache.WindowsApps
                    .Concat(cache.FolderApps)
                    .Concat(cache.SteamApps)
                    .Concat(cache.EpicApps)
                    .Concat(cache.GogApps)
                    .Concat(cache.RiotApps)
                    .Concat(cache.XboxApps)
                    .FirstOrDefault(app =>
                        !string.IsNullOrWhiteSpace(app.IconBase64) && InstalledAppMatchesGame(app, game));
                return match?.IconBase64 ?? "";
            }
            catch
            {
                return "";
            }
        }
        private void SendGameToUI(GameModel game, bool isFeatured = false)
        {
            string localGridPath = string.IsNullOrEmpty(game.GridImage) ? "" :
                Path.Combine(dataFolder,
                    new Uri(game.GridImage).AbsolutePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));
            string iconBase64 = ResolveGameIconBase64(game);
            var emulatorNames = LoadEmulatorDisplayNames();

            var data = new
            {
                type = "newGame",
                steamAppId = Social.SocialSnapshot.SteamId(game),
                name = game.Name,
                path = game.Path,
                launchUrl = game.LaunchUrl,
                launchCommand = game.LaunchCommand,
                emulatorId = game.EmulatorId,
                emulatorName = !string.IsNullOrWhiteSpace(game.EmulatorId) &&
                               emulatorNames.TryGetValue(game.EmulatorId, out string? configuredEmulatorName)
                    ? configuredEmulatorName
                    : FormatEmulatorDisplayName(game.EmulatorId),
                emulatorDiscPaths = game.EmulatorDiscPaths,
                imageData = game.GridImage,
                staticImageData = game.GridStaticImage,
                horizontalImage = game.GridHorizontalImage,
                staticHorizontalImage = game.GridHorizontalStaticImage,
                hero = game.HeroImage,
                heroSourceUrl = game.HeroSourceUrl,
                staticHero = game.HeroStaticImage,
                logo = game.LogoImage,
                staticLogo = game.LogoStaticImage,
                trailerSource = game.TrailerSource,
                trailerType = game.TrailerType,
                iconBase64,
                totalPlaytimeMinutes = game.TotalPlaytimeMinutes,
                lastSessionMinutes = game.LastSessionMinutes,
                lastPlayed = game.LastPlayed,
                hasBeenPlayed = HasGameBeenPlayed(game),
                source = StorePolicyKeyForGame(game),
                isAdminLocked = IsGameBlockedForCurrentUser(game),
                adminLockReason = "blocked-store",
                isFeatured = isFeatured,
                isNew = false, // <--- CORREÃ‡ÃƒO APLICADA
                isAnimated = IsLocalFileAnimated(localGridPath)
            };
            webView.CoreWebView2.PostWebMessageAsString(JsonSerializer.Serialize(data));
        }

        // ========================= HELPERS =========================

        private string GetSteamExePath()
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                string exePath = key?.GetValue("SteamExe") as string ?? "";

                if (!string.IsNullOrEmpty(exePath) && !exePath.Contains('\\'))
                {
                    var installPath = key?.GetValue("SteamPath") as string;
                    if (!string.IsNullOrEmpty(installPath))
                        exePath = Path.Combine(installPath, "steam.exe");
                }

                // A Steam costuma gravar no registro usando barras invertidas padrÃ£o web (/)
                return exePath.Replace("/", "\\");
            }
            catch { return ""; }
        }

        private string? GetGameNameFromFile(string exePath)
        {
            try
            {
                FileVersionInfo fi = FileVersionInfo.GetVersionInfo(exePath);
                if (!string.IsNullOrWhiteSpace(fi.ProductName) && !IsGenericExecutableStem(fi.ProductName))
                    return fi.ProductName.Trim();
                if (!string.IsNullOrWhiteSpace(fi.FileDescription) && !IsGenericExecutableStem(fi.FileDescription))
                    return fi.FileDescription.Trim();
            }
            catch { }
            return null;
        }

        private bool IsSystemComponent(string name, RegistryKey key)
        {
            var nameLower = name.ToLower();
            string[] blacklist =
            {
                "microsoft .net", "visual c++", "windows driver", "update for",
                "redistributable", "sdk", "library", "directx", "web-deploy",
                "security update", "language pack", "kb", "microsoft windows"
            };
            if (blacklist.Any(term => nameLower.Contains(term))) return true;
            if (Convert.ToInt32(key.GetValue("SystemComponent") ?? 0) == 1) return true;
            if (key.GetValue("DisplayIcon") == null && key.GetValue("InstallLocation") == null) return true;
            return false;
        }

        private string GetAppFolder(RegistryKey key)
        {
            var location = key.GetValue("InstallLocation") as string;
            if (!string.IsNullOrWhiteSpace(location))
            {
                string resolvedLocation = ResolveCurrentVersionedAppDirectory(location);
                if (Directory.Exists(resolvedLocation)) return resolvedLocation;
            }

            var icon = key.GetValue("DisplayIcon") as string;
            if (!string.IsNullOrWhiteSpace(icon))
            {
                string path = Environment.ExpandEnvironmentVariables(icon.Split(',')[0].Replace("\"", "").Trim());
                string folder = Directory.Exists(path) ? path : Path.GetDirectoryName(path) ?? "";
                string resolvedFolder = ResolveCurrentVersionedAppDirectory(folder);
                if (Directory.Exists(resolvedFolder)) return resolvedFolder;
            }
            return "";
        }

        private string ExtractIcon(string filePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return "";

                if (filePath.EndsWith(".ico", StringComparison.OrdinalIgnoreCase))
                {
                    using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var decoder = new System.Windows.Media.Imaging.IconBitmapDecoder(
                        fs,
                        System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                        System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);

                    var bestFrame = decoder.Frames.OrderByDescending(f => f.PixelWidth).FirstOrDefault();
                    if (bestFrame != null)
                    {
                        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
                        encoder.Frames.Add(bestFrame);
                        using var ms = new MemoryStream();
                        encoder.Save(ms);
                        return Convert.ToBase64String(ms.ToArray());
                    }
                }

                using var icon = System.Drawing.Icon.ExtractAssociatedIcon(filePath);
                if (icon != null)
                {
                    using var ms = new MemoryStream();
                    using var bitmap = icon.ToBitmap();
                    bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
            catch { }
            return "";
        }
        private Thread? _mainUiGamepadThread;
        private volatile bool _mainUiGamepadActive = false;
        private volatile bool _mainUiGamepadSuspendedForGame = false;
        private volatile bool _mainUiOwnsDirectionalNavigation = true;
        private long _mainUiGamepadSuppressUntilUtcTicks = 0;
        private IntPtr _mainWindowHandle = IntPtr.Zero;
        private bool IsDoorpiMainWindowForeground()
        {
            var hwnd = _mainWindowHandle;
            if (hwnd == IntPtr.Zero)
            {
                try
                {
                    Dispatcher.Invoke(() =>
                    {
                        _mainWindowHandle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
                        hwnd = _mainWindowHandle;
                    });
                }
                catch { return false; }
            }

            if (hwnd == IntPtr.Zero) return false;

            var foreground = GetForegroundWindow();
            if (foreground == hwnd) return true;
            if (foreground != IntPtr.Zero && IsChild(hwnd, foreground)) return true;

            try
            {
                if (Dispatcher.Invoke(() => IsActive || IsKeyboardFocusWithin || webView.IsKeyboardFocusWithin))
                    return true;
            }
            catch { }

            try
            {
                if (foreground != IntPtr.Zero)
                {
                    GetWindowProcessId(foreground, out var pidRaw);
                    if (pidRaw == Environment.ProcessId)
                        return true;
                }
            }
            catch { }

            return false;
        }

        private void SuspendMainUiGamepadForGameLaunch(int milliseconds = 15000)
        {
            _mainUiOwnsDirectionalNavigation = false;
            _mainUiGamepadSuspendedForGame = true;
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks,
                DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks);
        }

        private bool IsMainUiGamepadSuspendedForGame()
        {
            if (!_mainUiGamepadSuspendedForGame) return false;

            var resumeAt = Interlocked.Read(ref _mainUiGamepadSuppressUntilUtcTicks);
            if (DateTime.UtcNow.Ticks < resumeAt) return true;
            if (!IsDoorpiMainWindowForeground()) return true;

            _mainUiGamepadSuspendedForGame = false;
            Interlocked.Exchange(ref _mainUiGamepadSuppressUntilUtcTicks, 0);
            return false;
        }

        private void StartMainUiGamepadNavigation()
        {
            if (_mainUiGamepadActive) return;
            ArmMainUiGamepadStartupGrace(RequiresConsoleShellStartupGate() ? 12000 : 3000);
            _mainUiGamepadActive = true;
            _mainUiGamepadThread = new Thread(MainUiGamepadLoop) { IsBackground = true };
            _mainUiGamepadThread.Start();
        }



        private long _returnFromExternalModeSuppressUntil = 0;

        private long _mainUiGamepadStartupGraceUntilUtcTicks = 0;

        private readonly struct MainUiGamepadSnapshot
        {
            public MainUiGamepadSnapshot(
                double axisX,
                double axisY,
                ushort buttons)
            {
                AxisX = axisX;
                AxisY = axisY;
                Buttons = buttons;
            }

            public double AxisX { get; }
            public double AxisY { get; }
            public ushort Buttons { get; }
        }

        private bool TryReadMainUiGamepadSnapshot(out MainUiGamepadSnapshot snapshot)
        {
            var input = GetUnifiedControllerInput();
            if (!input.Connected)
            {
                snapshot = default;
                return false;
            }

            snapshot = new MainUiGamepadSnapshot(
                input.ThumbLX,
                input.ThumbLY,
                input.Buttons);
            return true;
        }

        private void ArmMainUiGamepadStartupGrace(int milliseconds)
        {
            Interlocked.Exchange(
                ref _mainUiGamepadStartupGraceUntilUtcTicks,
                DateTime.UtcNow.AddMilliseconds(milliseconds).Ticks);
        }

        private bool IsMainUiGamepadStartupSensitivePhase()
        {
            if (!RequiresConsoleShellStartupGate())
                return false;

            if (!_interactiveUserSessionStarted)
                return true;

            if (Volatile.Read(ref _homeNavigationCompleted) == 0)
                return true;

            if (Volatile.Read(ref _userSwitchInProgress) == 1)
                return true;

            if (_useNativeBootIntro && Volatile.Read(ref _nativeBootIntroHandoffComplete) == 0)
                return true;

            return DateTime.UtcNow.Ticks < Interlocked.Read(ref _mainUiGamepadStartupGraceUntilUtcTicks);
        }

        private void PostMainUiControllerSnapshot(XInputSnapshot snapshot, ushort pressedButtons)
        {
            const ushort actionMask = 0xFFF0; // All buttons/triggers, excluding D-pad.
            string payload = JsonSerializer.Serialize(new
            {
                type = "nativeControllerSnapshot",
                connected = snapshot.Connected,
                buttons = snapshot.Buttons & actionMask,
                pressed = pressedButtons & actionMask,
                dpad = snapshot.Buttons & 0x000F,
                controlCaptureSuppressed = IsControlCaptureActive(),
                leftX = snapshot.ThumbLX,
                leftY = snapshot.ThumbLY,
                rightX = snapshot.ThumbRX,
                rightY = snapshot.ThumbRY
            });

            Dispatcher.BeginInvoke(() =>
            {
                try { webView?.CoreWebView2?.PostWebMessageAsString(payload); }
                catch { }
            });
        }

        private void MainUiGamepadLoop()
        {
            const int INITIAL_DELAY_MS = 400;
            const int REPEAT_DELAY_MS = 80;
            const double AXIS_THRESHOLD = 0.6;

            int moveState = 0;
            string? currentDir = null;
            DateTime lastMoveTime = DateTime.MinValue;
            bool hadPreviousInput = false;
            var buttonTracker = new XInputButtonTracker();
            var initialSnapshot = XInputControllerHub.Read();
            buttonTracker.Update(initialSnapshot);
            ushort lastPostedButtons = ushort.MaxValue;
            bool lastPostedConnected = !initialSnapshot.Connected;
            long lastControllerPostAt = long.MinValue;
            double lastPostedRightX = 0;
            double lastPostedRightY = 0;
            double lastPostedLeftX = 0;
            double lastPostedLeftY = 0;
            ushort lastPostedDpad = ushort.MaxValue;
            bool controlEditorOwnedInputLastFrame = false;

            while (_mainUiGamepadActive)
            {
                bool startupSensitivePhase = IsMainUiGamepadStartupSensitivePhase();
                try
                {
                    var controllerSnapshot = XInputControllerHub.Read();
                    buttonTracker.Update(controllerSnapshot);
                    ProcessScreenshotShortcut(controllerSnapshot);
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    if (buttonTracker.TaskSwitcherShortcutJustPressed ||
                        Volatile.Read(ref _nativeTaskSwitcherActive) == 1)
                    {
                        moveState = 0;
                        currentDir = null;
                        Thread.Sleep(8);
                        continue;
                    }

                    if (IsGameplayBackgroundMode)
                    {
                        moveState = 0;
                        currentDir = null;
                        hadPreviousInput = true;
                        if (buttonTracker.ReturnShortcutJustPressed)
                            Dispatcher.Invoke(MinimizeCurrentGameAndRestoreDoorpi);
                        Thread.Sleep(16);
                        continue;
                    }
                    ushort actionButtons = (ushort)(controllerSnapshot.Buttons & 0xFFF0);
                    ushort dpadButtons = (ushort)(controllerSnapshot.Buttons & 0x000F);
                    long nowTicks = Environment.TickCount64;
                    bool rightAnalogActive = Math.Abs(controllerSnapshot.ThumbRX) > 0.12 ||
                                             Math.Abs(controllerSnapshot.ThumbRY) > 0.12;
                    bool rightAnalogChanged = Math.Abs(controllerSnapshot.ThumbRX - lastPostedRightX) > 0.04 ||
                                              Math.Abs(controllerSnapshot.ThumbRY - lastPostedRightY) > 0.04;
                    bool leftAnalogActive = Math.Abs(controllerSnapshot.ThumbLX) > 0.12 ||
                                            Math.Abs(controllerSnapshot.ThumbLY) > 0.12;
                    bool leftAnalogChanged = Math.Abs(controllerSnapshot.ThumbLX - lastPostedLeftX) > 0.04 ||
                                             Math.Abs(controllerSnapshot.ThumbLY - lastPostedLeftY) > 0.04;
                    if (buttonTracker.PressedButtons != 0 ||
                        actionButtons != lastPostedButtons ||
                        dpadButtons != lastPostedDpad ||
                        controllerSnapshot.Connected != lastPostedConnected ||
                        rightAnalogChanged ||
                        leftAnalogChanged ||
                        (rightAnalogActive && nowTicks - lastControllerPostAt >= 32) ||
                        (leftAnalogActive && nowTicks - lastControllerPostAt >= 32) ||
                        lastControllerPostAt == long.MinValue ||
                        nowTicks - lastControllerPostAt >= 250)
                    {
                        PostMainUiControllerSnapshot(controllerSnapshot, buttonTracker.PressedButtons);
                        lastPostedButtons = actionButtons;
                        lastPostedConnected = controllerSnapshot.Connected;
                        lastPostedRightX = controllerSnapshot.ThumbRX;
                        lastPostedRightY = controllerSnapshot.ThumbRY;
                        lastPostedLeftX = controllerSnapshot.ThumbLX;
                        lastPostedLeftY = controllerSnapshot.ThumbLY;
                        lastPostedDpad = dpadButtons;
                        lastControllerPostAt = nowTicks;
                    }
                    if (IsControlCaptureActive())
                    {
                        moveState = 0;
                        currentDir = null;
                        hadPreviousInput = true;
                        Thread.Sleep(8);
                        continue;
                    }
                    bool foregroundOk = IsDoorpiMainWindowForeground() ||
                                            (DateTime.UtcNow.Ticks - Interlocked.Read(ref _focusRestoredAtTicks))
                                            < TimeSpan.FromSeconds(2).Ticks;
                    bool controlEditorOwnsInput = _controlEditorOpen && foregroundOk;
                    if (controlEditorOwnsInput != controlEditorOwnedInputLastFrame)
                    {
                        moveState = 0;
                        currentDir = null;
                        hadPreviousInput = false;
                        controlEditorOwnedInputLastFrame = controlEditorOwnsInput;
                    }

                    // Quando o overlay "Em execucao" esta no Doorpi, este loop e o
                    // unico dono da navegacao direcional. O JS continua responsavel
                    // apenas pelos botoes de acao, evitando dois movimentos por input.
                    bool executionLockOwnsMainUiInput = _executionLockActive && foregroundOk;
                    bool mainUiOwnsDirectionalNavigation =
                        (_mainUiOwnsDirectionalNavigation || controlEditorOwnsInput) && foregroundOk;
                    bool isLaunchingOrRunning = !executionLockOwnsMainUiInput &&
                        ((_gameSessionActive && !_gameIsMinimized)
                         || _mediaMouseActive
                         || _mediaExeModeActive
                         || _launcherMouseActive
                         || _systemControllerActive
                         || IsMainUiGamepadSuspendedForGame());

                    if ((_dialogModeActive && !controlEditorOwnsInput) ||
                        !foregroundOk ||
                        (!mainUiOwnsDirectionalNavigation &&
                         (_systemControllerActive || _launcherMouseActive || isLaunchingOrRunning)))
                    {
                        // QUANDO O JOGO ESTÃ RODANDO
                        if (_gameSessionActive && !_gameIsMinimized)
                        {
                            if (buttonTracker.ReturnShortcutJustPressed)
                                Dispatcher.Invoke(MinimizeCurrentGameAndRestoreDoorpi);
                        }
                        else
                        {
                            moveState = 0; currentDir = null;
                        }

                        // O Guide pode ser um pulso curto, especialmente no controle
                        // local enquanto um controle virtual do Parsec ocupa outro slot.
                        Thread.Sleep(8);
                        continue;
                    }

                    if (!TryReadMainUiGamepadSnapshot(out var input))
                    {
                        hadPreviousInput = false;
                        Thread.Sleep(startupSensitivePhase ? 18 : 10);
                        continue;
                    }

                    if (!hadPreviousInput)
                    {
                        moveState = 0;
                        currentDir = null;
                    }

                    double ax = input.AxisX;
                    double ay = input.AxisY;
                    ushort btn = input.Buttons;

                    if (DateTime.UtcNow.Ticks < Interlocked.Read(ref _returnFromExternalModeSuppressUntil))
                    {
                        hadPreviousInput = true;
                        Thread.Sleep(startupSensitivePhase ? 18 : 10);
                        continue;
                    }

                    // Abre o painel rapido apenas com o botao Select
                    if (DateTime.UtcNow.Ticks > Interlocked.Read(ref _returnFromExternalModeSuppressUntil))
                    {
                        if (!controlEditorOwnsInput &&
                            !buttonTracker.TaskSwitcherShortcutJustPressed &&
                            buttonTracker.AnyPressed(0x0020))
                        {
                            Dispatcher.BeginInvoke(() =>
                            {
                                if (webView?.CoreWebView2 != null)
                                    webView.CoreWebView2.PostWebMessageAsString("{\"type\":\"openQuickPanel\"}");
                            });
                        }
                    }

                    string? dir = null;
                    if (ax > AXIS_THRESHOLD || (btn & 0x0008) != 0) dir = "RIGHT";
                    else if (ax < -AXIS_THRESHOLD || (btn & 0x0004) != 0) dir = "LEFT";
                    else if (ay < -AXIS_THRESHOLD || (btn & 0x0002) != 0) dir = "DOWN";
                    else if (ay > AXIS_THRESHOLD || (btn & 0x0001) != 0) dir = "UP";

                    if (dir != null)
                    {
                        byte vk = dir switch { "RIGHT" => 0x27, "LEFT" => 0x25, "DOWN" => 0x28, _ => 0x26 };
                        var now = DateTime.Now;

                        if (dir != currentDir)
                        { SendVirtualKey(vk); lastMoveTime = now; moveState = 1; currentDir = dir; }
                        else if (moveState == 1 && (now - lastMoveTime).TotalMilliseconds > INITIAL_DELAY_MS)
                        { SendVirtualKey(vk); lastMoveTime = now; moveState = 2; }
                        else if (moveState == 2 && (now - lastMoveTime).TotalMilliseconds > REPEAT_DELAY_MS)
                        { SendVirtualKey(vk); lastMoveTime = now; }
                    }
                    else { moveState = 0; currentDir = null; }

                    hadPreviousInput = true;
                }
                catch (Exception ex) { Debug.WriteLine($"[MainUiGamepad] {ex.Message}"); }
                Thread.Sleep(startupSensitivePhase ? 18 : 10);
            }
        }
        private void CenterCursorOnScreen()
        {
            int centerX = (int)(System.Windows.SystemParameters.PrimaryScreenWidth / 2);
            int centerY = (int)(System.Windows.SystemParameters.PrimaryScreenHeight / 2);
            SetCursorPos(centerX, centerY);
        }

        private void ParkCursorAtPrimaryScreenBottomLeft()
        {
            int x = 1;
            int screenHeight = GetSystemMetrics(1); // SM_CYSCREEN, em pixels físicos
            int y = Math.Max(1, screenHeight - 2);
            _lastKnownCursorPos = new POINT { X = x, Y = y };
            SetCursorPos(x, y);
        }

        private int _cleanupAndExitStarted;


        private void CleanupAndExit()
        {
            if (Interlocked.Exchange(ref _cleanupAndExitStarted, 1) == 1) return;

            // O fechamento normal e o encerramento de sessão do Windows também
            // preservam a fração já completada desde o último checkpoint periódico.
            try { CommitActiveSession(); } catch { }
            try { _playtimeCheckpointTimer?.Dispose(); } catch { }
            _playtimeCheckpointTimer = null;
            try { StopScreenshotShareSessionForShutdown(); } catch { }

            DiscordRpcManager.Instance.Dispose();
            DisposeBluetoothManager();
            DisposeWifiManager();
            DisposeSoundManager();
            // 1. ForÃ§a o fechamento de todas as janelas secundÃ¡rias
            try { _storeDownloadWindow?.Close(); } catch { }
            try { _webAppWindow?.Close(); } catch { }
            try { _popupWindow?.Close(); } catch { }
            try { _desktopVkb?.Close(); } catch { }

            // 2. DestrÃ³i as instÃ¢ncias do WebView2 (Mata os processos filhos no Windows)
            try { CloseGenericBrowserExtensionsPopup(); } catch { }
            try { _genericBrowserExtensionPopupView?.Dispose(); } catch { }
            try { _ytWebView?.Dispose(); } catch { }
            try { _popupWebView?.Dispose(); } catch { }
            try { webView?.Dispose(); } catch { }
            ClearMediaWebViewEnvironmentReferences();
            _genericBrowserEnvironment = null;

            // 3. Cancela as threads de monitoramento ativas
            _mainUiGamepadActive = false;
            StopGlobalControllerShortcutMonitor();
            foreach (var session in _executableAppSessions.Values)
            {
                try { session.WatcherCts?.Cancel(); } catch { }
                session.ControllerActive = false;
            }
            try { lock (_gameLaunchMonitorLock) { _gameLaunchMonitorCts?.Cancel(); } } catch { }

            // 4. Limpa recursos de hardware (seu cÃ³digo original)
            StopMainScreenMouseWatch();
            ReleaseAllStuckKeys();
            _ = timeEndPeriod(1);

            // (Opcional) Se quiser garantir que processos executÃ¡veis de mÃ­dia morram junto:
            // try { if (_mediaExeProcess != null && !_mediaExeProcess.HasExited) _mediaExeProcess.Kill(true); } catch { }
        }
        private int GetSourcePriority(string source) => source switch
        {
            "Steam" => 1,
            "Epic" => 1,
            "GOG" => 1,
            "Riot" => 1,
            "Xbox" => 1,
            "Folder" => 2,
            "Windows" => 3,
            _ => 4
        };

        private string NormalizeGameName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "";
            return new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        private bool IsNameSimilar(string exeName, string folderName)
        {
            if (string.IsNullOrEmpty(exeName) || string.IsNullOrEmpty(folderName)) return false;
            string cleanExe = new string(exeName.Where(char.IsLetterOrDigit).ToArray()).ToLower();
            string cleanFolder = new string(folderName.Where(char.IsLetterOrDigit).ToArray()).ToLower();
            if (cleanExe.Length < 3) return cleanExe == cleanFolder;
            return cleanExe.Contains(cleanFolder) || cleanFolder.Contains(cleanExe);
        }
    }
}
