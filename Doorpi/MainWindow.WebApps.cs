using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Doorpi.Steam;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ShapePath = System.Windows.Shapes.Path;

namespace Doorpi
{
    public partial class MainWindow : Window
    {
        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int x, int y);

        [DllImport("user32.dll")]
        private static extern int ShowCursor(bool bShow);

        // ── Constantes mouse ──────────────────────────────────────────────────
        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        private const uint MOUSEEVENTF_WHEEL = 0x0800;
        private const uint MOUSEEVENTF_MOVE = 0x0001;
        private const uint MOUSEEVENTF_MOVE_NOCOALESCE = 0x2000;
        private const uint MOUSEEVENTF_XDOWN = 0x0080;
        private const uint MOUSEEVENTF_XUP = 0x0100;
        private const uint XBUTTON2 = 0x0002;
        private const uint XBUTTON1 = 0x0001; // Simula o botão "Voltar" (Mouse Button 4)

        // ── Constantes botões XInput ──────────────────────────────────────────
        private const ushort XI_DPAD_UP = 0x0001;
        private const ushort XI_DPAD_DOWN = 0x0002;
        private const ushort XI_DPAD_LEFT = 0x0004;
        private const ushort XI_DPAD_RIGHT = 0x0008;
        private const ushort XI_START = 0x0010;
        private const ushort XI_BACK = 0x0020;
        private const ushort XI_L3 = 0x0040;
        private const ushort XI_R3 = 0x0080;
        private const ushort XI_L1 = 0x0100;
        private const ushort XI_R1 = 0x0200;
        private const ushort XI_GUIDE = 0x0400;  // só via XInputGetStateEx
        private const ushort XI_A = 0x1000;
        private const ushort XI_B = 0x2000;
        private const ushort XI_X = 0x4000;
        private const ushort XI_Y = 0x8000;
        private const int VK_ESCAPE = 0x1B;
        private const int VK_HOME = 0x24;

        // ── Campos ────────────────────────────────────────────────────────────


        // Estado VKB — sincronizado entre thread do controller e mensagens web

        private const string YT_UA = "Mozilla/5.0 (PS4; Leanback Shell) Cobalt/26.lts.0-qa; compatible; Doorpi/1.6.1";
        private const string YT_TV_URL = "https://www.youtube.com/tv";
        private const string DoorpiBrowserAppId = "doorpi-browser";

        private static string CanonicalWebUrl(string? url)
        {
            if (string.IsNullOrWhiteSpace(url)) return "";
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
                return url.Trim().TrimEnd('/');

            string path = uri.AbsolutePath.TrimEnd('/');
            if (string.IsNullOrWhiteSpace(path)) path = "/";
            return $"{uri.Scheme.ToLowerInvariant()}://{uri.Host.ToLowerInvariant()}{path}";
        }

        private static bool IsSameCanonicalWebUrl(string? left, string? right)
            => !string.IsNullOrWhiteSpace(left) &&
               !string.IsNullOrWhiteSpace(right) &&
               string.Equals(CanonicalWebUrl(left), CanonicalWebUrl(right), StringComparison.OrdinalIgnoreCase);

        private static bool IsDoorpiYouTubeTvUrl(string? url)
            => IsSameCanonicalWebUrl(url, YT_TV_URL);

        private static bool IsDoorpiYouTubeTvApp(MediaAppModel? app, string? requestedUrl)
        {
            if (app != null)
            {
                return string.Equals(app.Id, "youtube", StringComparison.OrdinalIgnoreCase) &&
                       IsDoorpiYouTubeTvUrl(app.Url);
            }

            return IsDoorpiYouTubeTvUrl(requestedUrl);
        }
        private const string DoorpiBrowserHomeUrl = "https://www.google.com";
        private volatile bool _webKeyboardBackHeld;
        private volatile bool _webKeyboardBackSuppressUntilRelease;
        private int _webKeyboardHomeRequested;
        private static readonly HttpClient _ytHttp = new();
        // ── EasyList ──────────────────────────────────────────────────────────────
        private static readonly Lazy<Task> EasyListLoad = new(() => Task.Run(LoadEasyListAsync));
        private static volatile HashSet<string> _easyListDomains = new(StringComparer.OrdinalIgnoreCase);
        private static readonly string EasyListCachePath = Path.Combine(DoorpiPaths.DataFolder, "easylist.txt");
        private static readonly Dictionary<string, string> _loadedExtensionIdsByPath = new(StringComparer.OrdinalIgnoreCase);
        private Grid RootGrid => (Grid)this.Content;
        private Grid? _genericBrowserShell;
        private RowDefinition? _genericBrowserToolbarRow;
        private Border? _genericBrowserToolbar;
        private TextBox? _genericBrowserAddressBox;
        private Button? _genericBrowserBackButton;
        private Button? _genericBrowserForwardButton;
        private Border? _genericBrowserWidgetsPanel;
        private Popup? _genericBrowserWidgetsPopup;
        private WebView2? _genericBrowserExtensionPopupView;
        private Button? _genericBrowserDownloadsButton;
        private CoreWebView2Environment? _genericBrowserEnvironment;
        private bool _genericBrowserExtensionOutsideCloseHooked;
        private DateTime _genericBrowserIgnoreOutsideClickUntilUtc = DateTime.MinValue;
        private bool _isGenericBrowserMode;
        private volatile bool _genericBrowserCaptureWebAppUrl;
        private string _genericBrowserCaptureTarget = "webApp";
        private bool IsTrailerBrowserCaptureActive =>
            _genericBrowserCaptureWebAppUrl &&
            string.Equals(_genericBrowserCaptureTarget, "gameTrailer", StringComparison.OrdinalIgnoreCase);
        private string _activeMediaWebViewProfileName = "";
        private CoreWebView2Environment? _activeMediaWebViewEnvironment;
        private string _genericBrowserCaptureInitialClipboard = "";
        private System.Windows.Threading.DispatcherTimer? _genericBrowserCaptureClipboardTimer;
        private DateTime _genericBrowserControllerInputUntilUtc = DateTime.MinValue;
        private DateTime _genericBrowserVkbSuppressUntilUtc = DateTime.MinValue;
        private bool _genericBrowserVkbSuppressAUntilRelease;
        private int _genericBrowserVkbOpenRequestId;
        // Fonte de verdade thread-safe para o loop do controle. Consultar
        // Window.IsVisible via Dispatcher a cada frame criava uma race em PCs
        // lentos: o timeout apagava o estado, mas deixava a janela visivel.
        private volatile bool _genericBrowserNativeVkbCaptureActive;
        private volatile bool _genericBrowserNativeVkbWebInputValid;
        private long _genericBrowserNativeVkbValidationInFlight;
        private DateTime _genericBrowserNativeVkbLastValidationUtc = DateTime.MinValue;
        private DateTime _genericBrowserNativeVkbOpenedAtUtc = DateTime.MinValue;
        private volatile bool _webJsVkbVisibleValid;
        private long _webJsVkbValidationInFlight;
        private DateTime _webJsVkbLastValidationUtc = DateTime.MinValue;
        private DateTime _webJsVkbOpenedAtUtc = DateTime.MinValue;
        private long _webJsVkbCommandSequence;
        private long _webJsVkbCloseVersion;
        private volatile bool _webJsVkbOwnerInChildFrame;
        private int _mediaMouseAbortGeneration;
        private readonly object _mediaControllerLogLock = new();
        private long _lastMediaControllerForegroundRejectLogTicks;
        private long _lastMediaControllerHeartbeatLogTicks;
        private long _lastMediaControllerStateLogTicks;
        private long _lastWebAppDeactivatedUtcTicks;
        private volatile bool _mediaWebViewProcessDegraded;
        private long _lastWebViewPriorityNormalizationUtcTicks;
        private Grid? _webAppLoadingOverlay;
        private bool _webAppLoadingActive;
        private bool _webAppLoadingReleaseStarted;
        private DateTime _webAppLoadingStartedAtUtc = DateTime.MinValue;
        private Grid? _webAppCloseHoldOverlay;
        private ShapePath? _webAppCloseHoldProgressArc;
        private Popup? _webAppCloseHoldPopup;
        private FrameworkElement? _webAppCloseHoldPlacementTarget;
        private Grid? _webAppTutorialOverlay;
        private Window? _webAppTutorialWindow;
        private FrameworkElement? _webAppTutorialPlacementTarget;
        private volatile bool _webAppTutorialOpen;
        private TextBlock? _genericBrowserAddressPlaceholder;
        private GenericBrowserKeyboardTarget _genericBrowserKeyboardTarget = GenericBrowserKeyboardTarget.None;
        private readonly GenericBrowserTabState _genericBrowserActiveTab = new()
        {
            Id = 1,
            WindowId = 1,
            Url = DoorpiBrowserHomeUrl,
            PendingUrl = DoorpiBrowserHomeUrl,
            Title = "",
            FavIconUrl = ""
        };

        private enum GenericBrowserKeyboardTarget
        {
            None,
            AddressBar,
            WebInput
        }

        private enum GenericBrowserExtensionSurface
        {
            None,
            Popup,
            Options
        }

        private sealed record GenericBrowserExtensionTarget(string Url, GenericBrowserExtensionSurface Surface);

        private sealed class GenericBrowserTabState
        {
            public int Id { get; init; }
            public int WindowId { get; init; }
            public string Url { get; set; } = "";
            public string PendingUrl { get; set; } = "";
            public string Title { get; set; } = "";
            public string FavIconUrl { get; set; } = "";
            public bool IsLoading { get; set; }
        }

        private static string DefaultUserDownloadsFolder
        {
            get
            {
                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string downloads = Path.Combine(userProfile, "Downloads");
                return string.IsNullOrWhiteSpace(userProfile)
                    ? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
                    : downloads;
            }
        }

        private string UserDownloadsFolder => GetGenericBrowserDownloadFolder();

        private static string NormalizeGenericBrowserInput(string input)
        {
            string value = (input ?? "").Trim();
            if (string.IsNullOrWhiteSpace(value)) return DoorpiBrowserHomeUrl;

            if (Uri.TryCreate(value, UriKind.Absolute, out var absolute) &&
                (absolute.Scheme == Uri.UriSchemeHttp || absolute.Scheme == Uri.UriSchemeHttps))
            {
                return absolute.ToString();
            }

            bool looksLikeHost = value.Contains('.') && !value.Contains(' ');
            if (looksLikeHost &&
                Uri.TryCreate("https://" + value, UriKind.Absolute, out var hostUri))
            {
                return hostUri.ToString();
            }

            return "https://www.google.com/search?q=" + Uri.EscapeDataString(value);
        }

        private static string AvailableDownloadPath(string folder, string fileName)
        {
            Directory.CreateDirectory(folder);
            string safeName = Path.GetFileName(fileName);
            if (string.IsNullOrWhiteSpace(safeName)) safeName = "download";

            string candidate = Path.Combine(folder, safeName);
            if (!File.Exists(candidate)) return candidate;

            string stem = Path.GetFileNameWithoutExtension(safeName);
            string ext = Path.GetExtension(safeName);
            for (int i = 1; i < 1000; i++)
            {
                candidate = Path.Combine(folder, $"{stem} ({i}){ext}");
                if (!File.Exists(candidate)) return candidate;
            }

            return Path.Combine(folder, $"{stem}-{DateTime.Now:yyyyMMddHHmmss}{ext}");
        }

        private static string NormalizeExtensionPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return "";
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static void RememberLoadedExtensionId(string path, string id)
        {
            if (string.IsNullOrWhiteSpace(path) || string.IsNullOrWhiteSpace(id)) return;
            _loadedExtensionIdsByPath[NormalizeExtensionPath(path)] = id;
        }

        private static string GetLoadedExtensionId(BrowserExtensionModel ext, string manifestPath)
        {
            string installedPath = NormalizeExtensionPath(ext.InstalledPath);
            if (_loadedExtensionIdsByPath.TryGetValue(installedPath, out string? idFromRoot))
                return idFromRoot;

            string manifestFolder = NormalizeExtensionPath(Path.GetDirectoryName(manifestPath) ?? "");
            if (_loadedExtensionIdsByPath.TryGetValue(manifestFolder, out string? idFromManifest))
                return idFromManifest;

            return ext.Id;
        }

        private static ShapePath CreateBrowserIcon(string data, double size = 20)
        {
            return new ShapePath
            {
                Data = Geometry.Parse(data),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Stroke = Brushes.White,
                StrokeThickness = 1.8,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Fill = Brushes.Transparent,
                Opacity = 0.92
            };
        }

        private static ShapePath CreateBrowserFilledIcon(string data, double size = 20)
        {
            return new ShapePath
            {
                Data = Geometry.Parse(data),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Fill = Brushes.White,
                Stroke = Brushes.Transparent,
                Opacity = 0.92
            };
        }

        private static ShapePath CreateExtensionPuzzleIcon(double size = 24, Brush? fill = null)
        {
            return new ShapePath
            {
                Data = Geometry.Parse("M345.14,480H274a18,18,0,0,1-18-18V434.29a31.32,31.32,0,0,0-9.71-22.77c-7.78-7.59-19.08-11.8-30.89-11.51-21.36.5-39.4,19.3-39.4,41.06V462a18,18,0,0,1-18,18H87.62A55.62,55.62,0,0,1,32,424.38V354a18,18,0,0,1,18-18H77.71c9.16,0,18.07-3.92,25.09-11A42.06,42.06,0,0,0,115,295.08C114.7,273.89,97.26,256,76.91,256H50a18,18,0,0,1-18-18V167.62A55.62,55.62,0,0,1,87.62,112h55.24a8,8,0,0,0,8-8V97.52A65.53,65.53,0,0,1,217.54,32c35.49.62,64.36,30.38,64.36,66.33V104a8,8,0,0,0,8,8h55.24A54.86,54.86,0,0,1,400,166.86V222.1a8,8,0,0,0,8,8h5.66c36.58,0,66.34,29,66.34,64.64,0,36.61-29.39,66.4-65.52,66.4H408a8,8,0,0,0-8,8v56A54.86,54.86,0,0,1,345.14,480Z"),
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
                Fill = fill ?? Brushes.White,
                Stroke = Brushes.Transparent,
                Opacity = 0.92
            };
        }

        private static Style CreateBrowserToolbarButtonStyle()
        {
            var template = new ControlTemplate(typeof(Button));

            var chrome = new FrameworkElementFactory(typeof(Border));
            chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(10));
            chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            chrome.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            chrome.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));

            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            presenter.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
            chrome.AppendChild(presenter);

            template.VisualTree = chrome;

            var style = new Style(typeof(Button));
            style.Setters.Add(new Setter(Control.TemplateProperty, template));
            style.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(18, 255, 255, 255))));
            style.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(34, 255, 255, 255))));
            style.Setters.Add(new Setter(Control.BorderThicknessProperty, new Thickness(1)));
            style.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            style.Setters.Add(new Setter(Control.FontSizeProperty, 15.0));
            style.Setters.Add(new Setter(Control.FontWeightProperty, FontWeights.SemiBold));
            style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
            style.Setters.Add(new Setter(FrameworkElement.FocusVisualStyleProperty, null));

            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(32, 255, 255, 255))));
            hover.Setters.Add(new Setter(Control.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(58, 255, 255, 255))));
            style.Triggers.Add(hover);

            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(48, 255, 255, 255))));
            style.Triggers.Add(pressed);

            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.38));
            disabled.Setters.Add(new Setter(Control.BackgroundProperty, new SolidColorBrush(Color.FromArgb(10, 255, 255, 255))));
            style.Triggers.Add(disabled);

            return style;
        }

        private void OpenGenericBrowserKeyboard(GenericBrowserKeyboardTarget target, Rect? screenField = null, WebView2? ownerView = null)
        {
            if (target == GenericBrowserKeyboardTarget.AddressBar && _genericBrowserAddressBox == null) return;
            if (target == GenericBrowserKeyboardTarget.WebInput &&
                (!_isGenericBrowserMode || (ownerView ?? _ytWebView)?.CoreWebView2 == null))
            {
                return;
            }
            if (target == GenericBrowserKeyboardTarget.WebInput &&
                DateTime.UtcNow < _genericBrowserVkbSuppressUntilUtc)
            {
                return;
            }

            Dispatcher.Invoke(() =>
            {
                var webOwner = ownerView ?? _ytWebView;

                if (_desktopVkb == null)
                {
                    _desktopVkb = new DesktopVkbWindow();
                    _desktopVkb.SetLocalization(_vkbStrBackspace, _vkbStrEnter, _vkbStrClose,
                                                _vkbStrShift, _vkbStrSpace, _vkbStrSym, _vkbStrAbc);
                    _desktopVkb.OnKeyPressed += HandleGenericBrowserKeyboardKey;
                    _desktopVkb.OnCloseRequested += () =>
                    {
                        bool notifyWeb = _genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput;
                        CloseGenericBrowserKeyboard(notifyWeb);
                    };
                }

                if (target == GenericBrowserKeyboardTarget.AddressBar &&
                    _genericBrowserAddressBox is { IsVisible: true } box)
                {
                    screenField = new Rect(box.PointToScreen(new Point(0, 0)),
                        box.PointToScreen(new Point(box.ActualWidth, box.ActualHeight)));
                }
                if (screenField is Rect field) _desktopVkb.PositionAt(field);
                else if (GetCursorPos(out var pt)) _desktopVkb.PositionAt(new Rect(pt.X, pt.Y, 0, 0));

                // Arma a captura antes de mostrar a janela. Show() pode levar mais
                // de um frame em hardware lento; nesse intervalo nenhum input deve
                // continuar vazando para o mouse ou para a pagina.
                _genericBrowserKeyboardTarget = target;
                _vkbIsOpen = true;
                _vkbOwnerView = webOwner;
                _vkbHasFocus = true;
                _genericBrowserVkbSuppressAUntilRelease = true;
                _genericBrowserNativeVkbWebInputValid = target == GenericBrowserKeyboardTarget.WebInput;
                _genericBrowserNativeVkbLastValidationUtc = DateTime.MinValue;
                _genericBrowserNativeVkbOpenedAtUtc = target == GenericBrowserKeyboardTarget.WebInput
                    ? DateTime.UtcNow
                    : DateTime.MinValue;
                _genericBrowserNativeVkbCaptureActive = true;

                try
                {
                    if (!_desktopVkb.IsVisible)
                        _desktopVkb.Show();
                }
                catch (Exception ex)
                {
                    LogMediaControllerDiagnostic("native-vkb-show-error", extra: ex.Message);
                    ClearGenericBrowserKeyboardStateForControllerAbort();
                    return;
                }

                if (_desktopVkb?.IsVisible != true)
                {
                    ClearGenericBrowserKeyboardStateForControllerAbort();
                    return;
                }

                if (target == GenericBrowserKeyboardTarget.AddressBar && _genericBrowserAddressBox != null)
                {
                    _genericBrowserAddressBox.Focus();
                    Keyboard.Focus(_genericBrowserAddressBox);
                }
                else
                {
                    webOwner?.Focus();
                    _ = webOwner?.CoreWebView2?.ExecuteScriptAsync("try{window.focus();}catch(e){}");
                }
            });
        }

        private void CloseGenericBrowserKeyboard(bool notifyWeb)
        {
            var ownerView = _vkbOwnerView;
            LogMediaControllerDiagnostic("keyboard-close-request", extra: $"notifyWeb={notifyWeb}");
            ClearGenericBrowserKeyboardStateForControllerAbort();
            if (Dispatcher.CheckAccess())
                CloseGenericBrowserKeyboardOnUiThread(notifyWeb, ownerView);
            else
                _ = Dispatcher.BeginInvoke(() => CloseGenericBrowserKeyboardOnUiThread(notifyWeb, ownerView));
        }

        private void CloseGenericBrowserKeyboardOnUiThread(bool notifyWeb, WebView2? ownerView)
        {
            if (notifyWeb)
                _ = ownerView?.CoreWebView2?.ExecuteScriptAsync("try{window.__doorpiNativeVkbClose?.();}catch(e){}");

            _genericBrowserVkbSuppressUntilUtc = DateTime.UtcNow.AddMilliseconds(650);
            try { _desktopVkb?.Close(); } catch { }
            _desktopVkb = null;
            ClearGenericBrowserKeyboardStateForControllerAbort();
        }

        private void ClearGenericBrowserKeyboardStateForControllerAbort()
        {
            _genericBrowserNativeVkbCaptureActive = false;
            if (!_isGenericBrowserMode &&
                _vkbOwnerView != null &&
                (_vkbIsOpen || _webJsVkbVisibleValid))
            {
                SendVkbCommand("close");
            }

            _genericBrowserKeyboardTarget = GenericBrowserKeyboardTarget.None;
            _vkbIsOpen = false;
            _vkbOwnerView = null;
            _vkbHasFocus = false;
            _genericBrowserVkbSuppressAUntilRelease = false;
            _genericBrowserNativeVkbWebInputValid = false;
            _genericBrowserNativeVkbOpenedAtUtc = DateTime.MinValue;
            _webJsVkbOwnerInChildFrame = false;
            _webJsVkbVisibleValid = false;
            _webJsVkbOpenedAtUtc = DateTime.MinValue;

            // Nunca deixe uma janela nativa orfa se algum watchdog ou excecao
            // abortar seu estado. Era esse estado que tornava B inoperante.
            var nativeWindow = _desktopVkb;
            if (nativeWindow != null)
            {
                void CloseOrphanedNativeWindow()
                {
                    if (!ReferenceEquals(_desktopVkb, nativeWindow)) return;
                    try { nativeWindow.StopHold(); } catch { }
                    try { nativeWindow.Close(); } catch { }
                    if (ReferenceEquals(_desktopVkb, nativeWindow))
                        _desktopVkb = null;
                }

                if (Dispatcher.CheckAccess()) CloseOrphanedNativeWindow();
                else _ = Dispatcher.BeginInvoke(CloseOrphanedNativeWindow);
            }
        }

        private void RequestMediaMouseInputAbort()
        {
            Interlocked.Increment(ref _mediaMouseAbortGeneration);
        }

        private void ResetGenericBrowserKeyboardForNavigation()
        {
            Interlocked.Increment(ref _genericBrowserVkbOpenRequestId);
            RequestMediaMouseInputAbort();
            LogMediaControllerDiagnostic("keyboard-reset-navigation");
            ClearGenericBrowserKeyboardStateForControllerAbort();
            if (Dispatcher.CheckAccess())
                ResetGenericBrowserKeyboardForNavigationOnUiThread();
            else
                _ = Dispatcher.BeginInvoke(ResetGenericBrowserKeyboardForNavigationOnUiThread);
        }

        private void ResetGenericBrowserKeyboardForNavigationOnUiThread()
        {
            var ownerView = _vkbOwnerView ?? _ytWebView;
            try
            {
                _ = ownerView?.CoreWebView2?.ExecuteScriptAsync(
                    "try{window.__doorpiNativeVkbClose?.();window._vkbIsOpen=false;}catch(e){}");
            }
            catch { }
            _genericBrowserVkbSuppressUntilUtc = DateTime.UtcNow.AddMilliseconds(1200);
            try { _desktopVkb?.StopHold(); } catch { }
            try { _desktopVkb?.Close(); } catch { }
            _desktopVkb = null;
            _genericBrowserKeyboardTarget = GenericBrowserKeyboardTarget.None;
            _vkbIsOpen = false;
            _vkbOwnerView = null;
            _vkbHasFocus = false;
            _genericBrowserVkbSuppressAUntilRelease = false;
            _genericBrowserNativeVkbWebInputValid = false;
            _genericBrowserNativeVkbOpenedAtUtc = DateTime.MinValue;
            _genericBrowserNativeVkbCaptureActive = false;
        }

        private void OpenGenericBrowserAddressKeyboard() =>
            OpenGenericBrowserKeyboard(GenericBrowserKeyboardTarget.AddressBar);

        private void MarkGenericBrowserControllerInputIntent()
        {
            _genericBrowserControllerInputUntilUtc = DateTime.UtcNow.AddMilliseconds(520);
            var view = _popupWebView ?? _ytWebView;
            if (view == null) return;

            Task<string>? markerTask = null;
            Dispatcher.Invoke(() =>
            {
                try
                {
                    markerTask = view.CoreWebView2?.ExecuteScriptAsync(
                        "try{window.__doorpiMarkVkbControllerIntent?.();}catch(e){}");
                }
                catch { }
            });
            try { markerTask?.Wait(180); } catch { }
        }

        private bool HasRecentGenericBrowserControllerInputIntent() =>
            DateTime.UtcNow <= _genericBrowserControllerInputUntilUtc;

        private static Rect? GenericBrowserFieldToScreen(WebView2 view, double left, double top, double right, double bottom)
        {
            if (!view.IsLoaded || !double.IsFinite(left + top + right + bottom) || right <= left || bottom <= top)
                return null;

            // O navegador envia coordenadas CSS. PointToScreen aplica o DPI do monitor.
            double zoom = view.ZoomFactor;
            Point ToScreen(double x, double y) => view.PointToScreen(new Point(
                Math.Clamp(x * zoom, 0, view.ActualWidth), Math.Clamp(y * zoom, 0, view.ActualHeight)));
            return new Rect(ToScreen(left, top), ToScreen(right, bottom));
        }

        private void QueueGenericBrowserNativeVkbValidation()
        {
            if (!_isGenericBrowserMode ||
                _genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.WebInput)
            {
                return;
            }

            var now = DateTime.UtcNow;
            if (now - _genericBrowserNativeVkbLastValidationUtc < TimeSpan.FromMilliseconds(180))
                return;

            if (Interlocked.Exchange(ref _genericBrowserNativeVkbValidationInFlight, 1) == 1)
                return;

            _genericBrowserNativeVkbLastValidationUtc = now;
            var view = _vkbOwnerView ?? _ytWebView;

            _ = Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    bool valid = false;
                    if (view?.CoreWebView2 != null)
                    {
                        string raw = await view.CoreWebView2.ExecuteScriptAsync(
                            "try{!!window.__doorpiNativeVkbHasActiveInput?.()}catch(e){false}");
                        valid = raw.Contains("true", StringComparison.OrdinalIgnoreCase);
                    }

                    _genericBrowserNativeVkbWebInputValid = valid;
                    if (!valid &&
                        _genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput)
                    {
                        LogMediaControllerDiagnostic("native-vkb-validation-invalid", extra: "ExecuteScript returned false");
                        Interlocked.Increment(ref _genericBrowserVkbOpenRequestId);
                        RequestMediaMouseInputAbort();
                        ResetGenericBrowserKeyboardForNavigationOnUiThread();
                    }
                }
                catch
                {
                    _genericBrowserNativeVkbWebInputValid = false;
                    if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput)
                    {
                        LogMediaControllerDiagnostic("native-vkb-validation-error");
                        Interlocked.Increment(ref _genericBrowserVkbOpenRequestId);
                        RequestMediaMouseInputAbort();
                        ResetGenericBrowserKeyboardForNavigationOnUiThread();
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _genericBrowserNativeVkbValidationInFlight, 0);
                }
            });
        }

        private void QueueWebJsVkbValidation()
        {
            if (_isGenericBrowserMode || !_vkbIsOpen)
                return;

            // ExecuteScriptAsync evaluates the top-level document only. A JS VKB
            // owned by an embedded chat frame reports its lifecycle directly and
            // cannot be validated through the top-level window without a false close.
            if (_webJsVkbOwnerInChildFrame)
            {
                _webJsVkbVisibleValid = true;
                return;
            }

            var now = DateTime.UtcNow;
            // Open/close and navigation already push state changes. Keep this only as
            // a low-frequency recovery watchdog so it does not contend with VKB input.
            if (now - _webJsVkbLastValidationUtc < TimeSpan.FromMilliseconds(1500))
                return;

            if (Interlocked.Exchange(ref _webJsVkbValidationInFlight, 1) == 1)
                return;

            _webJsVkbLastValidationUtc = now;
            var view = _vkbOwnerView;

            _ = Dispatcher.BeginInvoke(async () =>
            {
                try
                {
                    bool valid = false;
                    if (view?.CoreWebView2 != null)
                    {
                        string raw = await view.CoreWebView2.ExecuteScriptAsync(
                            "try{!!window.__doorpiVkbIsActuallyOpen?.()}catch(e){false}");
                        valid = raw.Contains("true", StringComparison.OrdinalIgnoreCase);
                    }

                    _webJsVkbVisibleValid = valid;
                    if (!valid && !_isGenericBrowserMode && _vkbIsOpen)
                    {
                        LogMediaControllerDiagnostic("js-vkb-validation-invalid", extra: "ExecuteScript returned false");
                        RequestMediaMouseInputAbort();
                        ClearGenericBrowserKeyboardStateForControllerAbort();
                    }
                }
                catch (Exception ex)
                {
                    _webJsVkbVisibleValid = false;
                    if (!_isGenericBrowserMode && _vkbIsOpen)
                    {
                        LogMediaControllerDiagnostic("js-vkb-validation-error", extra: ex.Message);
                        RequestMediaMouseInputAbort();
                        ClearGenericBrowserKeyboardStateForControllerAbort();
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _webJsVkbValidationInFlight, 0);
                }
            });
        }

        private void HandleGenericBrowserKeyboardKey(string key)
        {
            if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput)
            {
                HandleGenericBrowserWebKeyboardKey(key);
                return;
            }

            HandleGenericBrowserAddressKeyboardKey(key);
        }

        private void HandleGenericBrowserWebKeyboardKey(string key)
        {
            Dispatcher.Invoke(() =>
            {
                var ownerView = _vkbOwnerView ?? _ytWebView;
                if (key == "CANCEL")
                {
                    CloseGenericBrowserKeyboard(true);
                    ownerView?.Focus();
                    return;
                }

                string json = System.Text.Json.JsonSerializer.Serialize(key);
                _ = ownerView?.CoreWebView2?.ExecuteScriptAsync($"try{{window.__doorpiNativeVkbKey?.({json});}}catch(e){{}}");
                if (key == "ENTER")
                {
                    CloseGenericBrowserKeyboard(false);
                    ownerView?.Focus();
                    return;
                }

                ownerView?.Focus();
            });
        }

        private void HandleGenericBrowserAddressKeyboardKey(string key)
        {
            Dispatcher.Invoke(() =>
            {
                if (_genericBrowserAddressBox == null) return;

                if (key == "CANCEL")
                {
                    CloseGenericBrowserKeyboard(false);
                    _ytWebView?.Focus();
                    return;
                }

                if (key == "ENTER")
                {
                    string target = NormalizeGenericBrowserInput(_genericBrowserAddressBox.Text);
                    _ytWebView?.CoreWebView2?.Navigate(target);
                    CloseGenericBrowserKeyboard(false);
                    _ytWebView?.Focus();
                    return;
                }

                if (key == "CURSOR_LEFT")
                {
                    if (_genericBrowserAddressBox.SelectionLength > 0)
                    {
                        _genericBrowserAddressBox.SelectionLength = 0;
                    }
                    else if (_genericBrowserAddressBox.CaretIndex > 0)
                    {
                        _genericBrowserAddressBox.CaretIndex--;
                    }
                    return;
                }

                if (key == "CURSOR_RIGHT")
                {
                    if (_genericBrowserAddressBox.SelectionLength > 0)
                    {
                        _genericBrowserAddressBox.CaretIndex += _genericBrowserAddressBox.SelectionLength;
                        _genericBrowserAddressBox.SelectionLength = 0;
                    }
                    else if (_genericBrowserAddressBox.CaretIndex < _genericBrowserAddressBox.Text.Length)
                    {
                        _genericBrowserAddressBox.CaretIndex++;
                    }
                    return;
                }

                if (key == "BKSP")
                {
                    int start = _genericBrowserAddressBox.SelectionStart;
                    if (_genericBrowserAddressBox.SelectionLength > 0)
                    {
                        _genericBrowserAddressBox.Text = _genericBrowserAddressBox.Text.Remove(start, _genericBrowserAddressBox.SelectionLength);
                        _genericBrowserAddressBox.CaretIndex = start;
                    }
                    else if (start > 0)
                    {
                        _genericBrowserAddressBox.Text = _genericBrowserAddressBox.Text.Remove(start - 1, 1);
                        _genericBrowserAddressBox.CaretIndex = start - 1;
                    }
                    return;
                }

                string text = key == "SPACE" ? " " : key;
                int caret = _genericBrowserAddressBox.SelectionStart;
                if (_genericBrowserAddressBox.SelectionLength > 0)
                {
                    _genericBrowserAddressBox.Text = _genericBrowserAddressBox.Text.Remove(caret, _genericBrowserAddressBox.SelectionLength);
                }

                _genericBrowserAddressBox.Text = _genericBrowserAddressBox.Text.Insert(caret, text);
                _genericBrowserAddressBox.CaretIndex = caret + text.Length;
            });
        }
        private void OnApplicationDeactivated(object? sender, EventArgs e)
        {
          
            Dispatcher.Invoke(() =>
            {
                CloseGenericBrowserExtensionsPopup();
                CloseGenericBrowserDownloadsPopup();
            });
        }
        private Grid BuildGenericBrowserShell(WebView2 browser, string appName, string logoImg)
        {
            bool isTrailerCapture = IsTrailerBrowserCaptureActive;
            browser.PreviewMouseDown += (_, _) =>
            {
                if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.AddressBar)
                    CloseGenericBrowserKeyboard(false);
            };

            var shell = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(4, 7, 14))
            };
            shell.PreviewMouseDown += (_, _) =>
            {
                if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.AddressBar &&
                    _genericBrowserAddressBox?.IsMouseOver != true)
                {
                    CloseGenericBrowserKeyboard(false);
                }
            };
            _genericBrowserToolbarRow = new RowDefinition { Height = new GridLength(64) };
            shell.RowDefinitions.Add(_genericBrowserToolbarRow);
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            if (isTrailerCapture)
                shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(72) });

            var toolbar = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(10, 14, 24)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(14, 10, 14, 10)
            };
            _genericBrowserToolbar = toolbar;

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            Button MakeButton(object content, string tooltip, double minWidth = 44)
            {
                return new Button
                {
                    Content = content,
                    ToolTip = tooltip,
                    MinWidth = minWidth,
                    Height = 42,
                    Margin = new Thickness(0, 0, 8, 0),
                    Padding = new Thickness(10, 0, 10, 0),
                    Style = CreateBrowserToolbarButtonStyle()
                };
            }

            _genericBrowserBackButton = MakeButton(CreateBrowserIcon("M15 6 L9 12 L15 18"), "Voltar");
            _genericBrowserBackButton.Click += (_, _) =>
            {
                if (browser.CoreWebView2?.CanGoBack == true) browser.CoreWebView2.GoBack();
            };
            Grid.SetColumn(_genericBrowserBackButton, 0);
            row.Children.Add(_genericBrowserBackButton);

            _genericBrowserForwardButton = MakeButton(CreateBrowserIcon("M9 6 L15 12 L9 18"), "Avancar");
            _genericBrowserForwardButton.Click += (_, _) =>
            {
                if (browser.CoreWebView2?.CanGoForward == true) browser.CoreWebView2.GoForward();
            };
            Grid.SetColumn(_genericBrowserForwardButton, 1);
            row.Children.Add(_genericBrowserForwardButton);

            var reloadButton = MakeButton(CreateBrowserIcon("M20 11 A8 8 0 1 1 17.7 5.4 M20 5 V11 H14"), "Recarregar");
            reloadButton.Click += (_, _) => browser.CoreWebView2?.Reload();
            Grid.SetColumn(reloadButton, 2);
            row.Children.Add(reloadButton);

            var homeButton = MakeButton(
                CreateBrowserIcon("M4 11 L12 4 L20 11 M6 10 V20 H18 V10 M10 20 V14 H14 V20"),
                isTrailerCapture ? "YouTube" : "Google");
            homeButton.Click += (_, _) => browser.CoreWebView2?.Navigate(
                isTrailerCapture ? "https://www.youtube.com/" : DoorpiBrowserHomeUrl);
            Grid.SetColumn(homeButton, 3);
            row.Children.Add(homeButton);

            _genericBrowserAddressBox = new TextBox
            {
                Height = 44,
                Margin = new Thickness(6, 0, 12, 0),
                Padding = new Thickness(16, 10, 16, 8),
                Background = new SolidColorBrush(Color.FromRgb(18, 23, 35)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                Foreground = Brushes.White,
                FontSize = 16,
                Text = DoorpiBrowserHomeUrl
            };
            _genericBrowserAddressPlaceholder = new TextBlock
            {
                Text = "pesquisar no google",
                Margin = new Thickness(22, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromArgb(118, 255, 255, 255)),
                FontSize = 16,
                IsHitTestVisible = false,
                Visibility = Visibility.Collapsed
            };
            void UpdateAddressPlaceholder()
            {
                if (_genericBrowserAddressPlaceholder != null)
                {
                    _genericBrowserAddressPlaceholder.Visibility =
                        string.IsNullOrWhiteSpace(_genericBrowserAddressBox.Text)
                            ? Visibility.Visible
                            : Visibility.Collapsed;
                }
            }
            _genericBrowserAddressBox.PreviewMouseDown += (_, e) =>
            {
                if (!_genericBrowserAddressBox.IsKeyboardFocusWithin)
                {
                    e.Handled = true;
                    _genericBrowserAddressBox.Focus();
                    _genericBrowserAddressBox.SelectAll();
                }

                if (HasRecentGenericBrowserControllerInputIntent())
                    OpenGenericBrowserAddressKeyboard();
            };
            _genericBrowserAddressBox.GotKeyboardFocus += (_, _) =>
            {
                _genericBrowserAddressBox.SelectAll();
                if (HasRecentGenericBrowserControllerInputIntent())
                    OpenGenericBrowserAddressKeyboard();
            };
            _genericBrowserAddressBox.LostKeyboardFocus += (_, _) =>
            {
                if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.AddressBar)
                    CloseGenericBrowserKeyboard(false);
            };
            _genericBrowserAddressBox.TextChanged += (_, _) => UpdateAddressPlaceholder();
            _genericBrowserAddressBox.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                e.Handled = true;
                string target = NormalizeGenericBrowserInput(_genericBrowserAddressBox.Text);
                NavigateGenericBrowserActiveTab(target, closeExtensionPopup: false);
            };
            var addressHost = new Grid();
            addressHost.Children.Add(_genericBrowserAddressBox);
            addressHost.Children.Add(_genericBrowserAddressPlaceholder);
            addressHost.Visibility = isTrailerCapture ? Visibility.Collapsed : Visibility.Visible;
            UpdateAddressPlaceholder();
            Grid.SetColumn(addressHost, 4);
            row.Children.Add(addressHost);

            if (isTrailerCapture)
            {
                var captureContext = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(12, 0, 20, 0)
                };
                captureContext.Children.Add(new TextBlock
                {
                    Text = "Selecionar trailer",
                    Foreground = Brushes.White,
                    FontSize = 17,
                    FontWeight = FontWeights.SemiBold
                });
                captureContext.Children.Add(new TextBlock
                {
                    Text = "Abra o vídeo que deseja usar",
                    Margin = new Thickness(0, 2, 0, 0),
                    Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
                    FontSize = 12
                });
                Grid.SetColumn(captureContext, 4);
                row.Children.Add(captureContext);
            }

            _genericBrowserDownloadsButton = MakeButton(
                CreateGenericBrowserDownloadsButtonContent(),
                "Downloads",
                46);
            _genericBrowserDownloadsButton.Click += (_, _) => ToggleGenericBrowserDownloadsPanel();
            _genericBrowserDownloadsButton.Visibility = isTrailerCapture ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(_genericBrowserDownloadsButton, 5);
            row.Children.Add(_genericBrowserDownloadsButton);

            var widgetsButton = MakeButton(
                CreateExtensionPuzzleIcon(25),
                "Ver extensoes instaladas",
                46);
            widgetsButton.Click += (_, _) => ToggleGenericBrowserWidgetsPanel();
            widgetsButton.Visibility = isTrailerCapture ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(widgetsButton, 6);
            row.Children.Add(widgetsButton);

            var copyButton = MakeButton(CreateBrowserIcon("M9 9 H20 V20 H9 Z M4 4 H15 V15 H4 Z"), "Copiar link", 42);
            copyButton.Margin = new Thickness(0);
            copyButton.Click += (_, _) =>
            {
                try
                {
                    string source = browser.CoreWebView2?.Source ?? "";
                    if (!string.IsNullOrWhiteSpace(source))
                    {
                        Clipboard.SetText(source);
                        if (TryCompleteGenericBrowserWebAppUrlCapture(source))
                            return;
                        ShowGenericBrowserCopyFeedback(source);
                    }
                }
                catch { }
            };
            copyButton.Visibility = isTrailerCapture ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(copyButton, 7);
            row.Children.Add(copyButton);

            toolbar.Child = row;
            Grid.SetRow(toolbar, 0);
            shell.Children.Add(toolbar);

            Grid.SetRow(browser, 1);
            shell.Children.Add(browser);

            if (isTrailerCapture)
            {
                var footer = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(10, 14, 24)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(34, 255, 255, 255)),
                    BorderThickness = new Thickness(0, 1, 0, 0),
                    Padding = new Thickness(18, 12, 18, 12)
                };
                var footerRow = new Grid();
                footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                footerRow.Children.Add(new TextBlock
                {
                    Text = "Ao abrir um vídeo, ele será selecionado automaticamente.",
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = new SolidColorBrush(Color.FromArgb(160, 255, 255, 255)),
                    FontSize = 13
                });

                var cancelButton = new Button
                {
                    Content = "Cancelar",
                    MinWidth = 132,
                    Height = 44,
                    Padding = new Thickness(22, 0, 22, 0),
                    FontSize = 14,
                    FontWeight = FontWeights.SemiBold,
                    Style = CreateBrowserToolbarButtonStyle()
                };
                cancelButton.Click += (_, _) => CloseYouTubeInline(skipStoreCompletion: true);
                Grid.SetColumn(cancelButton, 1);
                footerRow.Children.Add(cancelButton);
                footer.Child = footerRow;
                Grid.SetRow(footer, 2);
                shell.Children.Add(footer);
            }

            if (!isTrailerCapture)
            {
                _webAppLoadingOverlay = BuildWebAppLoadingOverlay(appName, logoImg);
                Grid.SetRowSpan(_webAppLoadingOverlay, 2);
                Panel.SetZIndex(_webAppLoadingOverlay, 100);
                shell.Children.Add(_webAppLoadingOverlay);
                _webAppLoadingActive = true;
                _webAppLoadingReleaseStarted = false;
                _webAppLoadingStartedAtUtc = DateTime.UtcNow;
            }
            else
            {
                _webAppLoadingOverlay = null;
                _webAppLoadingActive = false;
                _webAppLoadingReleaseStarted = false;
            }

            _genericBrowserWidgetsPanel = new Border
            {
                Width = 430,
                MaxHeight = 620,
                // Margem removida (substituída por Thickness(0))
                Margin = new Thickness(0),
                Background = new SolidColorBrush(Color.FromArgb(246, 12, 16, 28)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                // Cantos zerados para não vazar a caixa preta do Win32
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(16),
                Visibility = Visibility.Collapsed
            };
            _genericBrowserWidgetsPopup = new Popup
            {
                PlacementTarget = widgetsButton,
                Placement = PlacementMode.Bottom,
                // -318 (antigo) - 16 (margem direita removida) = -334
                HorizontalOffset = -334,
                // 10 (antigo) + 12 (margem superior removida) = 22
                VerticalOffset = 22,
                StaysOpen = true,
                AllowsTransparency = false,
                Child = _genericBrowserWidgetsPanel
            };

            _genericBrowserShell = shell;
            // COLOQUE ESTAS:
            Application.Current.Deactivated -= OnApplicationDeactivated;
            Application.Current.Deactivated += OnApplicationDeactivated;

            _genericBrowserShell = shell;
            return shell;

        }

        private void ToggleGenericBrowserWidgetsPanel()
        {
            if (_genericBrowserWidgetsPanel == null || _genericBrowserWidgetsPopup == null) return;

            if (_genericBrowserWidgetsPopup.IsOpen)
            {
                CloseGenericBrowserExtensionsPopup();
                return;
            }

            CloseGenericBrowserDownloadsPopup();
            RenderGenericBrowserExtensionList();
            _ = RefreshGenericBrowserExtensionUpdatesForPopupAsync();
            SuppressGenericBrowserOutsideCloseBriefly();
            _genericBrowserWidgetsPanel.Visibility = Visibility.Visible;
            _genericBrowserWidgetsPopup.IsOpen = true;
            HookGenericBrowserExtensionsOutsideClose();
        }

        private void SetGenericBrowserWidgetsPanelWidth(double width)
        {
            if (_genericBrowserWidgetsPanel == null) return;

            _genericBrowserWidgetsPanel.Width = width;

            if (_genericBrowserWidgetsPopup?.PlacementTarget is FrameworkElement target)
            {
                double targetWidth = target.ActualWidth > 0 ? target.ActualWidth : 46;
                // O "- 16" aqui compensa a margem que tiramos, mantendo alinhado com o ícone
                _genericBrowserWidgetsPopup.HorizontalOffset = targetWidth - width - 16;
            }
        }

        private void CloseGenericBrowserExtensionsPopup()
        {
            if (_genericBrowserWidgetsPopup != null)
                _genericBrowserWidgetsPopup.IsOpen = false;
            if (_genericBrowserWidgetsPanel != null)
                _genericBrowserWidgetsPanel.Visibility = Visibility.Collapsed;
            try
            {
                if (_genericBrowserExtensionPopupView?.CoreWebView2 != null)
                {
                    _genericBrowserExtensionPopupView.CoreWebView2.NavigationCompleted -= OnGenericBrowserExtensionPopupNavigationCompleted;
                    _genericBrowserExtensionPopupView.CoreWebView2.NewWindowRequested -= OnGenericBrowserExtensionPopupNewWindowRequested;
                    _genericBrowserExtensionPopupView.CoreWebView2.WebMessageReceived -= OnGenericBrowserExtensionPopupMessageReceived;
                }
                _genericBrowserExtensionPopupView?.Dispose();
            }
            catch { }
            _genericBrowserExtensionPopupView = null;
            DetachGenericBrowserExtensionsOutsideClose();
        }

        private bool HandleGenericBrowserExtensionsBack()
        {
            if (_genericBrowserWidgetsPopup?.IsOpen != true) return false;
            if (_genericBrowserExtensionPopupView != null)
            {
                RenderGenericBrowserExtensionList();
                return true;
            }

            CloseGenericBrowserExtensionsPopup();
            return true;
        }

        private void HookGenericBrowserExtensionsOutsideClose()
        {
            if (_genericBrowserExtensionOutsideCloseHooked) return;
            PreviewMouseDown += OnGenericBrowserExtensionsOutsideMouseDown;
            _genericBrowserExtensionOutsideCloseHooked = true;
        }

        private void DetachGenericBrowserExtensionsOutsideClose()
        {
            if (!_genericBrowserExtensionOutsideCloseHooked) return;
            PreviewMouseDown -= OnGenericBrowserExtensionsOutsideMouseDown;
            _genericBrowserExtensionOutsideCloseHooked = false;
        }

        private void SuppressGenericBrowserOutsideCloseBriefly(int milliseconds = 260)
        {
            _genericBrowserIgnoreOutsideClickUntilUtc = DateTime.UtcNow.AddMilliseconds(milliseconds);
        }

        private bool IsPointerInsideGenericBrowserWidgetsPanel()
        {
            if (_genericBrowserWidgetsPopup?.IsOpen != true || _genericBrowserWidgetsPanel == null)
                return false;

            try
            {
                var topLeft = _genericBrowserWidgetsPanel.PointToScreen(new Point(0, 0));
                double width = _genericBrowserWidgetsPanel.ActualWidth;
                double height = _genericBrowserWidgetsPanel.ActualHeight;
                if (width <= 0 || height <= 0) return false;
                if (!GetCursorPos(out var cursor)) return false;

                return cursor.X >= topLeft.X &&
                       cursor.X <= topLeft.X + width &&
                       cursor.Y >= topLeft.Y &&
                       cursor.Y <= topLeft.Y + height;
            }
            catch
            {
                return false;
            }
        }

        private void OnGenericBrowserExtensionsOutsideMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (DateTime.UtcNow < _genericBrowserIgnoreOutsideClickUntilUtc)
                return;

            if (IsPointerInsideGenericBrowserWidgetsPanel())
                return;

            if (_genericBrowserWidgetsPopup?.PlacementTarget is DependencyObject target &&
                e.OriginalSource is DependencyObject source &&
                IsVisualDescendantOf(source, target))
            {
                return;
            }

            if (_genericBrowserWidgetsPopup?.IsOpen == true)
                CloseGenericBrowserExtensionsPopup();
        }

        private void OnGenericBrowserMainWebViewGotFocus(object sender, RoutedEventArgs e)
        {
            if (_genericBrowserWidgetsPopup?.IsOpen == true)
                CloseGenericBrowserExtensionsPopup();
        }

        private static bool IsVisualDescendantOf(DependencyObject child, DependencyObject parent)
        {
            DependencyObject? current = child;
            while (current != null)
            {
                if (ReferenceEquals(current, parent)) return true;
                try
                {
                    current = VisualTreeHelper.GetParent(current) ?? LogicalTreeHelper.GetParent(current);
                }
                catch
                {
                    current = LogicalTreeHelper.GetParent(current);
                }
            }
            return false;
        }

        private async Task RefreshGenericBrowserExtensionUpdatesForPopupAsync()
        {
            try
            {
                await Task.Run(CheckAndSendExtensionUpdatesAsync);
                await Dispatcher.InvokeAsync(() =>
                {
                    if (_genericBrowserWidgetsPopup?.IsOpen == true &&
                        _genericBrowserWidgetsPanel != null &&
                        _genericBrowserExtensionPopupView == null)
                    {
                        RenderGenericBrowserExtensionList();
                    }
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DoorpiBrowser] Falha ao atualizar estado de extensões: " + ex.Message);
            }
        }

        private void RenderGenericBrowserExtensionList()
        {
            if (_genericBrowserWidgetsPanel == null) return;
            try
            {
                if (_genericBrowserExtensionPopupView?.CoreWebView2 != null)
                {
                    _genericBrowserExtensionPopupView.CoreWebView2.NavigationCompleted -= OnGenericBrowserExtensionPopupNavigationCompleted;
                    _genericBrowserExtensionPopupView.CoreWebView2.NewWindowRequested -= OnGenericBrowserExtensionPopupNewWindowRequested;
                    _genericBrowserExtensionPopupView.CoreWebView2.WebMessageReceived -= OnGenericBrowserExtensionPopupMessageReceived;
                }
                _genericBrowserExtensionPopupView?.Dispose();
            }
            catch { }
            _genericBrowserExtensionPopupView = null;

            _genericBrowserWidgetsPanel.Height = double.NaN;
            _genericBrowserWidgetsPanel.MaxHeight = 620;
            SetGenericBrowserWidgetsPanelWidth(430);
            _genericBrowserWidgetsPanel.Background = new SolidColorBrush(Color.FromArgb(246, 12, 16, 28));
            _genericBrowserWidgetsPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255));
            _genericBrowserWidgetsPanel.Padding = new Thickness(16);

            var root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.Children.Add(BuildGenericBrowserExtensionHeader("Extensões", "Plugins carregados neste navegador."));

            var stack = new StackPanel { Orientation = Orientation.Vertical };

            var extensions = LoadBrowserExtensions();
            if (extensions.Count == 0)
            {
                stack.Children.Add(new TextBlock
                {
                    Text = "Nenhuma extensão instalada ainda.",
                    Foreground = new SolidColorBrush(Color.FromArgb(166, 255, 255, 255)),
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap
                });
            }
            else
            {
                foreach (var ext in extensions.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase))
                    stack.Children.Add(BuildGenericBrowserExtensionItem(ext));
            }

            var scroll = new ScrollViewer
            {
                Content = stack,
                MaxHeight = 430,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto
            };
            Grid.SetRow(scroll, 1);
            root.Children.Add(scroll);

            _genericBrowserWidgetsPanel.Child = root;
        }

        private FrameworkElement BuildGenericBrowserExtensionHeader(string title, string subtitle)
        {
            var header = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(0, 0, 0, 14)
            };
            header.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = Brushes.White,
                FontSize = 20,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            header.Children.Add(new TextBlock
            {
                Text = subtitle,
                Foreground = new SolidColorBrush(Color.FromArgb(132, 255, 255, 255)),
                FontSize = 12.5,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            return header;
        }

        private FrameworkElement BuildGenericBrowserExtensionItem(BrowserExtensionModel ext)
        {
            string name = string.IsNullOrWhiteSpace(ext.Name) ? ext.Id : ext.Name;
            string version = GetExtensionVersion(ext);
            var target = ResolveExtensionFrontendTarget(ext);
            bool hasPanel = !string.IsNullOrWhiteSpace(target.Url);
            bool hasUpdate = _latestUpdatesCache.TryGetValue(ext.Id, out string? updateVersion) &&
                             !string.IsNullOrWhiteSpace(updateVersion);

            var item = new Border
            {
                Margin = new Thickness(0, 0, 0, 9),
                Padding = new Thickness(12),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)),
                BorderBrush = hasUpdate
                    ? new SolidColorBrush(Color.FromArgb(70, 255, 190, 90))
                    : new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Cursor = hasPanel ? Cursors.Hand : Cursors.Arrow,
                ToolTip = hasPanel
                    ? (target.Surface == GenericBrowserExtensionSurface.Popup ? "Abrir popup da extensão" : "Abrir opções da extensão")
                    : "Esta extensão não informou painel ou opções."
            };

            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var icon = BuildGenericBrowserExtensionIcon(ext, 42);
            icon.Margin = new Thickness(0, 0, 12, 0);
            Grid.SetColumn(icon, 0);
            row.Children.Add(icon);

            var text = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock
            {
                Text = name,
                Foreground = Brushes.White,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            string meta = string.IsNullOrWhiteSpace(version) ? "Versão desconhecida" : $"v{version}";
            if (!hasPanel) meta += " - sem painel";
            text.Children.Add(new TextBlock
            {
                Text = meta,
                Foreground = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
                FontSize = 12,
                Margin = new Thickness(0, 2, 0, 0),
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            if (hasUpdate)
            {
                text.Children.Add(new TextBlock
                {
                    Text = $"Atualização disponível: v{updateVersion}",
                    Foreground = new SolidColorBrush(Color.FromRgb(255, 198, 92)),
                    FontSize = 12,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 4, 0, 0),
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
            }
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            var chevron = new TextBlock
            {
                Text = hasPanel ? "›" : "",
                Foreground = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)),
                FontSize = 24,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0)
            };
            Grid.SetColumn(chevron, 2);
            row.Children.Add(chevron);

            item.Child = row;
            if (hasPanel)
                item.MouseLeftButtonUp += (_, _) => OpenGenericBrowserExtensionTarget(ext, target);

            return item;
        }

        private FrameworkElement BuildGenericBrowserExtensionIcon(BrowserExtensionModel ext, double size)
        {
            string iconPath = ResolveExtensionIconPath(ext);
            if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
            {
                try
                {
                    return new Border
                    {
                        Width = size,
                        Height = size,
                        CornerRadius = new CornerRadius(10),
                        Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255)),
                        Child = new Image
                        {
                            Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(iconPath, UriKind.Absolute)),
                            Stretch = Stretch.Uniform,
                            Margin = new Thickness(5)
                        }
                    };
                }
                catch { }
            }

            return new Border
            {
                Width = size,
                Height = size,
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(36, 255, 255, 255)),
                Child = CreateExtensionPuzzleIcon(size * 0.58, new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)))
            };
        }

        private void OpenGenericBrowserExtensionTarget(BrowserExtensionModel ext, GenericBrowserExtensionTarget target)
        {
            if (string.IsNullOrWhiteSpace(target.Url)) return;

            if (target.Surface == GenericBrowserExtensionSurface.Popup)
            {
                OpenGenericBrowserExtensionPopupCompact(target.Url);
                return;
            }

            NavigateGenericBrowserActiveTab(target.Url, closeExtensionPopup: true);
        }

        private void UpdateGenericBrowserActiveTab(string? url = null, string? pendingUrl = null, string? title = null, bool? isLoading = null)
        {
            if (!_isGenericBrowserMode) return;

            if (!string.IsNullOrWhiteSpace(url))
                _genericBrowserActiveTab.Url = url;

            if (pendingUrl != null)
                _genericBrowserActiveTab.PendingUrl = pendingUrl;
            else if (!string.IsNullOrWhiteSpace(url))
                _genericBrowserActiveTab.PendingUrl = url;

            if (title != null)
                _genericBrowserActiveTab.Title = title;

            if (isLoading.HasValue)
                _genericBrowserActiveTab.IsLoading = isLoading.Value;
        }

        private void RefreshGenericBrowserActiveTabFromWebView()
        {
            if (!_isGenericBrowserMode || _ytWebView?.CoreWebView2 == null) return;

            UpdateGenericBrowserActiveTab(
                _ytWebView.CoreWebView2.Source ?? _genericBrowserActiveTab.Url,
                title: _ytWebView.CoreWebView2.DocumentTitle ?? _genericBrowserActiveTab.Title);
        }

        private string BuildGenericBrowserActiveTabJson()
        {
            RefreshGenericBrowserActiveTabFromWebView();

            var tab = new
            {
                id = _genericBrowserActiveTab.Id,
                index = 0,
                windowId = _genericBrowserActiveTab.WindowId,
                active = true,
                highlighted = true,
                selected = true,
                currentWindow = true,
                status = _genericBrowserActiveTab.IsLoading ? "loading" : "complete",
                url = _genericBrowserActiveTab.Url,
                pendingUrl = string.IsNullOrWhiteSpace(_genericBrowserActiveTab.PendingUrl)
                    ? _genericBrowserActiveTab.Url
                    : _genericBrowserActiveTab.PendingUrl,
                title = _genericBrowserActiveTab.Title,
                favIconUrl = _genericBrowserActiveTab.FavIconUrl,
                incognito = false,
                pinned = false,
                audible = false,
                discarded = false,
                autoDiscardable = true,
                mutedInfo = new { muted = false }
            };

            return System.Text.Json.JsonSerializer.Serialize(tab);
        }

        private void NavigateGenericBrowserActiveTab(string uri, bool closeExtensionPopup)
        {
            if (string.IsNullOrWhiteSpace(uri) || _ytWebView?.CoreWebView2 == null) return;

            Dispatcher.Invoke(() =>
            {
                try
                {
                    UpdateGenericBrowserActiveTab(pendingUrl: uri, isLoading: true);
                    _ytWebView.CoreWebView2.Navigate(uri);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[DoorpiBrowser] Falha ao navegar aba ativa: " + ex.Message);
                }

                if (closeExtensionPopup)
                    CloseGenericBrowserExtensionsPopup();

                _ytWebView.Focus();
            });
        }

        private void ReloadGenericBrowserActiveTab()
        {
            Dispatcher.Invoke(() =>
            {
                try { _ytWebView?.CoreWebView2?.Reload(); }
                catch (Exception ex) { Debug.WriteLine("[DoorpiBrowser] Falha ao recarregar aba ativa: " + ex.Message); }
            });
        }

        private static bool IsBrowserNavigableUri(string uri)
        {
            if (string.IsNullOrWhiteSpace(uri)) return false;
            if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed)) return false;
            return parsed.Scheme == Uri.UriSchemeHttp ||
                   parsed.Scheme == Uri.UriSchemeHttps ||
                   parsed.Scheme == "chrome-extension";
        }

        private async void OpenGenericBrowserExtensionPopupCompact(string popupUrl)
        {
            if (_genericBrowserWidgetsPanel == null || _ytWebView?.CoreWebView2 == null) return;

            SuppressGenericBrowserOutsideCloseBriefly(420);
            try { _genericBrowserExtensionPopupView?.Dispose(); } catch { }
            _genericBrowserExtensionPopupView = null;

            SetGenericBrowserWidgetsPanelWidth(360);
            _genericBrowserWidgetsPanel.Height = double.NaN;
            _genericBrowserWidgetsPanel.MaxHeight = SystemParameters.WorkArea.Height * 0.82;
            _genericBrowserWidgetsPanel.Background = Brushes.White;
            _genericBrowserWidgetsPanel.BorderBrush = new SolidColorBrush(Color.FromArgb(58, 255, 255, 255));
            _genericBrowserWidgetsPanel.Padding = new Thickness(0);

            var popupView = new WebView2
            {
                MinWidth = 240,
                MinHeight = 220,
                MaxWidth = SystemParameters.WorkArea.Width * 0.52,
                MaxHeight = SystemParameters.WorkArea.Height * 0.82,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            try { popupView.DefaultBackgroundColor = System.Drawing.Color.White; } catch { }
            _genericBrowserExtensionPopupView = popupView;
            _genericBrowserWidgetsPanel.Child = popupView;

            try
            {
                if (_genericBrowserEnvironment == null || string.IsNullOrWhiteSpace(_activeMediaWebViewProfileName))
                    throw new InvalidOperationException("O perfil ativo do Doorpi Browser não está disponível.");
                var permissionContext = CloneWebPermissionContext(_ytWebView?.CoreWebView2, _webAppWindow ?? this);
                await EnsureWebViewWithProfileAsync(
                    popupView,
                    _genericBrowserEnvironment,
                    _activeMediaWebViewProfileName);

                await ConfigureWebPermissionsAsync(popupView.CoreWebView2,
                    permissionContext);

                ApplyProductionWebViewSettings(popupView.CoreWebView2, allowDefaultContextMenus: true);
                popupView.CoreWebView2.NavigationCompleted += OnGenericBrowserExtensionPopupNavigationCompleted;
                popupView.CoreWebView2.NewWindowRequested += OnGenericBrowserExtensionPopupNewWindowRequested;
                popupView.CoreWebView2.WebMessageReceived += OnGenericBrowserExtensionPopupMessageReceived;
                await InjectGenericBrowserExtensionPopupBridgeAsync(popupView.CoreWebView2, BuildGenericBrowserActiveTabJson());
                popupView.CoreWebView2.Navigate(popupUrl);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DoorpiBrowser] Falha ao abrir popup da extensão: " + ex.Message);
            }
        }

        private void OnGenericBrowserExtensionPopupNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            string uri = e.Uri ?? "";
            if (string.IsNullOrWhiteSpace(uri)) return;

            OpenGenericBrowserExtensionPopupUrlInMainBrowser(uri, closeExtensionPopup: true);
        }

        private async void OnGenericBrowserExtensionPopupNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (sender is not CoreWebView2 core) return;

            const string script = @"
(function() {
    if (window.__doorpiExtensionPopupSizer) return;
    window.__doorpiExtensionPopupSizer = true;

    function measure() {
        const doc = document.documentElement;
        const body = document.body;
        let contentRight = 0;
        let contentBottom = 0;
        try {
            const nodes = Array.from(document.body?.querySelectorAll('*') || []);
            for (const node of nodes) {
                const style = getComputedStyle(node);
                if (style.display === 'none' || style.visibility === 'hidden') continue;
                const rect = node.getBoundingClientRect();
                if (rect.width <= 0 || rect.height <= 0) continue;
                contentRight = Math.max(contentRight, rect.right);
                contentBottom = Math.max(contentBottom, rect.bottom);
            }
        } catch (_) {}
        const width = Math.ceil(Math.max(
            Math.min(
                Math.max(doc?.scrollWidth || 0, body?.scrollWidth || 0),
                contentRight > 0 ? contentRight : Number.MAX_SAFE_INTEGER
            ),
            contentRight || 0,
            240
        ));
        const height = Math.ceil(Math.max(
            Math.min(
                Math.max(doc?.scrollHeight || 0, body?.scrollHeight || 0),
                contentBottom > 0 ? contentBottom : Number.MAX_SAFE_INTEGER
            ),
            contentBottom || 0,
            220
        ));
        try {
            window.chrome.webview.postMessage('extension_popup_size:' + JSON.stringify({ width, height }));
        } catch (_) {}
    }

    let resizeTimer = 0;
    function scheduleMeasure() {
        clearTimeout(resizeTimer);
        resizeTimer = setTimeout(measure, 35);
    }

    try { new ResizeObserver(scheduleMeasure).observe(document.documentElement); } catch (_) {}
    try { if (document.body) new ResizeObserver(scheduleMeasure).observe(document.body); } catch (_) {}
    window.addEventListener('load', scheduleMeasure, { once: true });
    requestAnimationFrame(measure);
    setTimeout(measure, 120);
    setTimeout(measure, 420);
})();";

            try { await core.ExecuteScriptAsync(script); }
            catch (Exception ex) { Debug.WriteLine("[DoorpiBrowser] Falha ao medir popup da extensão: " + ex.Message); }
        }

        private void OnGenericBrowserExtensionPopupMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg = e.TryGetWebMessageAsString() ?? "";
            if (msg.StartsWith("extension_popup_size:", StringComparison.Ordinal))
            {
                ApplyGenericBrowserExtensionPopupSize(msg["extension_popup_size:".Length..]);
                return;
            }

            if (msg.StartsWith("extension_popup_reload", StringComparison.Ordinal))
            {
                ReloadGenericBrowserActiveTab();
                return;
            }

            if (!msg.StartsWith("extension_popup_open:", StringComparison.Ordinal)) return;

            string uri = "";
            try { uri = Uri.UnescapeDataString(msg["extension_popup_open:".Length..]); }
            catch { uri = msg["extension_popup_open:".Length..]; }

            if (!string.IsNullOrWhiteSpace(uri))
                OpenGenericBrowserExtensionPopupUrlInMainBrowser(uri, closeExtensionPopup: true);
        }

        private void ApplyGenericBrowserExtensionPopupSize(string payload)
        {
            try
            {
                var node = JsonNode.Parse(payload);
                double requestedWidth = node?["width"]?.GetValue<double>() ?? 360;
                double requestedHeight = node?["height"]?.GetValue<double>() ?? 360;

                double maxWidth = Math.Max(280, SystemParameters.WorkArea.Width * 0.52);
                double maxHeight = Math.Max(320, SystemParameters.WorkArea.Height * 0.82);
                double width = Math.Clamp(requestedWidth, 240, maxWidth);
                double height = Math.Clamp(requestedHeight, 220, maxHeight);

                Dispatcher.Invoke(() =>
                {
                    if (_genericBrowserWidgetsPanel == null || _genericBrowserExtensionPopupView == null)
                        return;

                    SetGenericBrowserWidgetsPanelWidth(width);
                    _genericBrowserWidgetsPanel.MaxHeight = maxHeight;
                    _genericBrowserExtensionPopupView.Width = width;
                    _genericBrowserExtensionPopupView.Height = height;
                    _genericBrowserExtensionPopupView.MaxWidth = maxWidth;
                    _genericBrowserExtensionPopupView.MaxHeight = maxHeight;
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DoorpiBrowser] Tamanho inválido do popup da extensão: " + ex.Message);
            }
        }

        private void OpenGenericBrowserExtensionPopupUrlInMainBrowser(string uri, bool closeExtensionPopup)
        {
            if (!IsBrowserNavigableUri(uri)) return;
            NavigateGenericBrowserActiveTab(uri, closeExtensionPopup);
        }

        private static async Task InjectGenericBrowserExtensionPopupBridgeAsync(CoreWebView2 core, string activeTabJson)
        {
            string script = @"
(function() {
    if (window.__doorpiExtensionPopupBridge) return;
    window.__doorpiExtensionPopupBridge = true;
    const __doorpiActiveTab = " + activeTabJson + @";
    const __doorpiWindow = {
        id: 1,
        focused: true,
        incognito: false,
        type: 'normal',
        state: 'normal',
        alwaysOnTop: false,
        tabs: [__doorpiActiveTab]
    };

    function asyncResult(value, callback) {
        if (typeof callback === 'function') {
            setTimeout(() => callback(value), 0);
            return;
        }
        return Promise.resolve(value);
    }

    function asyncVoid(callback) {
        if (typeof callback === 'function') {
            setTimeout(() => callback(), 0);
            return;
        }
        return Promise.resolve();
    }

    function clone(value) {
        try { return JSON.parse(JSON.stringify(value)); }
        catch (_) { return value; }
    }

    function activeTab(url) {
        const tab = clone(__doorpiActiveTab);
        if (url) {
            tab.url = url;
            tab.pendingUrl = url;
        }
        return tab;
    }

    function absoluteUrl(url) {
        if (!url) return '';
        try { return new URL(String(url), location.href).href; }
        catch (_) { return String(url || ''); }
    }

    function openInMain(url) {
        const target = absoluteUrl(url);
        if (!target) return false;
        try { window.chrome.webview.postMessage('extension_popup_open:' + encodeURIComponent(target)); } catch (_) {}
        return true;
    }

    function reloadMain() {
        try { window.chrome.webview.postMessage('extension_popup_reload'); } catch (_) {}
    }

    const nativeOpen = window.open;
    window.open = function(url) {
        if (openInMain(url)) return null;
        return nativeOpen ? nativeOpen.apply(window, arguments) : null;
    };

    function patchChromeApi() {
        try {
            if (window.chrome && chrome.tabs && !chrome.tabs.__doorpiPatched) {
                const nativeCreate = chrome.tabs.create?.bind(chrome.tabs);
                const nativeUpdate = chrome.tabs.update?.bind(chrome.tabs);
                const nativeQuery = chrome.tabs.query?.bind(chrome.tabs);
                const nativeGet = chrome.tabs.get?.bind(chrome.tabs);
                chrome.tabs.query = function(queryInfo, callback) {
                    queryInfo = queryInfo || {};
                    const wantsDoorpiTab = queryInfo.active === true ||
                        queryInfo.currentWindow === true ||
                        queryInfo.windowId === 1 ||
                        Object.keys(queryInfo).length === 0;
                    if (wantsDoorpiTab) {
                        return asyncResult([activeTab()], callback);
                    }
                    return nativeQuery ? nativeQuery.apply(chrome.tabs, arguments) : asyncResult([], callback);
                };
                chrome.tabs.get = function(tabId, callback) {
                    if (tabId === 1 || tabId === undefined || tabId === null)
                        return asyncResult(activeTab(), callback);
                    return nativeGet ? nativeGet.apply(chrome.tabs, arguments) : asyncResult(undefined, callback);
                };
                chrome.tabs.getCurrent = function(callback) {
                    return asyncResult(activeTab(), callback);
                };
                chrome.tabs.create = function(props, callback) {
                    const url = typeof props === 'string' ? props : props && props.url;
                    if (openInMain(url)) {
                        return asyncResult(activeTab(absoluteUrl(url)), callback);
                    }
                    return nativeCreate ? nativeCreate.apply(chrome.tabs, arguments) : undefined;
                };
                chrome.tabs.update = function(tabId, props, callback) {
                    if (typeof tabId === 'object') { callback = props; props = tabId; }
                    const url = props && props.url;
                    if (openInMain(url)) {
                        return asyncResult(activeTab(absoluteUrl(url)), callback);
                    }
                    if (props && (props.active || props.highlighted || props.selected))
                        return asyncResult(activeTab(), callback);
                    return nativeUpdate ? nativeUpdate.apply(chrome.tabs, arguments) : asyncResult(activeTab(), callback);
                };
                chrome.tabs.reload = function(tabId, reloadProperties, callback) {
                    if (typeof tabId === 'function') { callback = tabId; }
                    else if (typeof reloadProperties === 'function') { callback = reloadProperties; }
                    reloadMain();
                    return asyncVoid(callback);
                };
                chrome.tabs.__doorpiPatched = true;
            }

            if (window.chrome && chrome.windows && !chrome.windows.__doorpiPatched) {
                const nativeGet = chrome.windows.get?.bind(chrome.windows);
                const nativeGetCurrent = chrome.windows.getCurrent?.bind(chrome.windows);
                const nativeGetAll = chrome.windows.getAll?.bind(chrome.windows);
                chrome.windows.get = function(windowId, getInfo, callback) {
                    if (typeof getInfo === 'function') { callback = getInfo; getInfo = {}; }
                    if (windowId === 1 || windowId === undefined || windowId === null)
                        return asyncResult(clone(__doorpiWindow), callback);
                    return nativeGet ? nativeGet.apply(chrome.windows, arguments) : asyncResult(undefined, callback);
                };
                chrome.windows.getCurrent = function(getInfo, callback) {
                    if (typeof getInfo === 'function') { callback = getInfo; }
                    return asyncResult(clone(__doorpiWindow), callback);
                };
                chrome.windows.getAll = function(getInfo, callback) {
                    if (typeof getInfo === 'function') { callback = getInfo; }
                    return asyncResult([clone(__doorpiWindow)], callback);
                };
                chrome.windows.__doorpiPatched = true;
            }

            if (window.chrome && chrome.runtime && !chrome.runtime.__doorpiPatched) {
                const nativeOpenOptions = chrome.runtime.openOptionsPage?.bind(chrome.runtime);
                chrome.runtime.openOptionsPage = function(callback) {
                    let optionsUrl = '';
                    try {
                        const manifest = chrome.runtime.getManifest && chrome.runtime.getManifest();
                        const page = manifest?.options_ui?.page || manifest?.options_page || '';
                        if (page && chrome.runtime.getURL) optionsUrl = chrome.runtime.getURL(page);
                    } catch (_) {}
                    if (openInMain(optionsUrl)) {
                        try { callback && callback(); } catch (_) {}
                        return;
                    }
                    return nativeOpenOptions ? nativeOpenOptions.apply(chrome.runtime, arguments) : undefined;
                };
                chrome.runtime.__doorpiPatched = true;
            }
        } catch (_) {}
    }

    patchChromeApi();
    setTimeout(patchChromeApi, 50);
    setTimeout(patchChromeApi, 250);

    document.addEventListener('click', function(event) {
        const path = event.composedPath ? event.composedPath() : [];
        const anchor = path.find(el => el && el.tagName === 'A' && el.href) || event.target?.closest?.('a[href]');
        if (!anchor) return;
        const href = anchor.href || anchor.getAttribute('href');
        if (!href) return;
        if (anchor.target && anchor.target !== '_self') {
            event.preventDefault();
            event.stopPropagation();
            openInMain(href);
        }
    }, true);
})();";
            await core.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private async void OpenGenericBrowserExtensionPopup(BrowserExtensionModel ext, string popupUrl)
        {
            if (_genericBrowserWidgetsPanel == null || _ytWebView?.CoreWebView2 == null) return;

            string name = string.IsNullOrWhiteSpace(ext.Name) ? ext.Id : ext.Name;
            string version = GetExtensionVersion(ext);
            bool hasUpdate = _latestUpdatesCache.TryGetValue(ext.Id, out string? updateVersion) &&
                             !string.IsNullOrWhiteSpace(updateVersion);

            var root = new Grid();
            try { _genericBrowserExtensionPopupView?.Dispose(); } catch { }
            _genericBrowserExtensionPopupView = null;
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new Border
            {
                Margin = new Thickness(0, 0, 0, 12),
                Padding = new Thickness(0, 0, 0, 12),
                BorderBrush = new SolidColorBrush(Color.FromArgb(28, 255, 255, 255)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            var headerGrid = new Grid();
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var back = new Button
            {
                Content = CreateExtensionPuzzleIcon(22),
                ToolTip = "Voltar para extensões",
                Width = 42,
                Height = 38,
                Padding = new Thickness(0),
                Margin = new Thickness(0, 0, 12, 0),
                Style = CreateBrowserToolbarButtonStyle(),
                Cursor = Cursors.Hand
            };
            back.Click += (_, _) => RenderGenericBrowserExtensionList();
            Grid.SetColumn(back, 0);
            headerGrid.Children.Add(back);

            var icon = BuildGenericBrowserExtensionIcon(ext, 42);
            icon.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(icon, 1);
            headerGrid.Children.Add(icon);

            var title = new StackPanel { Orientation = Orientation.Vertical, VerticalAlignment = VerticalAlignment.Center };
            title.Children.Add(new TextBlock
            {
                Text = name,
                Foreground = Brushes.White,
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            title.Children.Add(new TextBlock
            {
                Text = hasUpdate
                    ? $"v{version} - atualização disponível: v{updateVersion}"
                    : (string.IsNullOrWhiteSpace(version) ? "Versão desconhecida" : $"v{version}"),
                Foreground = hasUpdate
                    ? new SolidColorBrush(Color.FromRgb(255, 198, 92))
                    : new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
                FontSize = 12,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            Grid.SetColumn(title, 2);
            headerGrid.Children.Add(title);
            header.Child = headerGrid;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var popupView = new WebView2
            {
                Height = 360,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch
            };
            try { popupView.DefaultBackgroundColor = System.Drawing.Color.White; } catch { }
            _genericBrowserExtensionPopupView = popupView;
            Grid.SetRow(popupView, 1);
            root.Children.Add(popupView);
            _genericBrowserWidgetsPanel.Child = root;

            try
            {
                if (_genericBrowserEnvironment == null || string.IsNullOrWhiteSpace(_activeMediaWebViewProfileName))
                    throw new InvalidOperationException("O perfil ativo do Doorpi Browser não está disponível.");
                var permissionContext = CloneWebPermissionContext(_ytWebView?.CoreWebView2, _webAppWindow ?? this);
                await EnsureWebViewWithProfileAsync(
                    popupView,
                    _genericBrowserEnvironment,
                    _activeMediaWebViewProfileName);

                await ConfigureWebPermissionsAsync(popupView.CoreWebView2,
                    permissionContext);

                ApplyProductionWebViewSettings(popupView.CoreWebView2, allowDefaultContextMenus: true);
                popupView.CoreWebView2.Navigate(popupUrl);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[DoorpiBrowser] Falha ao abrir painel da extensão: " + ex.Message);
            }
        }

        private static string ResolveExtensionManifestPath(BrowserExtensionModel ext)
        {
            try
            {
                string manifestPath = Path.Combine(ext.InstalledPath, "manifest.json");
                if (File.Exists(manifestPath)) return manifestPath;

                var versionFolder = Directory.GetDirectories(ext.InstalledPath)
                    .FirstOrDefault(d => File.Exists(Path.Combine(d, "manifest.json")));
                return versionFolder == null ? "" : Path.Combine(versionFolder, "manifest.json");
            }
            catch
            {
                return "";
            }
        }

        private static string ResolveExtensionIconPath(BrowserExtensionModel ext)
        {
            try
            {
                string manifestPath = ResolveExtensionManifestPath(ext);
                if (string.IsNullOrWhiteSpace(manifestPath) || !File.Exists(manifestPath)) return "";

                var manifest = JsonNode.Parse(File.ReadAllText(manifestPath));
                var iconNode =
                    manifest?["action"]?["default_icon"] ??
                    manifest?["browser_action"]?["default_icon"] ??
                    manifest?["icons"];
                string icon = PickBestExtensionIcon(iconNode);

                if (string.IsNullOrWhiteSpace(icon))
                    icon = PickBestExtensionIcon(manifest?["icons"]);

                icon = icon.Trim().TrimStart('/');
                if (string.IsNullOrWhiteSpace(icon) || icon.StartsWith("__MSG_", StringComparison.OrdinalIgnoreCase))
                    return "";

                string path = Path.Combine(Path.GetDirectoryName(manifestPath) ?? ext.InstalledPath, icon.Replace('/', Path.DirectorySeparatorChar));
                return File.Exists(path) ? path : "";
            }
            catch
            {
                return "";
            }
        }

        private static string PickBestExtensionIcon(JsonNode? node)
        {
            if (node == null) return "";
            if (node is JsonValue value) return value.ToString();
            if (node is not JsonObject obj) return "";

            return obj
                .Select(kvp =>
                {
                    int size = int.TryParse(kvp.Key, out int parsed) ? parsed : 0;
                    return new { Size = size, Path = kvp.Value?.ToString() ?? "" };
                })
                .Where(item => !string.IsNullOrWhiteSpace(item.Path))
                .OrderByDescending(item => item.Size)
                .FirstOrDefault()?.Path ?? "";
        }

        private static GenericBrowserExtensionTarget ResolveExtensionFrontendTarget(BrowserExtensionModel ext)
        {
            try
            {
                string manifestPath = ResolveExtensionManifestPath(ext);

                if (!File.Exists(manifestPath))
                    return new GenericBrowserExtensionTarget("", GenericBrowserExtensionSurface.None);

                var manifest = JsonNode.Parse(File.ReadAllText(manifestPath));
                string popupPage =
                    manifest?["action"]?["default_popup"]?.ToString() ??
                    manifest?["browser_action"]?["default_popup"]?.ToString() ??
                    "";

                string extensionId = GetLoadedExtensionId(ext, manifestPath);
                if (string.IsNullOrWhiteSpace(extensionId))
                    return new GenericBrowserExtensionTarget("", GenericBrowserExtensionSurface.None);

                popupPage = popupPage.Trim().TrimStart('/');
                if (!string.IsNullOrWhiteSpace(popupPage))
                {
                    return new GenericBrowserExtensionTarget(
                        $"chrome-extension://{extensionId}/{popupPage}",
                        GenericBrowserExtensionSurface.Popup);
                }

                string optionsPage =
                    manifest?["options_ui"]?["page"]?.ToString() ??
                    manifest?["options_page"]?.ToString() ??
                    "";
                optionsPage = optionsPage.Trim().TrimStart('/');
                if (!string.IsNullOrWhiteSpace(optionsPage))
                {
                    return new GenericBrowserExtensionTarget(
                        $"chrome-extension://{extensionId}/{optionsPage}",
                        GenericBrowserExtensionSurface.Options);
                }

                return new GenericBrowserExtensionTarget("", GenericBrowserExtensionSurface.None);
            }
            catch
            {
                return new GenericBrowserExtensionTarget("", GenericBrowserExtensionSurface.None);
            }
        }

        private void UpdateGenericBrowserChrome()
        {
            if (!_isGenericBrowserMode || _ytWebView?.CoreWebView2 == null) return;

            RefreshGenericBrowserActiveTabFromWebView();
            string source = _ytWebView.CoreWebView2.Source ?? "";
            if (_genericBrowserAddressBox != null && !_genericBrowserAddressBox.IsKeyboardFocusWithin)
                _genericBrowserAddressBox.Text = source;

            if (_genericBrowserBackButton != null)
                _genericBrowserBackButton.IsEnabled = _ytWebView.CoreWebView2.CanGoBack;

            if (_genericBrowserForwardButton != null)
                _genericBrowserForwardButton.IsEnabled = _ytWebView.CoreWebView2.CanGoForward;
        }

        private static bool IsCapturableWebUrl(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            value = value.Trim();
            return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
                   (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
        }

        private static bool IsYouTubeTrailerPageUrl(string value)
        {
            if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)) return false;
            string host = uri.Host.ToLowerInvariant();
            if (host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase))
                return uri.AbsolutePath.Trim('/').Length > 0;
            if (!host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) &&
                !host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase))
                return false;
            bool isWatch = uri.AbsolutePath.Equals("/watch", StringComparison.OrdinalIgnoreCase) &&
                           uri.Query.Split('&', StringSplitOptions.RemoveEmptyEntries)
                               .Any(part => part.TrimStart('?').StartsWith("v=", StringComparison.OrdinalIgnoreCase) &&
                                            part.TrimStart('?').Length > 2);
            return isWatch || uri.AbsolutePath.StartsWith("/shorts/", StringComparison.OrdinalIgnoreCase);
        }

        private void BeginGenericBrowserWebAppUrlCapture()
            => BeginGenericBrowserUrlCapture("webApp");

        private void BeginGenericBrowserUrlCapture(string target)
        {
            _genericBrowserCaptureWebAppUrl = true;
            _genericBrowserCaptureTarget = string.IsNullOrWhiteSpace(target) ? "webApp" : target.Trim();
            if (IsTrailerBrowserCaptureActive)
            {
                ReleaseConfiguredControlOutputs();
                if (Volatile.Read(ref _nativeTaskSwitcherActive) == 1)
                    EndNativeTaskSwitcher(cancelSelection: true);
            }
            try { _genericBrowserCaptureInitialClipboard = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : ""; }
            catch { _genericBrowserCaptureInitialClipboard = ""; }

            _genericBrowserCaptureClipboardTimer?.Stop();
            _genericBrowserCaptureClipboardTimer = new System.Windows.Threading.DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(450)
            };
            _genericBrowserCaptureClipboardTimer.Tick += (_, _) =>
            {
                if (!_genericBrowserCaptureWebAppUrl) return;
                string text = "";
                try { text = Clipboard.ContainsText() ? Clipboard.GetText().Trim() : ""; }
                catch { return; }
                if (string.IsNullOrWhiteSpace(text) ||
                    string.Equals(text, _genericBrowserCaptureInitialClipboard, StringComparison.Ordinal))
                    return;
                TryCompleteGenericBrowserWebAppUrlCapture(text);
            };
            _genericBrowserCaptureClipboardTimer.Start();
        }

        private void StopGenericBrowserWebAppUrlCapture()
        {
            _genericBrowserCaptureWebAppUrl = false;
            _genericBrowserCaptureInitialClipboard = "";
            _genericBrowserCaptureTarget = "webApp";
            try { _genericBrowserCaptureClipboardTimer?.Stop(); } catch { }
            _genericBrowserCaptureClipboardTimer = null;
        }

        private bool TryCompleteGenericBrowserWebAppUrlCapture(string url)
        {
            if (!_genericBrowserCaptureWebAppUrl || !IsCapturableWebUrl(url)) return false;
            string target = _genericBrowserCaptureTarget;
            StopGenericBrowserWebAppUrlCapture();

            try
            {
                webView.CoreWebView2?.PostWebMessageAsString(
                    System.Text.Json.JsonSerializer.Serialize(new
                    {
                        type = "webAppBrowserUrlCaptured",
                        target,
                        url = url.Trim()
                    }));
            }
            catch { }

            Dispatcher.InvokeAsync(() => CloseYouTubeInline(skipStoreCompletion: true));
            return true;
        }

        // ── Controller thread ─────────────────────────────────────────────────

        private void OnGenericBrowserContainsFullScreenElementChanged(object? sender, object e)
        {
            if (!_isGenericBrowserMode || _ytWebView?.CoreWebView2 == null) return;
            bool isFullScreen = _ytWebView.CoreWebView2.ContainsFullScreenElement;
            Dispatcher.Invoke(() => SetGenericBrowserToolbarVisible(!isFullScreen));
        }

        private void SetGenericBrowserToolbarVisible(bool visible)
        {
            if (_genericBrowserToolbar == null || _genericBrowserToolbarRow == null) return;

            if (visible)
            {
                _genericBrowserToolbar.Visibility = Visibility.Visible;
                _genericBrowserToolbarRow.Height = new GridLength(64);
                _genericBrowserToolbar.BeginAnimation(OpacityProperty,
                    new DoubleAnimation(1, TimeSpan.FromMilliseconds(140)));
                return;
            }

            CloseGenericBrowserExtensionsPopup();
            CloseGenericBrowserDownloadsPopup();
            if (_genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None)
                CloseGenericBrowserKeyboard(_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput);

            _genericBrowserToolbar.BeginAnimation(OpacityProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(120)));
            _genericBrowserToolbar.Visibility = Visibility.Collapsed;
            _genericBrowserToolbarRow.Height = new GridLength(0);
        }

        private async void ShowGenericBrowserCopyFeedback(string copiedSource)
        {
            if (_genericBrowserAddressBox == null) return;

            var originalForeground = _genericBrowserAddressBox.Foreground;
            var background = _genericBrowserAddressBox.Background as SolidColorBrush;
            Color? originalBackground = background?.Color;

            if (background != null)
            {
                background.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(Color.FromRgb(23, 80, 70), TimeSpan.FromMilliseconds(130)));
            }

            _genericBrowserAddressBox.Foreground = new SolidColorBrush(Color.FromRgb(170, 255, 226));
            _genericBrowserAddressBox.Text = "copiado";
            _genericBrowserAddressBox.CaretIndex = _genericBrowserAddressBox.Text.Length;

            await Task.Delay(850);

            if (_genericBrowserAddressBox == null) return;

            if (string.Equals(_genericBrowserAddressBox.Text, "copiado", StringComparison.OrdinalIgnoreCase))
            {
                _genericBrowserAddressBox.Text = copiedSource;
            }

            _genericBrowserAddressBox.Foreground = originalForeground;
            if (background != null && originalBackground.HasValue)
            {
                background.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(originalBackground.Value, TimeSpan.FromMilliseconds(180)));
            }
        }

        private void StartMediaControllerMode()
        {
            _mainUiOwnsDirectionalNavigation = false;
            ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
            _mediaMouseActive = true;

            if (_mediaControllerThread?.IsAlive == true)
            {
                // StopMediaControllerMode pode ter desligado o sinal enquanto a thread
                // ainda encerrava a iteracao atual. Reative-o antes de reutilizar a
                // thread, evitando devolver o controle direcional ao loop da Home.
                LogMediaControllerDiagnostic("media-controller-start-reactivate-alive");
                Thread reusedThread = _mediaControllerThread;
                _ = Task.Run(() => reusedThread.Join(350)).ContinueWith(joinTask =>
                {
                    if (joinTask.Status != TaskStatus.RanToCompletion || !joinTask.Result)
                        return;

                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        if (_mediaMouseActive && ReferenceEquals(_mediaControllerThread, reusedThread))
                            StartMediaControllerMode();
                    });
                }, TaskScheduler.Default);
                return;
            }

            LogMediaControllerDiagnostic("media-controller-start");
            _mediaControllerThread = new Thread(MediaControllerLoop) { IsBackground = true };
            _mediaControllerThread.Start();
        }

        private void StopMediaControllerMode()
        {
            ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
            _mediaMouseActive = false;
            LogMediaControllerDiagnostic("media-controller-stop");
        }

        private bool IsForegroundAcceptableForMediaController()
        {
            try
            {
                if (_gameSessionActive && !_gameIsMinimized)
                    return false;
            }
            catch { }

            return true;
        }

        private static bool IsMediaWebViewProcess(string processName)
        {
            return string.Equals(processName, "msedgewebview2", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(processName, "MicrosoftEdgeWebView2", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LooksLikeNativeDialogWindow(IntPtr hwnd, string className, string processName)
        {
            if (hwnd == IntPtr.Zero)
                return false;

            if (string.Equals(className, "#32770", StringComparison.OrdinalIgnoreCase))
                return true;

            if (className.Contains("Dialog", StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(processName, "explorer", StringComparison.OrdinalIgnoreCase) &&
                (className.Contains("Cabinet", StringComparison.OrdinalIgnoreCase) ||
                 className.Contains("Explore", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            return false;
        }

        // ─────────────────────────────────────────────────────────────────────
        // LOOP DO CONTROLLER
        // ─────────────────────────────────────────────────────────────────────
        private bool IsWebKeyboardBackPhysicallyDown()
        {
            try { return (GetAsyncKeyState(VK_ESCAPE) & 0x8000) != 0; }
            catch { return false; }
        }

        private void ResetWebKeyboardBackState(bool suppressUntilPhysicalRelease = false)
        {
            _webKeyboardBackHeld = false;
            _webKeyboardBackSuppressUntilRelease = suppressUntilPhysicalRelease;
        }

        private void DispatchYouTubeBackToRenderer()
        {
            LogMediaControllerDiagnostic("youtube-back-request");
            _ = Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    var core = _ytWebView?.CoreWebView2;
                    if (core == null || !_isCurrentSiteYouTube) return;

                    string KeyPayload(string type) => System.Text.Json.JsonSerializer.Serialize(new
                    {
                        type,
                        modifiers = 0,
                        key = "Escape",
                        code = "Escape",
                        keyIdentifier = "U+001B",
                        windowsVirtualKeyCode = 27,
                        nativeVirtualKeyCode = 27
                    });

                    await core.CallDevToolsProtocolMethodAsync(
                        "Input.dispatchKeyEvent",
                        KeyPayload("keyDown"));
                    await Task.Delay(20);
                    await core.CallDevToolsProtocolMethodAsync(
                        "Input.dispatchKeyEvent",
                        KeyPayload("keyUp"));
                    LogMediaControllerDiagnostic("youtube-back-dispatched");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[YouTubeTV] Falha ao enviar comando Voltar: " + ex.Message);
                    try
                    {
                        await (_ytWebView?.CoreWebView2?.ExecuteScriptAsync(@"
(() => {
  const init = { key:'Escape', code:'Escape', keyCode:27, which:27, bubbles:true, cancelable:true };
  const target = document.activeElement || document.body || document;
  target.dispatchEvent(new KeyboardEvent('keydown', init));
  setTimeout(() => target.dispatchEvent(new KeyboardEvent('keyup', init)), 20);
})();") ?? Task.FromResult(""));
                    }
                    catch { }
                }
            }, System.Windows.Threading.DispatcherPriority.Input);
        }

        private void DispatchYouTubePlayPauseToRenderer()
        {
            _ = Dispatcher.BeginInvoke(new Action(async () =>
            {
                try
                {
                    var core = _ytWebView?.CoreWebView2;
                    if (core == null || !_isCurrentSiteYouTube) return;

                    await core.ExecuteScriptAsync(@"
(() => {
  const video = document.querySelector('video');
  if (!video) return false;
  if (video.paused || video.ended) {
    const playback = video.play();
    if (playback && typeof playback.catch === 'function') playback.catch(() => {});
  } else {
    video.pause();
  }
  return true;
})();");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[YouTubeTV] Falha ao alternar reprodução: " + ex.Message);
                }
            }));
        }

        private void MediaControllerLoop()
        {
            var sw = Stopwatch.StartNew();
            var buttonTracker = new XInputButtonTracker();
            var initialInput = GetUnifiedControllerInput();
            buttonTracker.Update(initialInput.Source ?? XInputControllerHub.Read());
            bool previousSyntheticReturnDown = (GetAsyncKeyState(VK_HOME) & 0x8000) != 0;

            double speedMult = 1.0;
            double mouseRemainderX = 0;
            double mouseRemainderY = 0;

            // Repetição de direção no VKB
            ushort vkbLastDir = 0;
            long vkbDirStartMs = 0;
            long vkbDirLastRepeat = 0;
            const int VKB_INITIAL_MS = 380;
            const int VKB_REPEAT_MS = 75;

            // Repetição de backspace (botão X)
            bool xWasHeld = false;
            bool ltWasHeld = false;
            bool leftMouseDown = false;
            bool bHoldActive = false;
            bool bCloseFired = false;
            long bHoldStartMs = 0;
            long bVkbCloseVersionAtPress = 0;
            bool keyboardBackHoldActive = false;
            bool keyboardBackCloseFired = false;
            long keyboardBackHoldStartMs = 0;
            ushort webNavLastDir = 0;
            long webNavDirStartMs = 0;
            long webNavDirLastRepeat = 0;
            byte youtubeHeldNavVk = 0;
            long youtubeNavHoldStartMs = 0;
            long youtubeNavLastRepeatMs = 0;
            bool youtubeLeftTriggerKeyDown = false;
            bool youtubeRightTriggerKeyDown = false;
            long youtubeLeftTriggerStartMs = 0;
            long youtubeRightTriggerStartMs = 0;
            long youtubeLeftTriggerLastRepeatMs = 0;
            long youtubeRightTriggerLastRepeatMs = 0;
            long xHoldStartMs = 0;
            long xLastRepeat = 0;
            const int WEB_NAV_INITIAL_MS = 330;
            const int WEB_NAV_REPEAT_MS = 82;
            const int YOUTUBE_SEEK_INITIAL_REPEAT_MS = 420;
            const int WEB_CLOSE_HOLD_MS = 1450;
            const int WEB_CLOSE_INDICATOR_MS = 220;

            var nativeVkbHoldActive = new Dictionary<VkbHoldAction, bool>
            {
                { VkbHoldAction.MoveUp, false },
                { VkbHoldAction.MoveDown, false },
                { VkbHoldAction.MoveLeft, false },
                { VkbHoldAction.MoveRight, false },
                { VkbHoldAction.CursorLeft, false },
                { VkbHoldAction.CursorRight, false },
                { VkbHoldAction.ToggleLayer, false },
                { VkbHoldAction.Press, false }
            };
            int observedMediaMouseAbortGeneration = Volatile.Read(ref _mediaMouseAbortGeneration);

            void SendMediaMouse(int dx, int dy, uint flags, uint data)
            {
                SendMouse(dx, dy, flags, data);
            }

            void SendMediaVirtualKey(ushort vk)
            {
                SendVirtualKey((byte)vk);
            }

            void ReleaseMediaLeftMouseIfDown()
            {
                if (!leftMouseDown) return;
                SendMediaMouse(0, 0, MOUSEEVENTF_LEFTUP, 0);
                leftMouseDown = false;
            }

            int GetYouTubeSeekRepeatInterval(long heldMs)
            {
                if (heldMs >= 3000) return 30;
                if (heldMs >= 1600) return 52;
                return 88;
            }

            void UpdateYouTubeHeldKey(
                bool held,
                byte virtualKey,
                ref bool keyDown,
                ref long holdStartMs,
                ref long lastRepeatMs,
                long nowMs)
            {
                if (!held)
                {
                    if (keyDown)
                        SyncKey(pressed: false, released: true, virtualKey);
                    keyDown = false;
                    holdStartMs = 0;
                    lastRepeatMs = 0;
                    return;
                }

                if (!keyDown)
                {
                    keyDown = true;
                    holdStartMs = nowMs;
                    lastRepeatMs = nowMs;
                    SyncKey(pressed: true, released: false, virtualKey);
                    return;
                }

                long heldMs = nowMs - holdStartMs;
                if (heldMs < YOUTUBE_SEEK_INITIAL_REPEAT_MS)
                    return;

                int repeatInterval = GetYouTubeSeekRepeatInterval(heldMs);
                if (nowMs - lastRepeatMs < repeatInterval)
                    return;

                lastRepeatMs = nowMs;
                // Repeated key-downs keep the same physical hold alive for WebView2.
                SyncKey(pressed: true, released: false, virtualKey);
            }

            void UpdateYouTubeNavigationHold(byte virtualKey, long nowMs)
            {
                if (youtubeHeldNavVk != 0 && youtubeHeldNavVk != virtualKey)
                {
                    SyncKey(pressed: false, released: true, youtubeHeldNavVk);
                    youtubeHeldNavVk = 0;
                }

                if (virtualKey == 0)
                {
                    youtubeNavHoldStartMs = 0;
                    youtubeNavLastRepeatMs = 0;
                    return;
                }

                if (youtubeHeldNavVk == 0)
                {
                    youtubeHeldNavVk = virtualKey;
                    youtubeNavHoldStartMs = nowMs;
                    youtubeNavLastRepeatMs = nowMs;
                    SyncKey(pressed: true, released: false, virtualKey);
                    return;
                }

                long heldMs = nowMs - youtubeNavHoldStartMs;
                if (heldMs < YOUTUBE_SEEK_INITIAL_REPEAT_MS)
                    return;

                bool isSeekDirection = virtualKey == 0x25 || virtualKey == 0x27;
                int repeatInterval = isSeekDirection
                    ? GetYouTubeSeekRepeatInterval(heldMs)
                    : WEB_NAV_REPEAT_MS;
                if (nowMs - youtubeNavLastRepeatMs < repeatInterval)
                    return;

                youtubeNavLastRepeatMs = nowMs;
                SyncKey(pressed: true, released: false, virtualKey);
            }

            void ReleaseYouTubeHeldKeys()
            {
                if (youtubeHeldNavVk != 0)
                    SyncKey(pressed: false, released: true, youtubeHeldNavVk);
                if (youtubeLeftTriggerKeyDown)
                    SyncKey(pressed: false, released: true, 0x71);
                if (youtubeRightTriggerKeyDown)
                    SyncKey(pressed: false, released: true, 0x72);

                youtubeHeldNavVk = 0;
                youtubeNavHoldStartMs = 0;
                youtubeNavLastRepeatMs = 0;
                youtubeLeftTriggerKeyDown = false;
                youtubeRightTriggerKeyDown = false;
                youtubeLeftTriggerStartMs = 0;
                youtubeRightTriggerStartMs = 0;
                youtubeLeftTriggerLastRepeatMs = 0;
                youtubeRightTriggerLastRepeatMs = 0;
            }

            void ResetNativeVkbHolds()
            {
                ReleaseYouTubeHeldKeys();
                foreach (var action in nativeVkbHoldActive.Keys.ToList())
                    nativeVkbHoldActive[action] = false;
                vkbLastDir = 0;
                webNavLastDir = 0;
                xWasHeld = false;
                ltWasHeld = false;
                _genericBrowserVkbSuppressAUntilRelease = false;
                _vkbHasFocus = false;
            }

            void ResetMediaControllerTransientState()
            {
                ReleaseMediaLeftMouseIfDown();
                ResetNativeVkbHolds();
                bHoldActive = false;
                bCloseFired = false;
                keyboardBackHoldActive = false;
                keyboardBackCloseFired = false;
                ResetWebKeyboardBackState();
                HideWebAppCloseHoldOverlay();
            }

            void DispatchEscapeToActiveWebView()
            {
                Dispatcher.Invoke(() =>
                {
                    try
                    {
                        var target = _popupWebView ?? _ytWebView;
                        target?.CoreWebView2?.ExecuteScriptAsync(@"
(() => {
  const init = { key:'Escape', code:'Escape', keyCode:27, which:27, bubbles:true, cancelable:true };
  const target = document.activeElement || document.body || document;
  function ev(type) {
    const e = new KeyboardEvent(type, init);
    try { Object.defineProperty(e, '__doorpiSyntheticEsc', { value:true }); } catch(_) {}
    return e;
  }
  try { target.dispatchEvent(ev('keydown')); } catch(_) {}
  try { document.dispatchEvent(ev('keydown')); } catch(_) {}
  try { window.dispatchEvent(ev('keydown')); } catch(_) {}
  setTimeout(() => {
    try { target.dispatchEvent(ev('keyup')); } catch(_) {}
    try { document.dispatchEvent(ev('keyup')); } catch(_) {}
    try { window.dispatchEvent(ev('keyup')); } catch(_) {}
  }, 20);
})();");
                    }
                    catch { }
                });
            }

            void PerformShortKeyboardBack()
            {
                bool handled = false;
                if (_isGenericBrowserMode)
                    Dispatcher.Invoke(() => handled = HandleGenericBrowserExtensionsBack());

                if (!handled)
                    DispatchEscapeToActiveWebView();
            }

            bool ProcessKeyboardBackHold(long nowMs)
            {
                bool physicalEscDown = IsWebKeyboardBackPhysicallyDown();
                if (_webKeyboardBackSuppressUntilRelease)
                {
                    _webKeyboardBackHeld = false;
                    keyboardBackHoldActive = false;
                    keyboardBackCloseFired = false;
                    HideWebAppCloseHoldOverlay();

                    if (!physicalEscDown)
                        _webKeyboardBackSuppressUntilRelease = false;

                    return physicalEscDown;
                }

                bool keyboardBackDown = _webKeyboardBackHeld || physicalEscDown;
                if (!keyboardBackDown && !keyboardBackHoldActive)
                    return false;

                if (!IsForegroundAcceptableForMediaController())
                {
                    keyboardBackHoldActive = false;
                    keyboardBackCloseFired = false;
                    HideWebAppCloseHoldOverlay();
                    return false;
                }

                bool vkbInputVisible = IsControllerVkbActuallyVisible();
                if (vkbInputVisible)
                {
                    keyboardBackHoldActive = false;
                    keyboardBackCloseFired = false;
                    HideWebAppCloseHoldOverlay();
                    return false;
                }

                if (keyboardBackDown && !keyboardBackHoldActive)
                {
                    keyboardBackHoldActive = true;
                    keyboardBackCloseFired = false;
                    keyboardBackHoldStartMs = nowMs;
                    HideWebAppCloseHoldOverlay();
                }

                if (keyboardBackHoldActive && keyboardBackDown)
                {
                    double progress = Math.Clamp((nowMs - keyboardBackHoldStartMs - WEB_CLOSE_INDICATOR_MS) /
                                                 (double)(WEB_CLOSE_HOLD_MS - WEB_CLOSE_INDICATOR_MS), 0, 1);
                    if (progress > 0)
                        UpdateWebAppCloseHoldOverlay(progress);

                    if (!keyboardBackCloseFired && nowMs - keyboardBackHoldStartMs >= WEB_CLOSE_HOLD_MS)
                    {
                        keyboardBackCloseFired = true;
                        ReleaseMediaLeftMouseIfDown();
                        HideWebAppCloseHoldOverlay();
                        ResetWebKeyboardBackState(suppressUntilPhysicalRelease: true);
                        keyboardBackHoldActive = false;
                        keyboardBackCloseFired = false;
                        Dispatcher.Invoke(CloseWebAppFromBackHold);
                        return true;
                    }

                    return false;
                }

                if (keyboardBackHoldActive && !keyboardBackDown)
                {
                    bool wasClose = keyboardBackCloseFired;
                    keyboardBackHoldActive = false;
                    keyboardBackCloseFired = false;
                    HideWebAppCloseHoldOverlay();
                    if (!wasClose)
                        PerformShortKeyboardBack();
                    return true;
                }

                return false;
            }

            bool TryReadControllerVkbUiVisible(out bool visible)
            {
                // O ciclo de vida e publicado pela UI antes de Show() e limpo em
                // todos os caminhos de fechamento. Assim o polling de 8-12 ms nao
                // depende da disponibilidade da thread de renderizacao.
                visible = _genericBrowserNativeVkbCaptureActive &&
                          _genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None &&
                          _desktopVkb != null &&
                          (_vkbOwnerView ?? _ytWebView) != null;
                return true;
            }

            bool IsControllerVkbActuallyVisible()
            {
                // A flag volatil e publicada por ultimo na abertura. Consulte-a
                // tambem quando o estado de sessao ainda nao ficou visivel para a
                // thread de polling.
                if (!_vkbIsOpen &&
                    !(_isGenericBrowserMode && _genericBrowserNativeVkbCaptureActive))
                    return false;

                if (!_isGenericBrowserMode)
                {
                    if (_vkbOwnerView == null)
                        return false;

                    QueueWebJsVkbValidation();
                    if (!_webJsVkbVisibleValid &&
                        _webJsVkbOpenedAtUtc != DateTime.MinValue &&
                        DateTime.UtcNow - _webJsVkbOpenedAtUtc > TimeSpan.FromMilliseconds(350))
                    {
                        LogMediaControllerDiagnostic("js-vkb-visible-invalid");
                        ClearGenericBrowserKeyboardStateForControllerAbort();
                        RequestMediaMouseInputAbort();
                        ResetMediaControllerTransientState();
                        return false;
                    }

                    return true;
                }

                if (!TryReadControllerVkbUiVisible(out bool visible))
                {
                    ClearGenericBrowserKeyboardStateForControllerAbort();
                    RequestMediaMouseInputAbort();
                    ResetMediaControllerTransientState();
                    return false;
                }

                if (visible)
                {
                    if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput)
                    {
                        QueueGenericBrowserNativeVkbValidation();
                        if (!_genericBrowserNativeVkbWebInputValid &&
                            _genericBrowserNativeVkbOpenedAtUtc != DateTime.MinValue &&
                            DateTime.UtcNow - _genericBrowserNativeVkbOpenedAtUtc > TimeSpan.FromMilliseconds(350))
                        {
                            visible = false;
                        }
                    }
                }

                if (visible)
                    return true;

                ResetMediaControllerTransientState();
                try { ResetGenericBrowserKeyboardForNavigation(); } catch { }
                return false;
            }

            while (_mediaMouseActive)
            {
                try
                {
                    double dt = sw.Elapsed.TotalSeconds;
                    sw.Restart();
                    // Keep a bounded amount of catch-up after renderer stalls.
                    // Resetting slow frames to 16 ms made pointer movement feel
                    // frozen while a heavy web app was laying out or painting.
                    dt = Math.Clamp(dt, 0, 0.05);

                    long nowMs = Environment.TickCount64;
                    bool keyboardBackConsumed = ProcessKeyboardBackHold(nowMs);
                    if (keyboardBackConsumed)
                    {
                        Thread.Sleep(20);
                        continue;
                    }

                    bool anyReturnShortcut = false;
                    bool anyAPressed = false, anyAHeld = false;
                    bool anyPhysicalAPressed = false;
                    bool anyBPressed = false, anyBHeld = false;
                    bool anyXPressed = false, anyXHeld = false;
                    bool anyYPressed = false;
                    bool anyStartPressed = false, anyL3Pressed = false, anyR3Pressed = false;
                    bool anyLBPressed = false, anyRBPressed = false;
                    bool anyLBHeld = false, anyRBHeld = false;

                    bool anyVkbUp = false, anyVkbDown = false, anyVkbLeft = false, anyVkbRight = false;
                    bool anyLtHeld = false, anyRtHeld = false;

                    double totalMlx = 0, totalMly = 0, totalScrollY = 0;
                    ushort currentNavDirBtn = 0;
                    ushort currentVkbDirToken = 0;
                    byte currentNavVk = 0;
                    string currentVkbDirName = "";


                    var input = GetUnifiedControllerInput();
                    ushort btn = input.Buttons;
                    buttonTracker.Update(input.Source ?? XInputControllerHub.Read());
                    if (BrowserPermissionDialog.InputCaptured) { Thread.Sleep(16); continue; }
                    bool trailerBrowserCaptureActive = IsTrailerBrowserCaptureActive;
                    if (!trailerBrowserCaptureActive &&
                        (buttonTracker.TaskSwitcherShortcutJustPressed ||
                         Volatile.Read(ref _nativeTaskSwitcherActive) == 1))
                    {
                        ReleaseMediaLeftMouseIfDown();
                        ResetMediaControllerTransientState();
                        Thread.Sleep(8);
                        continue;
                    }
                    bool syntheticReturnDown = Interlocked.Exchange(ref _webKeyboardHomeRequested, 0) == 1 ||
                                               (GetAsyncKeyState(VK_HOME) & 0x8000) != 0;
                    if (syntheticReturnDown)
                        btn |= XI_GUIDE;

                    bool Pressed(ushort mask) => buttonTracker.AnyPressed(mask);
                    bool Held(ushort mask) => (btn & mask) != 0;
                    anyReturnShortcut = !trailerBrowserCaptureActive &&
                                        (buttonTracker.ReturnShortcutJustPressed ||
                                         (syntheticReturnDown && !previousSyntheticReturnDown));
                    anyAPressed = Pressed(XI_A); anyAHeld = Held(XI_A);
                    anyPhysicalAPressed = buttonTracker.AnyPhysicalPressed(XI_A);
                    anyBPressed = Pressed(XI_B); anyBHeld = Held(XI_B);
                    anyXPressed = Pressed(XI_X); anyXHeld = Held(XI_X);
                    anyYPressed = Pressed(XI_Y);
                    anyStartPressed = Pressed(XI_START);
                    anyL3Pressed = Pressed(XI_L3); anyR3Pressed = Pressed(XI_R3);
                    anyLBPressed = Pressed(XI_L1); anyRBPressed = Pressed(XI_R1);
                    anyLBHeld = Held(XI_L1); anyRBHeld = Held(XI_R1);
                    anyLtHeld = input.LeftTrigger;
                    anyRtHeld = input.Source?.Slots.Any(slot => slot.Connected && slot.RightTrigger > 128) == true;

                    const double mergedDeadZone = 0.5;
                    bool dpadUp = Held(XI_DPAD_UP), dpadDown = Held(XI_DPAD_DOWN);
                    bool dpadLeft = Held(XI_DPAD_LEFT), dpadRight = Held(XI_DPAD_RIGHT);
                    string leftStickDirection = GetDominantStickDirection(
                        input.ThumbLX,
                        input.ThumbLY,
                        mergedDeadZone);
                    if (dpadUp || leftStickDirection == "up") { anyVkbUp = true; currentVkbDirName = "UP"; currentVkbDirToken = XI_DPAD_UP; }
                    else if (dpadDown || leftStickDirection == "down") { anyVkbDown = true; currentVkbDirName = "DOWN"; currentVkbDirToken = XI_DPAD_DOWN; }
                    else if (dpadLeft || leftStickDirection == "left") { anyVkbLeft = true; currentVkbDirName = "LEFT"; currentVkbDirToken = XI_DPAD_LEFT; }
                    else if (dpadRight || leftStickDirection == "right") { anyVkbRight = true; currentVkbDirName = "RIGHT"; currentVkbDirToken = XI_DPAD_RIGHT; }

                    if (dpadUp) { currentNavDirBtn = XI_DPAD_UP; currentNavVk = 0x26; }
                    else if (dpadDown) { currentNavDirBtn = XI_DPAD_DOWN; currentNavVk = 0x28; }
                    else if (dpadLeft) { currentNavDirBtn = XI_DPAD_LEFT; currentNavVk = 0x25; }
                    else if (dpadRight) { currentNavDirBtn = XI_DPAD_RIGHT; currentNavVk = 0x27; }
                    bool configuredRuntimeOwnsAnalog = !trailerBrowserCaptureActive &&
                        !IsControllerVkbActuallyVisible() &&
                        ConfiguredControlRuntimeOwnsAnalog(GetActiveControlTargetKey());
                    if (!configuredRuntimeOwnsAnalog)
                    {
                        double configuredMouseDeadZone = trailerBrowserCaptureActive
                            ? 0.14
                            : GetActiveControlMouseDeadZone(0.14);
                        if (Math.Sqrt(input.ThumbLX * input.ThumbLX + input.ThumbLY * input.ThumbLY) > configuredMouseDeadZone)
                        {
                            totalMlx = input.ThumbLX;
                            totalMly = input.ThumbLY;
                        }
                        if (Math.Abs(input.ThumbRY) > configuredMouseDeadZone) totalScrollY = input.ThumbRY;
                    }

                    ushort mergedButtonsForLog = btn;
                    previousSyntheticReturnDown = syntheticReturnDown;

                    if (ShouldLogMediaControllerHeartbeat(5000))
                        LogMediaControllerDiagnostic("loop-heartbeat", mergedButtonsForLog, 0);

                    int abortGeneration = Volatile.Read(ref _mediaMouseAbortGeneration);
                    if (abortGeneration != observedMediaMouseAbortGeneration)
                    {
                        observedMediaMouseAbortGeneration = abortGeneration;
                        LogMediaControllerDiagnostic("abort-generation-observed", mergedButtonsForLog, 0);
                        ResetMediaControllerTransientState();
                    }

                    if (anyReturnShortcut)
                    {
                        Interlocked.Exchange(ref _returnFromExternalModeSuppressUntil,
                            DateTime.UtcNow.AddMilliseconds(350).Ticks);

                        LogMediaControllerDiagnostic("return-shortcut", mergedButtonsForLog, 0);
                        RequestMediaMouseInputAbort();
                        ResetMediaControllerTransientState();
                        if (_genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None)
                        {
                            try { ResetGenericBrowserKeyboardForNavigation(); } catch { }
                        }

                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            if (_isGenericBrowserMode && _genericBrowserCaptureWebAppUrl)
                            {
                                CloseYouTubeInline(skipStoreCompletion: true);
                                return;
                            }

                            if (_isStoreLauncherSession)
                            {
                                MinimizeStoreSessionAndShowMenu();
                                return;
                            }

                            ClosePopupWindowAndDispose();

                            if (_webAppWindow != null && _webAppWindow.WindowState != WindowState.Minimized)
                            {
                                _webAppWindow.WindowState = WindowState.Minimized;
                                return;
                            }

                            FocusDoorpiKeepSession();
                        });
                        Thread.Sleep(100);
                        continue;
                    }

                    if (!IsForegroundAcceptableForMediaController())
                    {
                        if (ShouldLogMediaControllerForegroundReject(900))
                            LogMediaControllerDiagnostic("foreground-rejected", mergedButtonsForLog, 0);
                        ResetMediaControllerTransientState();
                        Thread.Sleep(8);
                        continue;
                    }

                    if (_webAppTutorialOpen)
                    {
                        ReleaseMediaLeftMouseIfDown();
                        ReleaseYouTubeHeldKeys();

                        if (anyAPressed || anyBPressed || anyStartPressed)
                            Dispatcher.Invoke(DismissWebAppTutorial);

                        Thread.Sleep(20);
                        continue;
                    }

                    bool useNativeMouse = trailerBrowserCaptureActive ||
                                          !_isCurrentSiteYouTube ||
                                          _popupWindow != null;
                    bool isMainYouTube = _isCurrentSiteYouTube && _popupWindow == null && !_isGenericBrowserMode;
                    bool useNativeWebNavigation = true;
                    if (isMainYouTube && currentNavDirBtn == 0)
                    {
                        if (leftStickDirection == "up") { currentNavDirBtn = XI_DPAD_UP; currentNavVk = 0x26; }
                        else if (leftStickDirection == "down") { currentNavDirBtn = XI_DPAD_DOWN; currentNavVk = 0x28; }
                        else if (leftStickDirection == "left") { currentNavDirBtn = XI_DPAD_LEFT; currentNavVk = 0x25; }
                        else if (leftStickDirection == "right") { currentNavDirBtn = XI_DPAD_RIGHT; currentNavVk = 0x27; }
                    }
                    bool vkbInputVisible = IsControllerVkbActuallyVisible();
                    bool customProfileOwnsDefaultButtons = !trailerBrowserCaptureActive &&
                        !vkbInputVisible &&
                        GetCustomAssignedRuntimeControlProfile(GetActiveControlTargetKey()) != null;
                    bool nativeYouTubeBackGesture = isMainYouTube &&
                        CustomYouTubeProfileUsesNativeBackGesture(GetActiveControlTargetKey());
                    if (!isMainYouTube || vkbInputVisible)
                        ReleaseYouTubeHeldKeys();
                    // Controller state now comes exclusively from the native XInput
                    // loop, including YouTube's hold-to-close gesture.
                    bool useJavaScriptCloseHold = false;

                    if (_doorpiFileBrowserSession?.HostedInBrowser == true && !vkbInputVisible)
                    {
                        if (currentNavDirBtn == 0)
                        {
                            if (leftStickDirection == "up") { currentNavDirBtn = XI_DPAD_UP; currentNavVk = 0x26; }
                            else if (leftStickDirection == "down") { currentNavDirBtn = XI_DPAD_DOWN; currentNavVk = 0x28; }
                            else if (leftStickDirection == "left") { currentNavDirBtn = XI_DPAD_LEFT; currentNavVk = 0x25; }
                            else if (leftStickDirection == "right") { currentNavDirBtn = XI_DPAD_RIGHT; currentNavVk = 0x27; }
                        }

                        if (currentNavDirBtn != 0)
                        {
                            if (currentNavDirBtn != webNavLastDir)
                            {
                                webNavLastDir = currentNavDirBtn;
                                webNavDirStartMs = nowMs;
                                webNavDirLastRepeat = nowMs;
                                SendMediaVirtualKey(currentNavVk);
                            }
                            else if ((nowMs - webNavDirStartMs) > WEB_NAV_INITIAL_MS &&
                                     (nowMs - webNavDirLastRepeat) > WEB_NAV_REPEAT_MS)
                            {
                                webNavDirLastRepeat = nowMs;
                                SendMediaVirtualKey(currentNavVk);
                            }
                        }
                        else
                        {
                            webNavLastDir = 0;
                        }

                        if (!customProfileOwnsDefaultButtons && anyAPressed) SendMediaVirtualKey(0x0D);
                        if (!customProfileOwnsDefaultButtons && anyBPressed) SendMediaVirtualKey(0x1B);
                        if (!customProfileOwnsDefaultButtons && anyXPressed) SendMediaVirtualKey(0x58);
                        if (anyYPressed) SendMediaVirtualKey(0x59);
                        if (anyStartPressed)
                        {
                            _ = Dispatcher.BeginInvoke(() =>
                            {
                                try
                                {
                                    _ = DoorpiFileBrowserCore?.ExecuteScriptAsync(
                                        "try{window.DoorpiFileBrowser?.confirm?.();}catch(e){}");
                                }
                                catch { }
                            });
                        }

                        Thread.Sleep(10);
                        continue;
                    }

                    if (trailerBrowserCaptureActive && !vkbInputVisible && anyBPressed)
                    {
                        Dispatcher.Invoke(() =>
                        {
                            try
                            {
                                if (_ytWebView?.CoreWebView2?.CanGoBack == true)
                                    _ytWebView.CoreWebView2.GoBack();
                            }
                            catch { }
                        });
                    }

                    if (!trailerBrowserCaptureActive &&
                        !vkbInputVisible &&
                        !useJavaScriptCloseHold &&
                        (!customProfileOwnsDefaultButtons || nativeYouTubeBackGesture))
                    {
                        if (anyBPressed)
                        {
                            bVkbCloseVersionAtPress = Volatile.Read(ref _webJsVkbCloseVersion);
                            if (!_isGenericBrowserMode && !isMainYouTube)
                                SendVkbCommand("close", useActiveWebViewFallback: true);
                            bHoldActive = true;
                            bCloseFired = false;
                            bHoldStartMs = nowMs;
                            HideWebAppCloseHoldOverlay();
                            if (isMainYouTube)
                                DispatchYouTubeBackToRenderer();
                        }

                        if (bHoldActive && anyBHeld)
                        {
                            if (Volatile.Read(ref _webJsVkbCloseVersion) > bVkbCloseVersionAtPress)
                            {
                                bHoldActive = false;
                                bCloseFired = false;
                                HideWebAppCloseHoldOverlay();
                                Thread.Sleep(20);
                                continue;
                            }

                            double progress = Math.Clamp((nowMs - bHoldStartMs - WEB_CLOSE_INDICATOR_MS) /
                                                         (double)(WEB_CLOSE_HOLD_MS - WEB_CLOSE_INDICATOR_MS), 0, 1);
                            if (progress > 0)
                                UpdateWebAppCloseHoldOverlay(progress);

                            if (!bCloseFired && nowMs - bHoldStartMs >= WEB_CLOSE_HOLD_MS)
                            {
                                bCloseFired = true;
                                ReleaseMediaLeftMouseIfDown();
                                HideWebAppCloseHoldOverlay();
                                Dispatcher.Invoke(CloseWebAppFromBackHold);
                                Thread.Sleep(120);
                                continue;
                            }
                        }

                        if (bHoldActive && !anyBHeld)
                        {
                            bool wasClose = bCloseFired ||
                                Volatile.Read(ref _webJsVkbCloseVersion) > bVkbCloseVersionAtPress;
                            bHoldActive = false;
                            bCloseFired = false;
                            HideWebAppCloseHoldOverlay();
                            if (!wasClose)
                            {
                                bool handled = false;
                                if (_isGenericBrowserMode)
                                    Dispatcher.Invoke(() => handled = HandleGenericBrowserExtensionsBack());
                                if (!handled && !isMainYouTube)
                                {
                                    Dispatcher.Invoke(() =>
                                    {
                                        try
                                        {
                                            if (_ytWebView?.CoreWebView2?.CanGoBack == true)
                                                _ytWebView.CoreWebView2.GoBack();
                                        }
                                        catch { }
                                    });
                                }
                            }
                            Thread.Sleep(40);
                            continue;
                        }
                    }
                    else if (useJavaScriptCloseHold && bHoldActive)
                    {
                        bHoldActive = false;
                        bCloseFired = false;
                        HideWebAppCloseHoldOverlay();
                    }

                    // Navegação Web Nativa (Setas, Avançar, Voltar, F5)
                    if (useNativeWebNavigation && !vkbInputVisible)
                    {
                        if (isMainYouTube)
                        {
                            // Preserve the original YouTube TV controller map while
                            // keeping the browser Gamepad API disabled. Trigger edges
                            // stay physical so R2 never also fires the A/Enter action.
                            if (!customProfileOwnsDefaultButtons)
                            {
                                if (anyPhysicalAPressed) SendMediaVirtualKey(0x0D); // Enter
                                if (anyXPressed) DispatchYouTubePlayPauseToRenderer();
                                if (anyLBPressed) SendMediaVirtualKey(0x73);        // F4 / previous
                                if (anyRBPressed) SendMediaVirtualKey(0x74);        // F5 / next
                                UpdateYouTubeHeldKey(
                                    anyLtHeld,
                                    0x71,
                                    ref youtubeLeftTriggerKeyDown,
                                    ref youtubeLeftTriggerStartMs,
                                    ref youtubeLeftTriggerLastRepeatMs,
                                    nowMs); // F2 / rewind
                                UpdateYouTubeHeldKey(
                                    anyRtHeld,
                                    0x72,
                                    ref youtubeRightTriggerKeyDown,
                                    ref youtubeRightTriggerStartMs,
                                    ref youtubeRightTriggerLastRepeatMs,
                                    nowMs); // F3 / fast-forward
                            }
                            else
                            {
                                ReleaseYouTubeHeldKeys();
                            }
                        }
                        else
                        {
                            if (!customProfileOwnsDefaultButtons && anyR3Pressed) SendMediaVirtualKey(0xAD);
                            if (!customProfileOwnsDefaultButtons && anyYPressed) SendMediaVirtualKey(0x46);

                            if (!customProfileOwnsDefaultButtons && anyXPressed)
                            {
                                SendMediaMouse(0, 0, MOUSEEVENTF_RIGHTDOWN, 0);
                                SendMediaMouse(0, 0, MOUSEEVENTF_RIGHTUP, 0);
                            }

                            if (!customProfileOwnsDefaultButtons && anyLBPressed)
                            {
                                SendMediaMouse(0, 0, MOUSEEVENTF_XDOWN, XBUTTON1);
                                SendMediaMouse(0, 0, MOUSEEVENTF_XUP, XBUTTON1);
                            }

                            if (!customProfileOwnsDefaultButtons && anyRBPressed)
                            {
                                SendMediaMouse(0, 0, MOUSEEVENTF_XDOWN, XBUTTON2);
                                SendMediaMouse(0, 0, MOUSEEVENTF_XUP, XBUTTON2);
                            }
                        }

                        if (currentNavDirBtn != 0)
                        {
                            if (isMainYouTube)
                            {
                                if (!customProfileOwnsDefaultButtons)
                                {
                                    webNavLastDir = currentNavDirBtn;
                                    UpdateYouTubeNavigationHold(currentNavVk, nowMs);
                                }
                                else
                                {
                                    webNavLastDir = 0;
                                    UpdateYouTubeNavigationHold(0, nowMs);
                                }
                            }
                            else if (currentNavDirBtn != webNavLastDir)
                            {
                                webNavLastDir = currentNavDirBtn;
                                webNavDirStartMs = nowMs;
                                webNavDirLastRepeat = nowMs;
                                SendMediaVirtualKey(currentNavVk);
                            }
                            else if ((nowMs - webNavDirStartMs) > WEB_NAV_INITIAL_MS &&
                                     (nowMs - webNavDirLastRepeat) > WEB_NAV_REPEAT_MS)
                            {
                                webNavDirLastRepeat = nowMs;
                                SendMediaVirtualKey(currentNavVk);
                            }
                        }
                        else
                        {
                            webNavLastDir = 0;
                            if (isMainYouTube)
                                UpdateYouTubeNavigationHold(0, nowMs);
                        }
                    }

                    // Mouse Nativo (Controle do Cursor)
                    if (useNativeMouse && !vkbInputVisible)
                    {
                        if (totalMlx != 0 || totalMly != 0)
                        {
                            speedMult = Math.Min(speedMult + (0.8 * dt), 2.5);
                            double sense = CONTROLLER_MOUSE_BASE_SPEED *
                                           CONTROLLER_MOUSE_SENSITIVITY_SCALE *
                                           (trailerBrowserCaptureActive ? 1 : GetActiveControlMouseSensitivity());

                            TryShapeControllerPointerVector(totalMlx, totalMly, 0, out double curvedX, out double curvedY);
                            double moveX = curvedX * sense * speedMult * dt + mouseRemainderX;
                            double moveY = curvedY * -sense * speedMult * dt + mouseRemainderY;
                            int dx = (int)moveX;
                            int dy = (int)moveY;
                            mouseRemainderX = moveX - dx;
                            mouseRemainderY = moveY - dy;

                            if (dx != 0 || dy != 0)
                            {
                                uint moveFlags = MOUSEEVENTF_MOVE;
                                if (leftMouseDown)
                                    moveFlags |= MOUSEEVENTF_MOVE_NOCOALESCE;
                                SendMediaMouse(dx, dy, moveFlags, 0);
                            }
                        }
                        else
                        {
                            speedMult = 1.0;
                            mouseRemainderX = 0;
                            mouseRemainderY = 0;
                        }

                        if (totalScrollY != 0)
                        {
                            double scrollSensitivity = trailerBrowserCaptureActive
                                ? 1
                                : GetActiveControlScrollSensitivity();
                            int scroll = (int)(totalScrollY * 2800 * scrollSensitivity * dt);
                            if (scroll != 0) SendMediaMouse(0, 0, MOUSEEVENTF_WHEEL, (uint)scroll);
                        }
                    }

                    // ════════════════════════════════════════════════════════
                    // BOTÕES E VKB (MODO TECLADO VIRTUAL)
                    // ════════════════════════════════════════════════════════
                    if (vkbInputVisible)
                    {
                        ReleaseMediaLeftMouseIfDown();

                        if (_isGenericBrowserMode && _desktopVkb != null)
                        {
                            void HandleNativeVkbHold(VkbHoldAction action, bool isDown)
                            {
                                bool wasDown = nativeVkbHoldActive[action];
                                if (isDown && !wasDown)
                                {
                                    nativeVkbHoldActive[action] = true;
                                    _ = Dispatcher.BeginInvoke(() => _desktopVkb?.BeginHold(action));
                                }
                                else if (!isDown && wasDown)
                                {
                                    nativeVkbHoldActive[action] = false;
                                    _ = Dispatcher.BeginInvoke(() => _desktopVkb?.EndHold(action));
                                }
                            }

                            HandleNativeVkbHold(VkbHoldAction.MoveUp, anyVkbUp);
                            HandleNativeVkbHold(VkbHoldAction.MoveDown, anyVkbDown);
                            HandleNativeVkbHold(VkbHoldAction.MoveLeft, anyVkbLeft);
                            HandleNativeVkbHold(VkbHoldAction.MoveRight, anyVkbRight);
                            HandleNativeVkbHold(VkbHoldAction.CursorLeft, anyLBHeld);
                            HandleNativeVkbHold(VkbHoldAction.CursorRight, anyRBHeld);
                            HandleNativeVkbHold(VkbHoldAction.ToggleLayer, false);

                            if (_genericBrowserVkbSuppressAUntilRelease && !anyAHeld)
                                _genericBrowserVkbSuppressAUntilRelease = false;

                            if (anyAPressed)
                                SuppressConfiguredControlButtonsUntilRelease(XI_A);

                            HandleNativeVkbHold(
                                VkbHoldAction.Press,
                                anyAHeld && !_genericBrowserVkbSuppressAUntilRelease);

                            if (anyBPressed)
                            {
                                SuppressConfiguredControlButtonsUntilRelease(XI_B);
                                bool notifyWeb = _genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput;
                                CloseGenericBrowserKeyboard(notifyWeb);
                            }

                            if (anyYPressed)
                                _ = Dispatcher.BeginInvoke(() => HandleGenericBrowserKeyboardKey("SPACE"));

                            if (anyStartPressed)
                            {
                                SuppressConfiguredControlButtonsUntilRelease(XI_START);
                                _ = Dispatcher.BeginInvoke(() => HandleGenericBrowserKeyboardKey("ENTER"));
                            }

                            if (anyLtHeld && !ltWasHeld)
                                _ = Dispatcher.BeginInvoke(() => _desktopVkb?.ToggleAlphaSpecialLayer());
                            ltWasHeld = anyLtHeld;

                            if (anyL3Pressed)
                                _ = Dispatcher.BeginInvoke(() => _desktopVkb?.ToggleShift());

                            if (anyXHeld)
                            {
                                if (!xWasHeld)
                                {
                                    xWasHeld = true;
                                    xHoldStartMs = nowMs;
                                    xLastRepeat = nowMs;
                                    _ = Dispatcher.BeginInvoke(() => HandleGenericBrowserKeyboardKey("BKSP"));
                                }
                                else if ((nowMs - xHoldStartMs) > VKB_INITIAL_MS &&
                                         (nowMs - xLastRepeat) > VKB_REPEAT_MS)
                                {
                                    xLastRepeat = nowMs;
                                    _ = Dispatcher.BeginInvoke(() => HandleGenericBrowserKeyboardKey("BKSP"));
                                }
                            }
                            else
                            {
                                xWasHeld = false;
                            }

                            Thread.Sleep(12);
                            continue;
                        }

                        // Teclado Virtual Web (JS)
                        if (currentVkbDirName != "")
                        {
                            _vkbHasFocus = true;

                            if (currentVkbDirToken != vkbLastDir)
                            {
                                vkbLastDir = currentVkbDirToken; vkbDirStartMs = nowMs; vkbDirLastRepeat = nowMs;
                                SendVkbCommand("move", currentVkbDirName);
                            }
                            else if ((nowMs - vkbDirStartMs) > VKB_INITIAL_MS &&
                                     (nowMs - vkbDirLastRepeat) > VKB_REPEAT_MS)
                            {
                                vkbDirLastRepeat = nowMs;
                                SendVkbCommand("move", currentVkbDirName);
                            }
                        }
                        else { vkbLastDir = 0; }

                        if (anyAPressed)
                        {
                            SuppressConfiguredControlButtonsUntilRelease(XI_A);
                            if (_vkbHasFocus)
                                SendVkbCommand("confirm");
                            else
                            {
                                if (_isGenericBrowserMode) MarkGenericBrowserControllerInputIntent();
                                else MarkCurrentWebViewControllerInputIntent();
                                SendMediaMouse(0, 0, MOUSEEVENTF_LEFTDOWN, 0);
                                SendMediaMouse(0, 0, MOUSEEVENTF_LEFTUP, 0);
                            }
                        }

                        if (anyBPressed)
                        {
                            SuppressConfiguredControlButtonsUntilRelease(XI_B);
                            SendVkbCommand("close");
                        }
                        if (anyStartPressed)
                        {
                            SuppressConfiguredControlButtonsUntilRelease(XI_START);
                            SendVkbCommand("enter");
                        }

                        if (_vkbHasFocus)
                        {
                            if (anyYPressed) SendVkbCommand("space");
                            if (anyL3Pressed) SendVkbCommand("toggleShift");
                            if (anyLBPressed) SendVkbCommand("cursorLeft");
                            if (anyRBPressed) SendVkbCommand("cursorRight");

                            if (anyLtHeld && !ltWasHeld) SendVkbCommand("toggleLayer");
                            ltWasHeld = anyLtHeld;

                            if (anyXHeld)
                            {
                                if (!xWasHeld) { xWasHeld = true; xHoldStartMs = nowMs; xLastRepeat = nowMs; SendVkbCommand("backspace"); }
                                else if ((nowMs - xHoldStartMs) > VKB_INITIAL_MS && (nowMs - xLastRepeat) > VKB_REPEAT_MS)
                                { xLastRepeat = nowMs; SendVkbCommand("backspace"); }
                            }
                            else { xWasHeld = false; }
                        }
                    }
                    else
                    {
                        if (useNativeMouse)
                        {
                            if (!customProfileOwnsDefaultButtons && anyAPressed)
                            {
                                if (_isGenericBrowserMode) MarkGenericBrowserControllerInputIntent();
                                else MarkCurrentWebViewControllerInputIntent();
                                SendMediaMouse(0, 0, MOUSEEVENTF_LEFTDOWN, 0);
                                leftMouseDown = true;
                            }
                            if (!customProfileOwnsDefaultButtons && leftMouseDown && !anyAHeld)
                            {
                                ReleaseMediaLeftMouseIfDown();
                            }
                        }
                    }

                    bool continuousNativeMouseActive = useNativeMouse &&
                        !vkbInputVisible &&
                        (totalMlx != 0 || totalMly != 0 || totalScrollY != 0);
                    // Controller snapshots are refreshed every 8 ms. Matching that
                    // cadence avoids a busy loop without adding input latency.
                    Thread.Sleep(continuousNativeMouseActive ? 8 : 12);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[MediaController] Loop recuperado apos falha: " + ex.Message);
                    LogMediaControllerDiagnostic("loop-exception", extra: ex.ToString());
                    RequestMediaMouseInputAbort();
                    ResetMediaControllerTransientState();
                    ClearGenericBrowserKeyboardStateForControllerAbort();
                    Thread.Sleep(8);
                }
            }

            ReleaseMediaLeftMouseIfDown();
            ReleaseYouTubeHeldKeys();
            HideWebAppCloseHoldOverlay();
        }

        private void SendVkbCommand(
            string command,
            string? argument = null,
            bool useActiveWebViewFallback = false)
        {
            var view = _vkbOwnerView;
            if (view == null && useActiveWebViewFallback)
                view = _popupWebView ?? _ytWebView;
            if (view == null) return;
            string payload = System.Text.Json.JsonSerializer.Serialize(new
            {
                type = "doorpiVkbCommand",
                commandId = Interlocked.Increment(ref _webJsVkbCommandSequence),
                command,
                argument
            });
            // Commands come from the controller thread. Input priority keeps them
            // from waiting behind expensive WebView layout and rendering work.
            Dispatcher.InvokeAsync(() =>
            {
                try { view.CoreWebView2?.PostWebMessageAsJson(payload); }
                catch { /* view pode ter sido destruído */ }
            }, System.Windows.Threading.DispatcherPriority.Input);
        }

        // ── Abrir app de mídia ────────────────────────────────────────────────

        private bool _homeSuspendedForWebApp;

        private async Task TrySuspendDoorpiHomeWebViewAsync()
        {
            if (string.Equals(Environment.GetEnvironmentVariable("DOORPI_DISABLE_HOME_WEBVIEW_SUSPEND"), "1", StringComparison.OrdinalIgnoreCase))
            {
                LogWebViewDiagnostic("diagnostic: home WebView suspend disabled by DOORPI_DISABLE_HOME_WEBVIEW_SUSPEND=1");
                return;
            }

            try
            {
                var core = webView?.CoreWebView2;
                if (core == null) return;
                _homeSuspendedForWebApp = true;
                // A fast close or minimize can resume Home before the suspend callback arrives.
                if (await core.TrySuspendAsync() && !_homeSuspendedForWebApp && !IsGameplayBackgroundMode)
                    core.Resume();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WebView2] Nao foi possivel suspender home: " + ex.Message);
            }
        }

        private void ResumeDoorpiHomeWebView()
        {
            _homeSuspendedForWebApp = false;
            try
            {
                webView?.CoreWebView2?.Resume();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WebView2] Nao foi possivel retomar home: " + ex.Message);
            }
        }

        private void DisposePopupWebView(WebView2? popupView)
        {
            if (popupView == null) return;
            if (_vkbOwnerView == popupView)
            {
                _vkbIsOpen = false;
                _vkbOwnerView = null;
                _vkbHasFocus = false;
            }
            try { popupView.Dispose(); } catch { }
        }

        private void ClosePopupWindowAndDispose()
        {
            var popupWindow = _popupWindow;
            var popupView = _popupWebView;
            _popupWindow = null;
            _popupWebView = null;
            try
            {
                if (popupWindow != null)
                {
                    popupWindow.Content = null;
                    popupWindow.Close();
                }
            }
            catch { }
            DisposePopupWebView(popupView);
        }

        private void CloseWebAppFromBackHold()
        {
            if (_steamGridBrowser != null && _popupWindow != null)
            {
                ClosePopupWindowAndDispose();
                return;
            }
            CloseYouTubeInline();
        }

        private void EnsurePopupVkbControllerFocus()
        {
            var popupView = _popupWebView;
            if (popupView?.CoreWebView2 == null) return;

            try
            {
                // O host já recebeu vkb_opening/vkb_opened. Reenviar a notificação
                // daqui cria um ciclo C# -> JS -> C# que acaba saturando o popup.
                popupView.CoreWebView2.ExecuteScriptAsync(
                    "try{window.__doorpiVkbEnsureFocus?.(false);}catch(e){}");
            }
            catch { }
        }

        private void QueuePopupVkbControllerFocusSync()
        {
            if (_popupWebView?.CoreWebView2 == null) return;

            int[] delays = { 80, 220, 520, 950 };
            foreach (int delay in delays)
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(delay).ConfigureAwait(false);
                    Dispatcher.Invoke(EnsurePopupVkbControllerFocus);
                });
            }
        }

        private void RegisterMediaWebResourceInterception(CoreWebView2 core, bool isYouTube, bool isUtility)
        {
            if (!isYouTube && !isUtility)
                return;

            if (isYouTube)
            {
                // Não faça round-trip pelo processo host para segmentos de áudio e
                // vídeo. Os anúncios do player são removidos na resposta youtubei;
                // interceptar Media apenas atrasa o primeiro carregamento do player.
                CoreWebView2WebResourceContext[] filteredContexts =
                {
                    CoreWebView2WebResourceContext.Document,
                    CoreWebView2WebResourceContext.Stylesheet,
                    CoreWebView2WebResourceContext.Image,
                    CoreWebView2WebResourceContext.Font,
                    CoreWebView2WebResourceContext.Script,
                    CoreWebView2WebResourceContext.XmlHttpRequest,
                    CoreWebView2WebResourceContext.Fetch,
                    CoreWebView2WebResourceContext.TextTrack,
                    CoreWebView2WebResourceContext.EventSource,
                    CoreWebView2WebResourceContext.Manifest,
                    CoreWebView2WebResourceContext.Ping,
                    CoreWebView2WebResourceContext.Other
                };
                foreach (CoreWebView2WebResourceContext context in filteredContexts)
                    core.AddWebResourceRequestedFilter("*", context);
            }
            else
            {
                core.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
            }
            core.WebResourceRequested += YtOnWebResourceRequested;
        }

        private void LogWebViewDiagnostic(string message)
        {
#if !DEBUG
            return;
#else
            try
            {
                string dir = Path.Combine(dataFolder, "logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "webview-diagnostics.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch { }
#endif
        }

        private void LogWebViewSiteDiagnostic(string message)
        {
#if !DEBUG
            return;
#else
            if (!IsWebViewSiteDiagnosticsEnabled())
                return;

            try
            {
                string dir = Path.Combine(dataFolder, "logs");
                Directory.CreateDirectory(dir);
                File.AppendAllText(
                    Path.Combine(dir, "webview-site-diagnostics.log"),
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
            }
            catch { }
#endif
        }

        private static bool IsWebViewSiteDiagnosticsEnabled()
            => string.Equals(
                Environment.GetEnvironmentVariable("DOORPI_WEBVIEW_SITE_DIAGNOSTICS"),
                "1",
                StringComparison.OrdinalIgnoreCase);

        private bool ShouldLogMediaControllerHeartbeat(int milliseconds)
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            long previousTicks = Interlocked.Read(ref _lastMediaControllerHeartbeatLogTicks);
            if (nowTicks - previousTicks < TimeSpan.FromMilliseconds(milliseconds).Ticks)
                return false;

            Interlocked.Exchange(ref _lastMediaControllerHeartbeatLogTicks, nowTicks);
            return true;
        }

        private bool ShouldLogMediaControllerForegroundReject(int milliseconds)
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            long previousTicks = Interlocked.Read(ref _lastMediaControllerForegroundRejectLogTicks);
            if (nowTicks - previousTicks < TimeSpan.FromMilliseconds(milliseconds).Ticks)
                return false;

            Interlocked.Exchange(ref _lastMediaControllerForegroundRejectLogTicks, nowTicks);
            return true;
        }

        private bool ShouldLogMediaControllerState(int milliseconds)
        {
            long nowTicks = DateTime.UtcNow.Ticks;
            long previousTicks = Interlocked.Read(ref _lastMediaControllerStateLogTicks);
            if (nowTicks - previousTicks < TimeSpan.FromMilliseconds(milliseconds).Ticks)
                return false;

            Interlocked.Exchange(ref _lastMediaControllerStateLogTicks, nowTicks);
            return true;
        }

        private void LogMediaControllerDiagnostic(string reason, ushort buttons = 0, ushort previousButtons = 0, string extra = "")
        {
#if !DEBUG
            return;
#else
            try
            {
                string dir = Path.Combine(dataFolder, "logs");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "media-controller.log");

                lock (_mediaControllerLogLock)
                {
                    try
                    {
                        if (File.Exists(path) && new FileInfo(path).Length > 768 * 1024)
                        {
                            string oldPath = Path.Combine(dir, "media-controller.old.log");
                            try { if (File.Exists(oldPath)) File.Delete(oldPath); } catch { }
                            try { File.Move(path, oldPath); } catch { File.WriteAllText(path, ""); }
                        }
                    }
                    catch { }

                    File.AppendAllText(path,
                        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {reason} {BuildMediaControllerStateSnapshot(buttons, previousButtons, extra)}{Environment.NewLine}");
                }
            }
            catch { }
#endif
        }

        private string BuildMediaControllerStateSnapshot(ushort buttons, ushort previousButtons, string extra)
        {
            string foreground = DescribeForegroundForMediaControllerLog();
            string source = "";
            try { source = _ytWebView?.CoreWebView2?.Source ?? ""; } catch { }

            return
                $"btn=0x{buttons:X4} prev=0x{previousButtons:X4} " +
                $"mediaActive={_mediaMouseActive} generic={_isGenericBrowserMode} youtube={_isCurrentSiteYouTube} " +
                $"gameActive={_gameSessionActive} gameMin={_gameIsMinimized} storeSession={_isStoreLauncherSession} " +
                $"vkbOpen={_vkbIsOpen} vkbTarget={_genericBrowserKeyboardTarget} vkbOwner={_vkbOwnerView != null} " +
                $"vkbFocus={_vkbHasFocus} desktopVkb={_desktopVkb != null} webInputValid={_genericBrowserNativeVkbWebInputValid} " +
                $"jsVkbValid={_webJsVkbVisibleValid} jsVkbOpened={_webJsVkbOpenedAtUtc:HH:mm:ss.fff} " +
                $"abortGen={Volatile.Read(ref _mediaMouseAbortGeneration)} uiAccess={Dispatcher.CheckAccess()} " +
                $"foreground=[{foreground}] source={TruncateForLog(source, 220)} extra={TruncateForLog(extra, 360)}";
        }

        private string DescribeForegroundForMediaControllerLog()
        {
            try
            {
                var foreground = GetForegroundWindow();
                if (foreground == IntPtr.Zero)
                    return "hwnd=0";

                GetWindowProcessId(foreground, out var pidRaw);
                string processName = "";
                try
                {
                    if (pidRaw != 0)
                    {
                        using var process = Process.GetProcessById((int)pidRaw);
                        processName = SafeProcessName(process);
                    }
                }
                catch { }

                string className = "";
                string title = "";
                try { className = GetWindowClassName(foreground); } catch { }
                try { title = GetWindowTitle(foreground); } catch { }

                bool own = pidRaw == Environment.ProcessId;
                bool child = false;
                try { child = _mainWindowHandle != IntPtr.Zero && IsChild(_mainWindowHandle, foreground); } catch { }

                return
                    $"hwnd=0x{foreground.ToInt64():X} pid={pidRaw} proc={processName} class={className} " +
                    $"own={own} child={child} shell={foreground == GetShellWindow()} title={TruncateForLog(title, 120)}";
            }
            catch (Exception ex)
            {
                return "foreground-error=" + ex.Message;
            }
        }

        private static string TruncateForLog(string value, int maxLength = 900)
        {
            if (string.IsNullOrEmpty(value)) return "";
            value = value.Replace("\r", "\\r").Replace("\n", "\\n");
            return value.Length <= maxLength ? value : value[..maxLength] + "...";
        }

        private static bool IsInterestingWebViewDiagnosticUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return false;
            string lower = url.ToLowerInvariant();
            return lower.Contains("anime") ||
                   lower.Contains("cloudflare") ||
                   lower.Contains("challenges.cloudflare") ||
                   lower.Contains("turnstile") ||
                   lower.Contains("/cdn-cgi/") ||
                   lower.Contains("cf_clearance") ||
                   lower.Contains("m3u8") ||
                   lower.Contains(".ts") ||
                   lower.Contains("mp4") ||
                   lower.Contains("webm") ||
                   lower.Contains("manifest") ||
                   lower.Contains("player") ||
                   lower.Contains("stream");
        }

        private void LogDevToolsPayload(string source, string payload)
        {
            try
            {
                var node = JsonNode.Parse(payload);

                if (source == "Network.responseReceived")
                {
                    var response = node?["response"];
                    string url = response?["url"]?.ToString() ?? "";
                    int status = response?["status"]?.GetValue<int>() ?? 0;
                    string mime = response?["mimeType"]?.ToString() ?? "";
                    string fromDisk = response?["fromDiskCache"]?.ToString() ?? "";
                    string fromServiceWorker = response?["fromServiceWorker"]?.ToString() ?? "";

                    if (status >= 400 || IsInterestingWebViewDiagnosticUrl(url))
                    {
                        LogWebViewSiteDiagnostic(
                            $"network-response status={status} mime={mime} disk={fromDisk} sw={fromServiceWorker} url={TruncateForLog(url)}");
                    }
                    return;
                }

                if (source == "Network.requestWillBeSent")
                {
                    var request = node?["request"];
                    string url = request?["url"]?.ToString() ?? "";
                    string method = request?["method"]?.ToString() ?? "";
                    string type = node?["type"]?.ToString() ?? "";
                    string documentUrl = node?["documentURL"]?.ToString() ?? "";
                    string initiatorType = node?["initiator"]?["type"]?.ToString() ?? "";

                    if (IsInterestingWebViewDiagnosticUrl(url))
                    {
                        LogWebViewSiteDiagnostic(
                            $"network-request method={method} type={type} initiator={initiatorType} url={TruncateForLog(url)} document={TruncateForLog(documentUrl)}");
                    }
                    return;
                }

                if (source == "Network.loadingFailed")
                {
                    string errorText = node?["errorText"]?.ToString() ?? "";
                    string type = node?["type"]?.ToString() ?? "";
                    string canceled = node?["canceled"]?.ToString() ?? "";
                    string blockedReason = node?["blockedReason"]?.ToString() ?? "";
                    LogWebViewSiteDiagnostic(
                        $"network-failed type={type} canceled={canceled} blocked={blockedReason} error={TruncateForLog(errorText)} payload={TruncateForLog(payload)}");
                    return;
                }

                if (source == "Runtime.consoleAPICalled")
                {
                    string type = node?["type"]?.ToString() ?? "";
                    var args = node?["args"]?.AsArray();
                    string text = "";
                    if (args != null)
                    {
                        text = string.Join(" ", args.Select(arg =>
                            arg?["value"]?.ToString() ??
                            arg?["description"]?.ToString() ??
                            arg?["type"]?.ToString() ??
                            ""));
                    }

                    string lower = text.ToLowerInvariant();
                    if (type is "error" or "warning" ||
                        lower.Contains("cloudflare") ||
                        lower.Contains("turnstile") ||
                        lower.Contains("reconnect") ||
                        lower.Contains("captcha") ||
                        lower.Contains("doorpi-nav") ||
                        lower.Contains("player") ||
                        lower.Contains("network"))
                    {
                        LogWebViewSiteDiagnostic($"console type={type} text={TruncateForLog(text)}");
                    }
                    return;
                }

                if (source == "Log.entryAdded")
                {
                    var entry = node?["entry"];
                    string level = entry?["level"]?.ToString() ?? "";
                    string text = entry?["text"]?.ToString() ?? "";
                    string url = entry?["url"]?.ToString() ?? "";
                    if (level is "error" or "warning" || IsInterestingWebViewDiagnosticUrl(url) || IsInterestingWebViewDiagnosticUrl(text))
                        LogWebViewSiteDiagnostic($"log level={level} text={TruncateForLog(text)} url={TruncateForLog(url)}");
                }
            }
            catch (Exception ex)
            {
                LogWebViewSiteDiagnostic($"{source}: failed-to-parse payload={TruncateForLog(payload)} error={ex.Message}");
            }
        }

        private async Task AttachMediaWebViewDiagnosticsAsync(
            CoreWebView2 core,
            string initialUrl,
            string appName,
            bool isGenericBrowser,
            bool isYouTube,
            bool isUtility)
        {
#if !DEBUG
            await Task.CompletedTask;
            return;
#else
            if (!IsWebViewSiteDiagnosticsEnabled())
                return;

            try
            {
                LogWebViewSiteDiagnostic(
                    $"session-start app={TruncateForLog(appName, 120)} url={TruncateForLog(initialUrl)} generic={isGenericBrowser} youtube={isYouTube} utility={isUtility}");

                core.WebResourceResponseReceived += async (_, e) =>
                {
                    try
                    {
                        string uri = e.Request?.Uri ?? "";
                        int status = e.Response?.StatusCode ?? 0;
                        string reason = e.Response?.ReasonPhrase ?? "";
                        if (status >= 400 || IsInterestingWebViewDiagnosticUrl(uri))
                            LogWebViewSiteDiagnostic($"response-received status={status} reason={reason} url={TruncateForLog(uri)}");
                    }
                    catch (Exception ex)
                    {
                        LogWebViewSiteDiagnostic("response-received-handler-error: " + ex.Message);
                    }
                    await Task.CompletedTask;
                };

                await core.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
                await core.CallDevToolsProtocolMethodAsync("Runtime.enable", "{}");
                await core.CallDevToolsProtocolMethodAsync("Log.enable", "{}");

                var networkResponse = core.GetDevToolsProtocolEventReceiver("Network.responseReceived");
                networkResponse.DevToolsProtocolEventReceived += (_, e) =>
                    LogDevToolsPayload("Network.responseReceived", e.ParameterObjectAsJson);

                var networkRequest = core.GetDevToolsProtocolEventReceiver("Network.requestWillBeSent");
                networkRequest.DevToolsProtocolEventReceived += (_, e) =>
                    LogDevToolsPayload("Network.requestWillBeSent", e.ParameterObjectAsJson);

                var networkFailed = core.GetDevToolsProtocolEventReceiver("Network.loadingFailed");
                networkFailed.DevToolsProtocolEventReceived += (_, e) =>
                    LogDevToolsPayload("Network.loadingFailed", e.ParameterObjectAsJson);

                var console = core.GetDevToolsProtocolEventReceiver("Runtime.consoleAPICalled");
                console.DevToolsProtocolEventReceived += (_, e) =>
                    LogDevToolsPayload("Runtime.consoleAPICalled", e.ParameterObjectAsJson);

                var log = core.GetDevToolsProtocolEventReceiver("Log.entryAdded");
                log.DevToolsProtocolEventReceived += (_, e) =>
                    LogDevToolsPayload("Log.entryAdded", e.ParameterObjectAsJson);
            }
            catch (Exception ex)
            {
                LogWebViewSiteDiagnostic("diagnostics-attach-failed: " + ex.Message);
            }
#endif
        }

        [Conditional("DEBUG")]
        private void LogWebViewProcessSnapshot(string reason, CoreWebView2? core = null)
        {
            try
            {
                core ??= _ytWebView?.CoreWebView2;
                if (core == null)
                {
                    LogWebViewDiagnostic($"{reason}: CoreWebView2 indisponivel.");
                    return;
                }

                var infos = core.Environment.GetProcessInfos()
                    .Select(info =>
                    {
                        string proc = "";
                        try
                        {
                            using var process = Process.GetProcessById(info.ProcessId);
                            proc = $"{process.ProcessName} cpu={process.TotalProcessorTime.TotalMilliseconds:0}ms";
                        }
                        catch { proc = "processo indisponivel"; }
                        return $"{info.Kind}:{info.ProcessId}:{proc}";
                    });

                LogWebViewDiagnostic($"{reason}: {string.Join(" | ", infos)}");
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic($"{reason}: falha ao obter processos: {ex.Message}");
            }
        }

        private ProcessPriorityClass ResolveWebViewProcessPriority(string defaultMode)
        {
            string mode = (Environment.GetEnvironmentVariable("DOORPI_WEBVIEW_PROCESS_PRIORITY") ?? defaultMode)
                .Trim()
                .ToLowerInvariant();

            return mode switch
            {
                "normal" => ProcessPriorityClass.Normal,
                "idle" => ProcessPriorityClass.Idle,
                "low" => ProcessPriorityClass.Idle,
                "abovenormal" => ProcessPriorityClass.AboveNormal,
                _ => ProcessPriorityClass.BelowNormal
            };
        }

        private void QueueWebViewProcessPriorityNormalization(CoreWebView2? core, string reason, string defaultMode = "belownormal")
        {
            if (core == null) return;
            string mode = (Environment.GetEnvironmentVariable("DOORPI_WEBVIEW_PROCESS_PRIORITY") ?? defaultMode)
                .Trim()
                .ToLowerInvariant();
            if (mode is "off" or "disabled")
                return;

            long nowTicks = DateTime.UtcNow.Ticks;
            long lastTicks = Interlocked.Read(ref _lastWebViewPriorityNormalizationUtcTicks);
            if (nowTicks - lastTicks < TimeSpan.FromSeconds(1).Ticks)
                return;
            Interlocked.Exchange(ref _lastWebViewPriorityNormalizationUtcTicks, nowTicks);

            List<int> processIds;
            try
            {
                processIds = core.Environment.GetProcessInfos()
                    .Select(info => info.ProcessId)
                    .Where(pid => pid > 0 && pid != Environment.ProcessId)
                    .Distinct()
                    .ToList();
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (InvalidOperationException)
            {
                return;
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic($"priority-snapshot-failed reason={reason}: {ex.Message}");
                return;
            }

            if (processIds.Count == 0)
                return;

            _ = Task.Run(async () =>
            {
                foreach (int delay in new[] { 150, 900, 2500, 6500 })
                {
                    await Task.Delay(delay).ConfigureAwait(false);
                    NormalizeWebViewProcessPriority(processIds, reason, defaultMode);
                }
            });
        }

        private void NormalizeWebViewProcessPriority(IReadOnlyCollection<int> processIds, string reason, string defaultMode)
        {
            try
            {
                var targetPriority = ResolveWebViewProcessPriority(defaultMode);
                int changed = 0;

                foreach (int processId in processIds)
                {
                    try
                    {
                        using var process = Process.GetProcessById(processId);
                        if (process.HasExited || process.Id == Environment.ProcessId) continue;
                        if (process.PriorityClass != targetPriority)
                        {
                            process.PriorityClass = targetPriority;
                            changed++;
                        }
                    }
                    catch { }
                }

                if (changed > 0)
                    LogWebViewDiagnostic($"priority-normalized reason={reason} priority={targetPriority} changed={changed}");
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic($"priority-normalize-failed reason={reason}: {ex.Message}");
            }
        }

        private void MarkCurrentWebViewControllerInputIntent()
        {
            var view = _popupWebView ?? _ytWebView;
            if (view == null) return;

            Task<string>? markerTask = null;
            Dispatcher.Invoke(() =>
            {
                try { markerTask = view.CoreWebView2?.ExecuteScriptAsync("try{window.__doorpiMarkVkbControllerIntent?.();}catch(e){}"); }
                catch { }
            });
            try { markerTask?.Wait(180); } catch { }
        }

        private async void LaunchMediaApp(string url, string appType)
        {
            try
            {
                if (appType == "webview" || appType == "browser")
                {
                    bool isYouTube = IsDoorpiYouTubeTvUrl(url);
                    await OpenWebViewInlineAsync(url, isYouTube);
                }
                else { OpenInBrowser(url); }
            }
            catch (Exception ex) { Debug.WriteLine($"[LaunchMediaApp] Erro: {ex.Message}"); }
        }

        private void ScheduleYouTubeCursorParking(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            _ = Task.Run(async () =>
            {
                try
                {
                    int previousDelay = 0;
                    foreach (int delay in new[] { 120, 400, 900, 1700 })
                    {
                        await Task.Delay(delay - previousDelay).ConfigureAwait(false);
                        previousDelay = delay;
                        Dispatcher.Invoke(() =>
                        {
                            if (!_isCurrentSiteYouTube || _webAppWindow == null ||
                                _webAppWindow.WindowState == WindowState.Minimized ||
                                Interlocked.Read(ref _activeWebAppWindowHandleValue) != hwnd.ToInt64() ||
                                GetForegroundWindow() != hwnd || !IsWindow(hwnd))
                                return;

                            if (!IsSystemCursorHidden()) EnsureCursorHidden();
                            _mainScreenMouseVisible = false;
                            ParkCursorAtPrimaryScreenBottomLeft();
                        });
                    }
                }
                catch { }
            });
        }

        private void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            LogWebViewSiteDiagnostic(
                $"new-window uri={TruncateForLog(e.Uri ?? "")} generic={_isGenericBrowserMode} loading={_webAppLoadingActive} source={TruncateForLog(_ytWebView?.CoreWebView2?.Source ?? "")}");

            if (_isGenericBrowserMode)
            {
                if (!string.IsNullOrWhiteSpace(e.Uri))
                    NavigateGenericBrowserActiveTab(e.Uri, closeExtensionPopup: false);
                return;
            }

            if (_webAppLoadingActive)
            {
                Debug.WriteLine("[WebAppLoading] Janela nova bloqueada durante carregamento inicial: " + (e.Uri ?? "-"));
                return;
            }

            var deferral = e.GetDeferral();

            Dispatcher.Invoke(async () =>
            {
                bool keepPopupBehindLoading = _webAppLoadingActive;
                ClosePopupWindowAndDispose();
                var mainView = _ytWebView ?? throw new InvalidOperationException("A WebView principal foi encerrada.");
                var steamGridBrowser = _steamGridBrowser;
                long steamGridPopupGeneration = steamGridBrowser == null ? 0 : ++steamGridBrowser.PopupGeneration;
                long keyPageRevisionBeforePopup = steamGridBrowser?.Navigation.KeyPageRevision ?? 0;

                // Definimos o Owner para que o Windows saiba para quem deve devolver o foco após fecharmos.
                var popupWindow = new Window
                {
                    Title = "Login",
                    Width = Math.Max(600, Math.Min(SystemParameters.WorkArea.Width - 48, 1500)),
                    Height = Math.Max(720, Math.Min(SystemParameters.WorkArea.Height - 48, 860)),
                    WindowStartupLocation = WindowStartupLocation.CenterScreen,
                    Topmost = true,
                    Owner = _webAppWindow ?? this,
                    ShowInTaskbar = false
                };
                _popupWindow = popupWindow;

                if (keepPopupBehindLoading)
                {
                    popupWindow.Width = 1;
                    popupWindow.Height = 1;
                    popupWindow.Left = -32000;
                    popupWindow.Top = -32000;
                    popupWindow.Opacity = 0;
                    popupWindow.ShowActivated = false;
                    popupWindow.Topmost = false;
                }

                var popupView = new WebView2();
                _popupWebView = popupView;
                popupWindow.Content = popupView;

                popupWindow.Closed += (s, _) =>
                {
                    if (ReferenceEquals(_popupWindow, popupWindow))
                    {
                        _popupWebView = null;
                        _popupWindow = null;
                        DisposePopupWebView(popupView);
                    }

                    // Restaura o foco explicitamente sem matar a sessão ativa
                    Dispatcher.InvokeAsync(() => {
                        if (_popupWindow != null) return;
                        if (steamGridBrowser != null)
                        {
                            if (IsCurrentSteamGridBrowser(steamGridBrowser) && ReferenceEquals(mainView, _ytWebView))
                            {
                                ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
                                HideWebAppCloseHoldOverlay();
                                if (!IsActive) Activate();
                                mainView.Focus();
                            }
                            return;
                        }
                        if (_webAppWindow != null && _webAppWindow.WindowState != WindowState.Minimized)
                        {
                            // Cenário 1: App de mídia em janela própria
                            _webAppWindow.Activate();
                            _ytWebView?.Focus();
                        }
                        else if (_ytWebView != null && _ytWebView.Visibility == Visibility.Visible)
                        {
                            // Cenário 2: Utilitário Inline (SteamGridDB, Chrome Store, etc) ainda aberto.
                            // Apenas focamos nele. NÃO chamamos o ForceFocus() para não esconder o mouse nem voltar a música.
                            this.Activate();
                            _ytWebView.Focus();
                        }
                        else
                        {
                            // Cenário 3: Nenhum WebApp ativo
                            this.Activate();
                            this.ForceFocus();
                        }
                    });
                };

                popupWindow.Show();
                if (!keepPopupBehindLoading)
                    popupWindow.Activate();

                var env = _activeMediaWebViewEnvironment ?? mainView.CoreWebView2.Environment;
                var permissionContext = CloneWebPermissionContext(sender as CoreWebView2 ?? mainView.CoreWebView2, popupWindow);
                await EnsureWebViewWithProfileAsync(
                    popupView,
                    env,
                    _activeMediaWebViewProfileName);

                var popupCore = popupView.CoreWebView2;
                if (steamGridBrowser == null)
                    await popupCore.AddScriptToExecuteOnDocumentCreatedAsync("window.name = 'doorpi_popup';");
                if (!_isGenericBrowserMode && CanTrackRegisteredMediaWebApp(_currentWebAppUrl ?? ""))
                    await InjectNativeMediaActivityTrackerAsync(popupCore);
                try
                {
                    var popupTrackingLevel = mainView.CoreWebView2.Profile.PreferredTrackingPreventionLevel;
                    popupCore.Profile.PreferredTrackingPreventionLevel = popupTrackingLevel;
                    LogWebViewSiteDiagnostic($"popup-tracking-prevention level={popupTrackingLevel} uri={TruncateForLog(e.Uri ?? "")}");
                }
                catch { }
                popupCore.Settings.UserAgent = await BuildBrandedUserAgentAsync(popupCore);
                ApplyProductionWebViewSettings(popupCore, allowDefaultContextMenus: true);
                await ConfigureWebPermissionsAsync(popupCore, permissionContext);


                popupCore.DocumentTitleChanged += (s, _) =>
                { if (ReferenceEquals(popupWindow, _popupWindow)) popupWindow.Title = popupCore.DocumentTitle; };

                var popupNavigation = steamGridBrowser == null ? null : new SteamGridNavigation();
                if (popupNavigation != null)
                {
                    popupView.ZoomFactor = 1.35;
                    popupNavigation.ObserveNavigation(e.Uri, e.IsUserInitiated);
                    popupCore.NavigationStarting += (_, args) => popupNavigation.ObserveNavigation(args.Uri, args.IsUserInitiated);
                }
                bool popupCloseQueued = false;
                bool QueueSteamGridPopupClose(bool finishedBySite = false)
                {
                    if (steamGridBrowser == null || !IsCurrentSteamGridBrowser(steamGridBrowser) ||
                        !ReferenceEquals(popupWindow, _popupWindow)) return false;
                    if (popupCloseQueued) return true;
                    bool returnToKeyPage = popupNavigation?.ShouldReturnFromPopup(popupCore.Source, finishedBySite) == true;
                    if (!returnToKeyPage && !finishedBySite) return false;

                    popupCloseQueued = true;
                    // Let window.close() and the opener callback finish before destroying the popup view.
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (!ReferenceEquals(popupWindow, _popupWindow)) return;
                        ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
                        popupWindow.Close();
                        if (!returnToKeyPage || !IsCurrentSteamGridBrowser(steamGridBrowser) ||
                            !ReferenceEquals(mainView, _ytWebView)) return;
                        _ = ReturnToSteamGridKeyAfterPopupAsync(steamGridBrowser, steamGridPopupGeneration, keyPageRevisionBeforePopup);
                    }, System.Windows.Threading.DispatcherPriority.Background);
                    return true;
                }

                popupCore.WebMessageReceived += YtOnWebMessageReceived;
                popupCore.WindowCloseRequested += (s, _) =>
                {
                    if (!QueueSteamGridPopupClose(finishedBySite: true)) popupWindow.Close();
                };
                if (steamGridBrowser != null)
                    popupCore.SourceChanged += (_, args) =>
                    {
                        if (!args.IsNewDocument) QueueSteamGridPopupClose();
                    };

                popupCore.NavigationCompleted += async (s, args) =>
                {
                    if (!ReferenceEquals(popupView, _popupWebView)) return;
                    // Mesma proteção para o popup: reseta VKB se a página navegou com ele aberto
                    if (_vkbOwnerView == _popupWebView)
                    {
                        _vkbIsOpen = false;
                        _vkbOwnerView = null;
                        _vkbHasFocus = false;
                    }

                    var popup = _popupWebView;
                    var yt = _ytWebView;
                    if (popup == null) return;
                    if (args.IsSuccess && QueueSteamGridPopupClose()) return;

                    if (!keepPopupBehindLoading)
                    {
                        popup.Focus();
                        _ = popup.CoreWebView2.ExecuteScriptAsync("window.focus();");
                    }
                    QueuePopupVkbControllerFocusSync();
                    if (steamGridBrowser != null) return;
                    try
                    {
                        string currentUrl = popup.CoreWebView2.Source;
                        if (yt == null) return;
                        var mainUri = new Uri(yt.CoreWebView2.Source);
                        var popupUri = new Uri(currentUrl);
                        if (popupUri.Host.Contains(mainUri.Host.Replace("www.", "")) && !currentUrl.Contains("google.com"))
                        {
                            await Task.Delay(2000);
                            if (_popupWindow != null) { _popupWindow.Close(); yt.CoreWebView2.Reload(); }
                        }
                    }
                    catch { }
                };

                await YtInjectGenericSiteAsync(popupCore);

                if (ReferenceEquals(popupWindow, _popupWindow)) e.NewWindow = popupCore;
                deferral.Complete();

                if (!keepPopupBehindLoading)
                {
                    await Task.Delay(200);
                    if (ReferenceEquals(popupView, _popupWebView)) popupView.Focus();
                }
            });
        }

        // ── Extensões Chrome ──────────────────────────────────────────────────
        private async Task LoadExtensionsAsync(CoreWebView2 cw)
        {
            var desiredExtensions = LoadBrowserExtensions()
                .Where(extension => !string.IsNullOrWhiteSpace(extension.InstalledPath) &&
                                    Directory.Exists(extension.InstalledPath))
                .ToList();
            var installedExtensions = (await cw.Profile.GetBrowserExtensionsAsync()).ToList();
            var desiredIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool desiredSetResolved = true;

            foreach (var extension in desiredExtensions)
            {
                try
                {
                    string manifestPath = ResolveExtensionManifestPath(extension);
                    if (string.IsNullOrWhiteSpace(manifestPath))
                        throw new FileNotFoundException("manifest.json não encontrado.", extension.InstalledPath);

                    string loadPath = Path.GetDirectoryName(manifestPath)!;
                    var loadedExtension = await cw.Profile.AddBrowserExtensionAsync(loadPath);
                    desiredIds.Add(loadedExtension.Id);
                    RememberLoadedExtensionId(extension.InstalledPath, loadedExtension.Id);
                    RememberLoadedExtensionId(loadPath, loadedExtension.Id);
                    Debug.WriteLine($"[Extension] Carregada: {extension.Name} ({loadedExtension.Id})");
                }
                catch (Exception ex)
                {
                    desiredSetResolved = false;
                    Debug.WriteLine($"[Extension] Falha: {extension.Name} — {ex.Message}");
                }
            }

            if (!desiredSetResolved) return;
            foreach (var installed in installedExtensions)
            {
                if (desiredIds.Contains(installed.Id)) continue;
                try
                {
                    await installed.RemoveAsync();
                    Debug.WriteLine($"[Extension] Removida do perfil: {installed.Name} ({installed.Id})");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Extension] Falha ao remover {installed.Id}: {ex.Message}");
                }
            }
        }
        private static async Task LoadEasyListAsync()
        {
            try
            {
                if (File.Exists(EasyListCachePath))
                {
                    ParseEasyList(await File.ReadAllTextAsync(EasyListCachePath));
                    if (_easyListDomains.Count > 0)
                    {
                        if ((DateTime.Now - File.GetLastWriteTime(EasyListCachePath)).TotalHours > 24)
                            _ = RefreshEasyListAsync();
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[EasyList] Cache indisponível: " + ex.Message);
            }
            await RefreshEasyListAsync();
        }

        private static async Task RefreshEasyListAsync()
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
                string content = await http.GetStringAsync("https://raw.githubusercontent.com/easylist/easylist/master/easylist.txt");
                ParseEasyList(content);
                Directory.CreateDirectory(Path.GetDirectoryName(EasyListCachePath)!);
                await File.WriteAllTextAsync(EasyListCachePath, content);
            }
            catch (Exception ex) { Debug.WriteLine("[EasyList] Atualização indisponível: " + ex.Message); }
        }

        private static void ParseEasyList(string content)
        {
            var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using var reader = new StringReader(content);
            while (reader.ReadLine() is string rawLine)
            {
                var line = rawLine.Trim();

                // Ignora comentários, cabeçalhos, filtros cosméticos e exceções
                if (line.Length == 0 || line[0] == '!' || line[0] == '[') continue;
                if (line.Contains("##") || line.Contains("#@#") || line.Contains("#?#")) continue;
                if (line.StartsWith("@@")) continue;

                // Só regras de domínio simples: ||exemplo.com^
                if (!line.StartsWith("||")) continue;

                var domain = line[2..];

                // Remove opções ($third-party, etc.)
                int dollar = domain.IndexOf('$');
                if (dollar >= 0) domain = domain[..dollar];

                domain = domain.TrimEnd('^', '/', ' ');

                // Só aceita domínios puros (sem wildcards ou caminhos)
                if (domain.Length > 0 && !domain.Contains('/') && !domain.Contains('*'))
                    domains.Add(domain);
            }
            if (domains.Count == 0) throw new InvalidDataException("EasyList sem regras de domínio.");
            _easyListDomains = domains;
        }

        private static bool IsBlockedByEasyList(string url)
        {
            if (_easyListDomains.Count == 0) return false;
            try
            {
                var host = new Uri(url).Host;
                if (_easyListDomains.Contains(host)) return true;

                // Checa domínios pai (sub.exemplo.com → exemplo.com)
                var parts = host.Split('.');
                for (int i = 1; i < parts.Length - 1; i++)
                {
                    if (_easyListDomains.Contains(string.Join('.', parts[i..]))) return true;
                }
                return false;
            }
            catch { return false; }
        }

        private async Task YtInjectGenericSiteAsync(CoreWebView2 cw, bool useNativeDoorpiKeyboard = false)
        {
            string script = $@"
(function() {{
    if (window.__doorpiGenericInjected) return;
    window.__doorpiGenericInjected = true;
    const __doorpiHost = String(location.hostname || '').toLowerCase();
    const __doorpiIsPrimeVideoHost =
        __doorpiHost === 'primevideo.com' ||
        __doorpiHost.endsWith('.primevideo.com') ||
        __doorpiHost === 'amazon.com' ||
        __doorpiHost.endsWith('.amazon.com') ||
        __doorpiHost.includes('amazonvideo.com');

    // ── FIX: ANTI-CRASH PARA PRIME VIDEO ─────────────────────────────────────
    if (__doorpiIsPrimeVideoHost) {{
    try {{
        if (window.chrome && window.chrome.webview) {{
            delete window.chrome.webview.hostObjects;
            Object.defineProperty(window.chrome.webview, 'hostObjects', {{
                value: {{ 
                    sync: new Proxy({{}}, {{ get: () => undefined }}), 
                    async: new Proxy({{}}, {{ get: () => undefined }})
                }},
                configurable: true, writable: true
            }});
        }}
    }} catch(e) {{}}
    try {{
        const _safeQue = [];
        _safeQue.push = function(fn) {{
            try {{ if (typeof fn === 'function') fn(); }} catch(_) {{}}
        }};
        if (!window.ramp) {{
            window.ramp = {{ que: _safeQue, addTag: function(){{}} }};
        }} else {{
            window.ramp.que = _safeQue;
        }}
    }} catch(e) {{}}
    }}
    // ── 3. TOAST ──────────────────────────────────────────────────────────────
    function showConsoleToast(title, sub) {{
        if (!document.getElementById('doorpi-toast-style')) {{
            const s = document.createElement('style');
            s.id = 'doorpi-toast-style';
            s.textContent = `
                .console-toast{{position:fixed;top:40px;left:50%;
                    transform:translateX(-50%) translateY(-20px);
                    background:rgba(7,7,26,0.96);backdrop-filter:blur(25px);
                    border:1px solid rgba(255,255,255,0.12);border-radius:14px;
                    padding:14px 28px;display:flex;align-items:center;gap:18px;
                    box-shadow:0 15px 45px rgba(0,0,0,0.7);z-index:2147483647;
                    opacity:0;transition:all 0.5s cubic-bezier(0.16,1,0.3,1);
                    font-family:'Outfit',sans-serif;min-width:320px;}}
                .console-toast.visible{{transform:translateX(-50%) translateY(0);opacity:1;}}
                .toast-icon{{width:40px;height:40px;background:#0078d4;border-radius:50%;
                    display:flex;align-items:center;justify-content:center;font-size:20px;color:white;
                    box-shadow:0 0 15px rgba(0,120,212,0.4);}}
                .toast-content{{display:flex;flex-direction:column;gap:2px;}}
                .toast-title{{color:white;font-weight:700;font-size:16px;letter-spacing:0.5px;}}
                .toast-sub{{color:rgba(255,255,255,0.45);font-size:13px;}}`;
            document.head.appendChild(s);
        }}
        const toast = document.createElement('div');
        toast.className = 'console-toast';
        const icon = Object.assign(document.createElement('div'), {{ className:'toast-icon', textContent:'✓' }});
        const cDiv = document.createElement('div'); cDiv.className = 'toast-content';
        cDiv.append(
            Object.assign(document.createElement('span'), {{ className:'toast-title', textContent:title }}),
            Object.assign(document.createElement('span'), {{ className:'toast-sub',   textContent:sub }})
        );
        toast.append(icon, cDiv);
        document.body.appendChild(toast);
        requestAnimationFrame(() => toast.classList.add('visible'));
    }}

    // ── 4. FECHAR COM ESC ────────────────────────────────────────────────────
    window.addEventListener('keydown', function(e) {{
        if (e.key !== 'Escape' && e.key !== 'Home') return;
        if (e.__doorpiSyntheticEsc) return;
        try {{ e.preventDefault(); e.stopImmediatePropagation(); }} catch(_) {{}}
        if (e.key === 'Escape' && window._vkbIsOpen) {{ _vkbClose(); return; }}
        try {{ window.chrome.webview.postMessage(e.key === 'Home' ? 'web_keyboard_home' : 'web_keyboard_back_down'); }} catch(_) {{}}
    }}, true);
    window.addEventListener('keyup', function(e) {{
        if (e.key !== 'Escape') return;
        if (e.__doorpiSyntheticEsc) return;
        try {{ e.preventDefault(); e.stopImmediatePropagation(); }} catch(_) {{}}
        try {{ window.chrome.webview.postMessage('web_keyboard_back_up'); }} catch(_) {{}}
    }}, true);

    // ── 5. BOTÃO CHROME WEB STORE ────────────────────────────────────────────
    function injectChromeWebStoreBtn() {{
        if (location.hostname !== 'chromewebstore.google.com') return;

        let btn = document.getElementById('doorpi-ext-btn');
        let positionAnchored = false;
        let lastRenderedState = null;
        let detailPageEnteredAt = 0;
        let cachedInstallButton = null;
        let checkStateTimer = 0;
        let lastPromoScanAt = 0;

        function isDetailPage() {{ return location.href.includes('chromewebstore.google.com/detail/'); }}
        function getExtId() {{ return (location.href.match(/\/detail\/[^/]+\/([a-z]{{32}})/) || [])[1] || null; }}

        function findInstallButton() {{
            if (cachedInstallButton?.isConnected) return cachedInstallButton;
            cachedInstallButton = null;
            const installLabels = [
                'add to chrome', 'remove from chrome', 'use in chrome',
                'adicionar ao chrome', 'remover do chrome', 'usar no chrome',
                'añadir a chrome', 'eliminar de chrome', 'usar en chrome'
            ];
            const isInstallButton = (b) => {{
                const text = (b.textContent || b.getAttribute('aria-label') || '').trim().toLowerCase();
                const rect = b.getBoundingClientRect();
                return installLabels.some(label => text.includes(label)) && rect.width > 80 && rect.height > 24;
            }};
            for (const b of document.querySelectorAll('button')) {{
                if (b.id === 'doorpi-ext-btn') continue;
                if (isInstallButton(b)) {{ cachedInstallButton = b; return b; }}
            }}
            for (const host of document.querySelectorAll('*')) {{
                if (!host.shadowRoot) continue;
                for (const b of host.shadowRoot.querySelectorAll('button')) {{
                    if (b.id === 'doorpi-ext-btn') continue;
                    if (isInstallButton(b)) {{ cachedInstallButton = b; return b; }}
                }}
            }}
            return null;
        }}

        function dismissChromePromos(force = false) {{
            const now = Date.now();
            if (!force && now - lastPromoScanAt < 4000) return;
            lastPromoScanAt = now;
            const promoTerms = ['download chrome', 'get chrome', 'use chrome', 'baixe o chrome', 'usar o chrome', 'use o chrome'];
            const roots = [document];
            for (let i = 0; i < roots.length; i++) {{
                for (const host of roots[i].querySelectorAll('*')) {{
                    if (host.shadowRoot && !roots.includes(host.shadowRoot)) roots.push(host.shadowRoot);
                }}
            }}

            const hide = (element) => {{
                if (!element || element.id === 'doorpi-ext-btn') return;
                element.style.setProperty('display', 'none', 'important');
                element.setAttribute('aria-hidden', 'true');
            }};

            for (const root of roots) {{
                for (const promo of root.querySelectorAll('[aria-labelledby~=promo-header]'))
                    hide(promo.closest('[role=dialog], [aria-modal=true], [popover], dialog') || promo);
                const promoHeader = root.querySelector('#promo-header');
                if (promoHeader) hide(promoHeader.closest('[role=dialog], [aria-modal=true], [popover], dialog') || promoHeader.parentElement);

                for (const dialog of root.querySelectorAll('[role=dialog], [aria-modal=true]')) {{
                    if (dialog.id === 'doorpi-ext-btn') continue;
                    const text = (dialog.textContent || '').trim().toLowerCase();
                    if (text.includes('chrome') && promoTerms.some(term => text.includes(term))) hide(dialog);
                }}
            }}
        }}

        function applyButtonBase() {{
            if (btn.dataset.doorpiStyled === 'true') return;
            btn.style.cssText = 'align-items:center;gap:11px;padding:11px 18px 11px 14px;' +
                'border-radius:12px;' +
                'color:rgba(255,255,255,0.88);font-family:Outfit,sans-serif;font-size:13px;' +
                'transition:background .15s,border-color .15s;outline:none;box-sizing:border-box;' +
                'z-index:2147483646;position:fixed;';
            btn.dataset.doorpiStyled = 'true';
        }}

        function anchorTo(target) {{
            const rect = target.getBoundingClientRect();
            if (rect.width <= 80 || rect.height <= 24) return false;
            applyButtonBase();
            btn.style.top = rect.top + 'px';
            btn.style.left = rect.left + 'px';
            btn.style.right = 'auto';
            btn.style.width = rect.width + 'px';
            btn.style.minHeight = rect.height + 'px';
            return true;
        }}

        function buildInitialBtn() {{
            if (btn) return;
            btn = document.createElement('button');
            btn.id = 'doorpi-ext-btn';
            btn.style.display = 'none';
            document.body.appendChild(btn);
        }}

        function ensureStoreCloseButton() {{
            let closeBtn = document.getElementById('doorpi-cws-close');
            closeBtn?.remove();
        }}

        function updateBtnContent(forceUpdate = false) {{
            if (!btn) return;
            const extId = getExtId();
            const isInstalled = extId !== null && _installedExtIds.has(extId);
            
            const currentState = extId + '_' + isInstalled;
            if (!forceUpdate && lastRenderedState === currentState) return; 
            lastRenderedState = currentState;

            btn.style.background = isInstalled ? 'rgba(15,60,35,0.88)' : 'rgba(8,8,24,0.88)';
            btn.style.border = isInstalled ? '1px solid rgba(60,200,100,0.35)' : '1px solid rgba(255,255,255,0.15)';
            btn.style.cursor = isInstalled ? 'default' : 'pointer';

            while (btn.firstChild) {{
                btn.removeChild(btn.firstChild);
            }}

            const titleSpan = Object.assign(document.createElement('span'), {{
                style: 'display:block;font-weight:700;font-size:13px;' +
                       (isInstalled ? 'color:rgba(120,230,160,0.92)' : 'color:rgba(255,255,255,0.92)'),
                textContent: isInstalled ? '{_extInstalledTitle}' : '{_extBtnTitle}'
            }});
            const subSpan = Object.assign(document.createElement('span'), {{
                style: 'display:block;font-size:11px;color:rgba(255,255,255,0.38);margin-top:2px',
                textContent: isInstalled ? '{_extInstalledSub}' : '{_extBtnSub}'
            }});

            const textWrap = document.createElement('span');
            textWrap.style.cssText = 'flex:1;text-align:left;line-height:1.35;pointer-events:none';
            textWrap.append(titleSpan, subSpan);
            btn.appendChild(textWrap);

            if (!isInstalled) {{
                btn.onclick = () => {{
                    const cleanText = value => String(value || '').replace(/\s+/g, ' ').trim();
                    const normalizeTitle = value => cleanText(value)
                        .replace(/\s*[-|]\s*Chrome Web Store.*$/i, '')
                        .trim();
                    const isGenericTitle = value => {{
                        const normalized = cleanText(value).toLocaleLowerCase();
                        return !normalized || normalized === 'chrome web store' ||
                            normalized === 'chrome web store - extensÃµes' ||
                            normalized === 'chrome web store - extensions' ||
                            normalized === 'extensÃµes' || normalized === 'extensions';
                    }};
                    const extensionId = getExtId();
                    const pathParts = location.pathname.split('/').filter(Boolean);
                    const idIndex = pathParts.findIndex(part =>
                        part.toLocaleLowerCase() === String(extensionId || '').toLocaleLowerCase());
                    const slug = idIndex > 0 ? decodeURIComponent(pathParts[idIndex - 1]) : '';
                    const slugTitle = slug.split('-').filter(Boolean)
                        .map(word => word.charAt(0).toLocaleUpperCase() + word.slice(1)).join(' ');
                    const titleCandidates = [
                        normalizeTitle(document.title),
                        ...Array.from(document.querySelectorAll('h1'))
                            .map(node => normalizeTitle(node.textContent)),
                        normalizeTitle(document.querySelector('meta[property=""og:title""]')?.content),
                        slugTitle,
                        ...Array.from(document.querySelectorAll('h2'))
                            .map(node => normalizeTitle(node.textContent))
                    ];
                    const pageTitle = titleCandidates.find(value => !isGenericTitle(value)) ||
                        slugTitle || 'ExtensÃ£o selecionada';
                    const iconCandidates = Array.from(document.images).filter(image => {{
                        const source = image.currentSrc || image.src || '';
                        const width = image.naturalWidth || image.width || 0;
                        const height = image.naturalHeight || image.height || 0;
                        const label = cleanText(image.alt || image.title).toLocaleLowerCase();
                        return /googleusercontent\.com/i.test(source) &&
                            !label.includes('chrome web store') && width >= 48 && height >= 48 &&
                            Math.abs(width - height) <= Math.max(width, height) * .16;
                    }});
                    const namedIcon = iconCandidates.find(image =>
                        cleanText(image.alt || image.title).toLocaleLowerCase()
                            .includes(pageTitle.toLocaleLowerCase()));
                    const extensionIcon = namedIcon || iconCandidates[0];
                    const extension = {{
                        url: location.href,
                        name: pageTitle,
                        description: cleanText(document.querySelector('[itemprop=""description""]')?.textContent) ||
                                     document.querySelector('meta[property=""og:description""]')?.content ||
                                     document.querySelector('meta[name=""description""]')?.content || '',
                        imageUrl: extensionIcon?.currentSrc || extensionIcon?.src || ''
                    }};
                    window.chrome.webview.postMessage(
                        'auto_install_extension_json:' + encodeURIComponent(JSON.stringify(extension)));
                    showConsoleToast('{_extToastTitle}', '{_extToastSub}');
                    setTimeout(() => window.chrome.webview.postMessage('close_app'), 1800);
                }};
            }} else {{
                btn.onclick = null;
            }}
        }}

        function checkState(forceUpdate = false) {{
            if (window._vkbIsOpen) return;
            ensureStoreCloseButton();
            if (!isDetailPage()) {{
                if (btn && btn.style.display !== 'none') btn.style.display = 'none';
                detailPageEnteredAt = 0;
                cachedInstallButton = null;
                return;
            }}

            dismissChromePromos(forceUpdate);
            if (!detailPageEnteredAt) detailPageEnteredAt = Date.now();
            const target = findInstallButton();
            if (target) {{
                positionAnchored = anchorTo(target);
            }} else if (!positionAnchored && Date.now() - detailPageEnteredAt > 5000) {{
                applyButtonBase();
                btn.style.top = '50px';
                btn.style.right = '5vw';
                btn.style.left = 'auto';
                btn.style.width = '280px';
                positionAnchored = true;
            }}

            if (positionAnchored) {{
                if (btn.style.display !== 'flex') btn.style.display = 'flex';
                updateBtnContent(forceUpdate);
            }}
        }}

        function scheduleCheck(forceUpdate = false, delay = 180) {{
            clearTimeout(checkStateTimer);
            checkStateTimer = setTimeout(() => {{
                checkStateTimer = 0;
                requestAnimationFrame(() => checkState(forceUpdate));
            }}, delay);
        }}

        function isDoorpiUiMutation(mutation) {{
            const target = mutation?.target;
            if (!(target instanceof Element)) return false;
            return target.id === 'doorpi-ext-btn' ||
                   !!target.closest?.('#doorpi-ext-btn,.doorpi-vkb-overlay');
        }}

        buildInitialBtn();
        const obs = new MutationObserver(mutations => {{
            if (mutations.length && mutations.every(isDoorpiUiMutation)) return;
            scheduleCheck(false);
        }});
        obs.observe(document.body, {{ childList:true, subtree:true }});
        window.addEventListener('scroll', () => scheduleCheck(false, 80), {{ passive:true }});
        window.addEventListener('resize', () => scheduleCheck(false, 100));
        window.setInterval(() => {{
            if (location.hostname === 'chromewebstore.google.com' && !window._vkbIsOpen)
                scheduleCheck(false, 0);
        }}, 2500);

        const origPush = history.pushState.bind(history);
        history.pushState = function() {{
            origPush.apply(this, arguments);
            positionAnchored = false;
            detailPageEnteredAt = 0;
            lastRenderedState = null;
            cachedInstallButton = null;
            scheduleCheck(true, 150);
        }};
        window.addEventListener('popstate', () => {{
            positionAnchored = false;
            detailPageEnteredAt = 0;
            lastRenderedState = null;
            cachedInstallButton = null;
            scheduleCheck(true, 150);
        }});

        window.__doorpiUpdateExtBtn = (force) => scheduleCheck(!!force, 0);
        window.__doorpiScheduleCwsCheck = () => scheduleCheck(false, 80);
        scheduleCheck(true, 0);
    }}

    // ─────────────────────────────────────────────────────────────────────────
    // 6. VKB — VIRTUAL KEYBOARD
    // ─────────────────────────────────────────────────────────────────────────
    window._vkbIsOpen = false;
    const __doorpiUseNativeKeyboard = {(useNativeDoorpiKeyboard ? "true" : "false")};
    let _installedExtIds = new Set();
    function isInput(el) {{
        if (!el) return false;
        if (el.tagName === 'INPUT') {{
            const t = (el.type||'').toLowerCase();
            return['text','search','email','password','url','tel',''].includes(t) || isNumericInput(el);
        }}
        return el.tagName === 'TEXTAREA' || el.isContentEditable ||
               (el.tagName === 'DIV' && el.getAttribute('role') === 'textbox');
    }}
    function isNumericInput(el) {{
        if (!el || el.tagName !== 'INPUT') return false;
        const t = (el.type||'').toLowerCase();
        const mode = (el.getAttribute('inputmode')||'').toLowerCase();
        return t === 'number' || mode === 'numeric' || mode === 'decimal' || el.dataset?.vkbMode === 'numeric';
    }}
    function deepActiveElement(root = document) {{
        let active = root.activeElement;
        while (active && active.shadowRoot && active.shadowRoot.activeElement)
            active = active.shadowRoot.activeElement;
        return active;
    }}
    function inputFromEvent(e) {{
        const path = e.composedPath?.() || [];
        for (const item of path) {{
            if (isInput(item)) return item;
        }}
        return isInput(e.target) ? e.target : null;
    }}
    function eventPathHasClass(e, className) {{
        const path = e.composedPath?.() || [];
        return path.some(item => item?.classList?.contains?.(className));
    }}
    function _doorpiConsumeVkbControllerIntent(el) {{
        if (!el || Date.now() - (window.__doorpiVkbControllerIntentAt || 0) >= 520) return false;
        window.__doorpiVkbControllerIntentAt = 0;
        return true;
    }}

    function _doorpiForwardVkbControllerIntent() {{
        document.querySelectorAll('iframe,frame').forEach(frame => {{
            try {{
                frame.contentWindow?.postMessage({{ type:'doorpiVkbControllerIntent' }}, '*');
            }} catch(_) {{}}
        }});
    }}

    window.__doorpiMarkVkbControllerIntent = () => {{
        window.__doorpiVkbControllerIntentAt = Date.now();
        _doorpiForwardVkbControllerIntent();
    }};

    window.addEventListener('message', event => {{
        const data = event.data;
        if (!data || data.type !== 'doorpiVkbControllerIntent') return;
        if (window.top === window || event.source !== window.parent) return;
        window.__doorpiVkbControllerIntentAt = Date.now();
        _doorpiForwardVkbControllerIntent();
    }});

    if (__doorpiUseNativeKeyboard) {{
        let _nativeVkbInputEl = null;
        let _nativeVkbSuppressUntil = 0;

        function _nativeSetCaretHidden(el, hidden) {{
            return;
        }}

        function _setNativeValue(el, val) {{
            const proto  = el.tagName === 'INPUT' ? HTMLInputElement.prototype : HTMLTextAreaElement.prototype;
            const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set;
            if (setter) setter.call(el, val); else el.value = val;
        }}

        function _nativeVkbPostOpen(el) {{
            if (Date.now() < _nativeVkbSuppressUntil) return;
            if (!isInput(el)) return;
            if (window._vkbIsOpen && _nativeVkbInputEl === el) return;
            if (_nativeVkbInputEl && _nativeVkbInputEl !== el) _nativeSetCaretHidden(_nativeVkbInputEl, false);
            _nativeVkbInputEl = el;
            _nativeSetCaretHidden(el, true);
            window._vkbIsOpen = true;
            const rect = el.getBoundingClientRect();
            const payload = {{
                top: rect.top,
                bottom: rect.bottom,
                left: rect.left,
                right: rect.right,
                viewportHeight: window.innerHeight,
                numeric: isNumericInput(el)
            }};
            try {{ window.chrome.webview.postMessage('native_vkb_open:' + encodeURIComponent(JSON.stringify(payload))); }} catch(_) {{}}
        }}

        function _nativeVkbClose(notify = true, blurInput = true) {{
            _nativeVkbSuppressUntil = Date.now() + 650;
            const active = deepActiveElement();
            const currentInput = _nativeVkbInputEl || (isInput(active) ? active : null);
            window._vkbIsOpen = false;
            _nativeVkbInputEl = null;
            _nativeSetCaretHidden(currentInput, false);
            if (blurInput && currentInput) {{
                try {{ currentInput.blur(); }} catch(_) {{}}
                try {{ document.body?.focus?.({{ preventScroll: true }}); }} catch(_) {{}}
            }}
            if (notify) {{
                try {{ window.chrome.webview.postMessage('native_vkb_closed'); }} catch(_) {{}}
            }}
        }}

        function _nativeActiveInput() {{
            if (_nativeVkbInputEl && document.contains(_nativeVkbInputEl) && isInput(_nativeVkbInputEl))
                return _nativeVkbInputEl;
            const active = deepActiveElement();
            if (isInput(active)) {{
                _nativeVkbInputEl = active;
                return active;
            }}
            return null;
        }}

        function _nativeCursorPos(el) {{
            if (el.isContentEditable || el.tagName === 'DIV') return (el.textContent || '').length;
            let pos = null;
            try {{ pos = el.selectionStart; }} catch(_) {{}}
            return pos ?? (el.value || '').length;
        }}

        function _nativeInsert(text) {{
            const el = _nativeActiveInput();
            if (!el) return;
            el.focus({{ preventScroll: true }});
            const isEditable = el.isContentEditable || el.tagName === 'DIV';
            if (isEditable) {{
                const dt = new DataTransfer(); dt.setData('text/plain', text);
                const ev = new ClipboardEvent('paste', {{ clipboardData: dt, bubbles: true, cancelable: true, composed: true }});
                if (!el.dispatchEvent(ev)) document.execCommand('insertText', false, text);
                el.dispatchEvent(new Event('input', {{ bubbles: true, composed: true }}));
                return;
            }}

            const val = el.value || '';
            const start = _nativeCursorPos(el);
            let end = start;
            try {{ end = el.selectionEnd ?? start; }} catch(_) {{}}
            const maxLen = parseInt(el.getAttribute('maxlength') || '', 10);
            if (Number.isFinite(maxLen) && maxLen > 0 && val.length - (end - start) + text.length > maxLen) return;
            _setNativeValue(el, val.slice(0, start) + text + val.slice(end));
            try {{ el.setSelectionRange(start + text.length, start + text.length); }} catch(_) {{}}
            el.dispatchEvent(new Event('input',  {{ bubbles: true, composed: true }}));
            el.dispatchEvent(new Event('change', {{ bubbles: true, composed: true }}));
        }}

        function _nativeBackspace() {{
            const el = _nativeActiveInput();
            if (!el) return;
            el.focus({{ preventScroll: true }});
            const isEditable = el.isContentEditable || el.tagName === 'DIV';
            if (isEditable) {{
                document.execCommand('delete', false, null);
                el.dispatchEvent(new Event('input', {{ bubbles: true, composed: true }}));
                return;
            }}

            const val = el.value || '';
            const start = _nativeCursorPos(el);
            let end = start;
            try {{ end = el.selectionEnd ?? start; }} catch(_) {{}}
            if (start === 0 && end === 0) return;

            const removeStart = start === end ? Math.max(0, start - 1) : start;
            _setNativeValue(el, val.slice(0, removeStart) + val.slice(end));
            try {{ el.setSelectionRange(removeStart, removeStart); }} catch(_) {{}}
            el.dispatchEvent(new Event('input',  {{ bubbles: true, composed: true }}));
            el.dispatchEvent(new Event('change', {{ bubbles: true, composed: true }}));
        }}

        function _nativeMoveCursor(delta) {{
            const el = _nativeActiveInput();
            if (!el) return;
            el.focus({{ preventScroll: true }});
            if (el.isContentEditable || el.tagName === 'DIV') {{
                const key = delta < 0 ? 'ArrowLeft' : 'ArrowRight';
                const kc = delta < 0 ? 37 : 39;
                el.dispatchEvent(new KeyboardEvent('keydown', {{ bubbles: true, cancelable: true, key, keyCode: kc, which: kc, composed: true }}));
                el.dispatchEvent(new KeyboardEvent('keyup', {{ bubbles: true, key, keyCode: kc, which: kc, composed: true }}));
                return;
            }}

            const pos = Math.max(0, Math.min((el.value || '').length, _nativeCursorPos(el) + delta));
            try {{ el.setSelectionRange(pos, pos); }} catch(_) {{}}
        }}

        function _nativeEnter() {{
            const el = _nativeActiveInput();
            if (!el) return;
            el.focus({{ preventScroll: true }});
            const down = new KeyboardEvent('keydown', {{ bubbles: true, cancelable: true, key: 'Enter', code: 'Enter', keyCode: 13, which: 13, composed: true }});
            const allowed = el.dispatchEvent(down);
            el.dispatchEvent(new KeyboardEvent('keypress', {{ bubbles: true, cancelable: true, key: 'Enter', code: 'Enter', keyCode: 13, which: 13, composed: true }}));
            el.dispatchEvent(new KeyboardEvent('keyup', {{ bubbles: true, key: 'Enter', code: 'Enter', keyCode: 13, which: 13, composed: true }}));
            if (el.tagName === 'TEXTAREA' || el.isContentEditable) {{
                if (allowed) _nativeInsert('\n');
                return;
            }}
            const form = el.form || el.closest?.('form');
            if (allowed && form) {{
                if (typeof form.requestSubmit === 'function') form.requestSubmit();
                else form.submit?.();
            }}
            _nativeVkbClose(true, true);
        }}

        window.__doorpiNativeVkbHasActiveInput = () => {{
            try {{
                const active = deepActiveElement();
                const el = _nativeVkbInputEl;
                return !!(window._vkbIsOpen &&
                          el &&
                          el.isConnected &&
                          isInput(el) &&
                          active === el);
            }} catch(_) {{
                return false;
            }}
        }};

        window.__doorpiNativeVkbKey = (key) => {{
            if (key === 'BKSP') _nativeBackspace();
            else if (key === 'ENTER') _nativeEnter();
            else if (key === 'CURSOR_LEFT') _nativeMoveCursor(-1);
            else if (key === 'CURSOR_RIGHT') _nativeMoveCursor(1);
            else if (key === 'SPACE') _nativeInsert(' ');
            else _nativeInsert(key);
        }};

        window.__doorpiNativeVkbClose = () => _nativeVkbClose(false, true);
        window.__doorpiVkbMove        = () => {{}};
        window.__doorpiVkbConfirm     = () => {{}};
        window.__doorpiVkbClose       = () => _nativeVkbClose(true, true);
        window.__doorpiVkbBackspace   = () => _nativeBackspace();
        window.__doorpiVkbSpace       = () => _nativeInsert(' ');
        window.__doorpiVkbCursorLeft  = () => _nativeMoveCursor(-1);
        window.__doorpiVkbCursorRight = () => _nativeMoveCursor(1);
        window.__doorpiVkbToggleShift = () => {{}};
        window.__doorpiSetInstalledExtensions = (exts) => {{
            _installedExtIds = new Set((exts || []).map(e => e.id));
            window.__doorpiUpdateExtBtn?.(true);
        }};

        window.addEventListener('pagehide', () => _nativeVkbClose(false, false), true);
        window.addEventListener('beforeunload', () => _nativeVkbClose(false, false), true);

        document.addEventListener('mousedown', e => {{
            if (Date.now() < _nativeVkbSuppressUntil) return;
            const el = inputFromEvent(e);
            if (!_doorpiConsumeVkbControllerIntent(el)) return;
            setTimeout(() => {{
                if (Date.now() >= _nativeVkbSuppressUntil && deepActiveElement() === el)
                    _nativeVkbPostOpen(el);
            }}, 30);
        }}, true);

        document.addEventListener('click', e => {{
            if (window._vkbIsOpen && !inputFromEvent(e)) _nativeVkbClose(true, true);
        }}, true);

        (function init() {{
            if (!document.body) {{ setTimeout(init, 16); return; }}
            injectChromeWebStoreBtn();
        }})();

        return;
    }}

    // ── Estilos ───────────────────────────────────────────────────────────────
    (function injectVkbStyles() {{
        if (window.__doorpiVkbStylesInjected) return;
        window.__doorpiVkbStylesInjected = true;
        const css =[
            '.doorpi-vkb-overlay{{position:fixed;bottom:0;left:0;right:0;z-index:2147483647;',
            'padding:0 clamp(24px,4vw,80px) clamp(24px,3vh,48px);',
            'background:linear-gradient(to top,rgba(18,22,38,.94) 62%,rgba(18,22,38,.76) 86%,transparent 100%);',
            'transform:translateY(100%);transition:transform 0.32s cubic-bezier(0.25,0.46,0.45,0.94);user-select:none;}}',
            '.doorpi-vkb-overlay.visible{{transform:translateY(0);}}',
            '.doorpi-vkb-preview-wrap{{display:flex;align-items:center;gap:12px;margin-bottom:clamp(12px,2vh,22px);padding:0 2px;}}',
            '.doorpi-vkb-preview-label{{font-size:clamp(10px,1.1vw,14px);font-weight:600;text-transform:uppercase;letter-spacing:0.09em;color:rgba(255,255,255,0.3);white-space:nowrap;flex-shrink:0;}}',
            '.doorpi-vkb-preview-text{{flex:1;font-size:clamp(16px,1.8vw,26px);font-weight:500;color:#fff;',
            'padding:clamp(7px,1vh,12px) clamp(12px,1.4vw,18px);background:rgba(255,255,255,0.06);',
            'border:1px solid rgba(255,255,255,0.12);border-radius:10px;min-height:clamp(38px,5vh,56px);',
            'display:flex;align-items:center;white-space:nowrap;overflow:hidden;}}',
            '.doorpi-vkb-cursor{{display:inline-block;width:2px;height:1.1em;background:rgba(255,255,255,0.9);',
            'margin-left:2px;vertical-align:middle;animation:doorpiVkbBlink 1s step-end infinite;}}',
            '@keyframes doorpiVkbBlink{{0%,100%{{opacity:1}}50%{{opacity:0}}}}',
            '.doorpi-vkb-grid{{display:grid;grid-template-columns:repeat(13,clamp(38px,3.25vw,74px));',
            'gap:clamp(4px,0.5vh,7px) clamp(4px,0.38vw,6px);width:fit-content;margin:0 auto;}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-grid{{grid-template-columns:repeat(3,clamp(64px,5.6vw,120px));}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-key{{width:clamp(64px,5.6vw,120px);height:clamp(54px,5.2vw,86px);font-size:clamp(18px,1.8vw,28px);font-weight:650;}}',
            '.doorpi-vkb-key{{width:100%;height:clamp(42px,3.8vw,75px);padding:0;position:relative;',
            'background:rgba(255,255,255,0.095);border:1px solid rgba(255,255,255,0.15);',
            'border-bottom:3px solid rgba(0,0,0,0.45);border-radius:clamp(7px,0.6vw,10px);',
            'color:rgba(255,255,255,0.88);font-size:clamp(13px,1.2vw,18px);font-weight:500;font-family:inherit;',
            'display:flex;align-items:center;justify-content:center;cursor:pointer;outline:none;',
            'min-width:0;box-sizing:border-box;',
            'contain:layout paint style;transition:background-color 0.05s,border-color 0.05s,color 0.05s;}}',
            '.doorpi-vkb-key:hover{{background:rgba(255,255,255,0.13);color:#fff;}}',
            '.doorpi-vkb-key.focused{{background:rgba(255,255,255,0.97);color:#080810;border-color:transparent;',
            'border-bottom-color:rgba(0,0,0,0.25);outline:2px solid rgba(255,255,255,0.72);outline-offset:1px;z-index:1;}}',
            '.doorpi-vkb-key:active{{background:rgba(255,255,255,0.82);}}',
            '.doorpi-vkb-key[data-controller-hint]::after{{content:attr(data-controller-hint);position:absolute;right:5px;top:4px;font-size:9px;font-weight:800;opacity:.55;}}',
            '.doorpi-vkb-key.accent-pending{{background:rgba(255,145,45,.4);border-color:rgba(255,175,85,.82);color:#fff;}}',
            '.doorpi-vkb-key[data-key=BKSP],.doorpi-vkb-key[data-key=ENTER],.doorpi-vkb-key[data-key=CANCEL],.doorpi-vkb-key[data-key=SHIFT],.doorpi-vkb-key[data-key=SYM],.doorpi-vkb-key[data-key=ABC],.doorpi-vkb-key[data-key$=com]{{grid-column:span 2;width:100%;}}',
            '.doorpi-vkb-key[data-key=SPACE]{{grid-column:span 7;height:clamp(52px,4.8vw,70px);',
            'font-size:clamp(12px,1.2vw,16px);letter-spacing:0.08em;color:rgba(255,255,255,0.45);width:100%;}}',
            '.doorpi-vkb-key[data-key=SPACE].focused{{color:rgba(0,0,0,0.65);}}',
            '.doorpi-vkb-key[data-key=CANCEL]{{height:clamp(52px,4.8vw,70px);',
            'color:rgba(255,255,255,0.6);font-size:clamp(12px,1.2vw,16px);font-weight:500;width:100%;}}',
            '.doorpi-vkb-key[data-key=ENTER]{{height:clamp(52px,4.8vw,70px);',
            'background:rgba(50,110,255,0.32);border-color:rgba(50,110,255,0.55);',
            'color:rgba(170,205,255,0.95);font-weight:650;font-size:clamp(12px,1.2vw,16px);width:100%;}}',
            '.doorpi-vkb-key[data-key=ENTER].focused{{background:rgb(50,110,255);color:#fff;border-color:transparent;',
            'outline-color:rgba(115,165,255,.9);}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-key[data-key=ENTER],.doorpi-vkb-overlay.numeric .doorpi-vkb-key[data-key=BKSP]{{grid-column:span 1!important;width:clamp(64px,5.6vw,120px)!important;height:clamp(54px,5.2vw,86px)!important;}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-key[data-key=CANCEL]{{grid-column:span 3!important;width:100%!important;height:clamp(54px,5.2vw,86px)!important;}}',
            '.doorpi-vkb-key[data-key=SHIFT]{{font-size:clamp(15px,1.6vw,22px);}}',
            '.doorpi-vkb-key[data-key=SHIFT].shifted{{background:rgba(255,255,255,0.2);border-color:rgba(255,255,255,0.3);color:#fff;}}',
            '.doorpi-vkb-overlay{{top:50%;left:50%;right:auto;bottom:auto;width:min(1080px,calc(100vw - 32px));',
            '--doorpi-vkb-key-h:clamp(42px,5.2vh,54px);--doorpi-vkb-key-font:clamp(14px,1.05vw,18px);',
            'padding:clamp(10px,1.2vh,16px);background:radial-gradient(ellipse at 78% 0%,rgba(112,146,235,.10),transparent 42%),linear-gradient(135deg,rgba(36,40,60,.96),rgba(17,20,34,.94));border:1px solid rgba(255,255,255,.17);',
            // O blur do backdrop força o WebView a recompor a página inteira a cada
            // troca de foco da tecla. Em páginas pesadas isso torna a navegação do
            // VKB perceptivelmente lenta; a superfície opaca preserva o visual sem
            // esse custo de composição.
            'border-radius:clamp(14px,1.1vw,20px);box-shadow:0 18px 42px rgba(0,0,0,.42),inset 0 1px 0 rgba(255,255,255,.10);will-change:transform,opacity;',
            'contain:layout paint style;isolation:isolate;opacity:0;transform:translate(-50%,10px) scale(.985);transition:opacity .16s ease,transform .16s ease;}}',
            '.doorpi-vkb-overlay.visible{{opacity:1;transform:translate(-50%,0) scale(1);}}',
            '.doorpi-vkb-preview-wrap{{gap:clamp(8px,.8vw,14px);margin-bottom:clamp(8px,1vh,14px);}}',
            '.doorpi-vkb-preview-label{{font-size:clamp(9px,.72vw,12px);}}',
            '.doorpi-vkb-preview-text{{font-size:clamp(14px,1.05vw,20px);padding:clamp(7px,.8vh,10px) clamp(10px,1vw,16px);min-height:clamp(34px,4vh,48px);}}',
            '.doorpi-vkb-grid{{display:grid;grid-template-columns:repeat(13,minmax(0,1fr));gap:clamp(5px,.55vh,7px) clamp(5px,.36vw,7px);width:auto;margin:0;}}',
            '.doorpi-vkb-key{{height:var(--doorpi-vkb-key-h);border-bottom-width:2px;font-size:var(--doorpi-vkb-key-font);}}',
            '.doorpi-vkb-key.focused{{transform:none;}}',
            '.doorpi-vkb-key[data-controller-hint]::after{{top:4px;right:5px;min-width:16px;height:16px;padding:0 4px;border-radius:8px;background:rgba(255,255,255,.12);font-size:8px;display:flex;align-items:center;justify-content:center;}}',
            '.doorpi-vkb-key[data-key=SPACE]{{height:var(--doorpi-vkb-key-h);font-size:clamp(12px,.9vw,15px);}}',
            '.doorpi-vkb-key[data-key=CANCEL],.doorpi-vkb-key[data-key=ENTER],.doorpi-vkb-key[data-key=BKSP],.doorpi-vkb-key[data-key=SHIFT]{{height:var(--doorpi-vkb-key-h)!important;font-size:clamp(12px,.92vw,15px);}}',
            '.doorpi-vkb-overlay.numeric{{width:min(360px,calc(100vw - 32px))!important;}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-grid{{grid-template-columns:repeat(3,minmax(0,1fr));gap:7px;}}',
            '.doorpi-vkb-overlay.numeric .doorpi-vkb-key{{min-width:0;height:clamp(44px,4.2vw,68px);font-size:clamp(16px,1.3vw,24px);font-weight:650;}}'
        ].join('');
        try {{ const sh = new CSSStyleSheet(); sh.replaceSync(css); document.adoptedStyleSheets = [...document.adoptedStyleSheets, sh]; }}
        catch(e) {{ const s = document.createElement('style'); s.id = 'doorpi-vkb-style'; s.textContent = css; document.head.appendChild(s); }}
    }})();

    // ── Layout das teclas ─────────────────────────────────────────────────────
    const KEY_ROWS = [
        ['1','2','3','4','5','6','7','8','9','0','-','BKSP'],
        ['q','w','e','r','t','y','u','i','o','p','´','ENTER'],
        ['a','s','d','f','g','h','j','k','l','ç','~','CANCEL'],
        ['SHIFT','z','x','c','v','b','n','m',',','.','^','?'],
        ['SYM','CURSOR_LEFT','SPACE','CURSOR_RIGHT','.com']
    ];
    const SPECIAL_KEY_ROWS = [
        ['!','@','#','$','%','&','*','(',')','_','+','BKSP'],
        ['/','\\','|','=','÷','×','{{','}}','[',']','`','ENTER'],
        [':',';','QUOTE','APOSTROPHE','€','£','¥','©','®','°','¨','CANCEL'],
        ['SHIFT','<','>','¿','¡','~','´','^',',','.','?','-'],
        ['ABC','CURSOR_LEFT','SPACE','CURSOR_RIGHT','.com']
    ];
    const NUMERIC_KEY_ROWS = [['1','2','3'],['4','5','6'],['7','8','9'],['BKSP','0','ENTER'],['CANCEL']];
    const BOTTOM_KEYS = ['SYM','ABC','CURSOR_LEFT','SPACE','CURSOR_RIGHT','.com'];
    const LABELS = {{ BKSP:'Apagar', ENTER:'Enter', CANCEL:'Fechar', SHIFT:'Maiúsc', SYM:'&123', ABC:'ABC', CURSOR_LEFT:'←', CURSOR_RIGHT:'→', SPACE:'Espaço', QUOTE:String.fromCharCode(34), APOSTROPHE:String.fromCharCode(39) }};
    const CONTROLLER_HINTS = {{ BKSP:'X', ENTER:'START', CANCEL:'B', SHIFT:'L3', SYM:'LT', ABC:'LT', CURSOR_LEFT:'LB', CURSOR_RIGHT:'RB', SPACE:'Y' }};

    // ── Estado ────────────────────────────────────────────────────────────────
    let _vkbEl        = null;
    let _vkbShifted   = true;
    let _vkbInputEl   = null;
    let _vkbCursorPos = 0;
    let _vkbFocusKey  = 'q';
    let _vkbFocusedKeyEl = null;
    let _vkbKeyElements = new Map();
    let _vkbPreviewBefore = null;
    let _vkbPreviewAfter = null;
    let _vkbPreviewCursor = null;
    let _vkbClosing   = false;
    let _vkbMode      = 'text';
    let _vkbPendingAccent = null;

    // ── Construção do DOM ─────────────────────────────────────────────────────
    function _vkbBuild() {{
        if (_vkbEl) return;
        _vkbEl = document.createElement('div');
        _vkbEl.className = 'doorpi-vkb-overlay';
        _vkbEl.style.display = 'none';

        const wrap = document.createElement('div'); wrap.className = 'doorpi-vkb-preview-wrap';
        wrap.append(
            Object.assign(document.createElement('span'), {{ className:'doorpi-vkb-preview-label', textContent:'Digitando' }}),
            Object.assign(document.createElement('div'),  {{ className:'doorpi-vkb-preview-text', id:'doorpi-vkb-preview' }})
        );

        const grid = document.createElement('div'); grid.className = 'doorpi-vkb-grid';

        _vkbEl.append(wrap, grid);
        document.body.appendChild(_vkbEl);

        const preview = wrap.querySelector('.doorpi-vkb-preview-text');
        _vkbPreviewBefore = document.createTextNode('');
        _vkbPreviewCursor = Object.assign(document.createElement('span'), {{ className: 'doorpi-vkb-cursor' }});
        _vkbPreviewAfter = document.createTextNode('');
        preview.append(_vkbPreviewBefore, _vkbPreviewCursor, _vkbPreviewAfter);
    }}

    function _vkbRenderKeys(mode) {{
        _vkbMode = mode === 'numeric' ? 'numeric' : mode === 'special' ? 'special' : 'text';
        if (!_vkbEl) return;
        _vkbEl.classList.toggle('numeric', _vkbMode === 'numeric');
        const grid = _vkbEl.querySelector('.doorpi-vkb-grid');
        if (!grid) return;
        const rows = _vkbMode === 'numeric' ? NUMERIC_KEY_ROWS : _vkbMode === 'special' ? SPECIAL_KEY_ROWS : KEY_ROWS;
        _vkbFocusedKeyEl = null;
        _vkbKeyElements.clear();
        while (grid.firstChild) grid.removeChild(grid.firstChild);
        rows.flat().forEach(k => {{
            const btn = document.createElement('button');
            btn.className = 'doorpi-vkb-key';
            btn.dataset.key = k; btn.tabIndex = -1;
            btn.textContent = LABELS[k] || k;
            if (CONTROLLER_HINTS[k]) btn.dataset.controllerHint = CONTROLLER_HINTS[k];
            if (k.length > 1 && !Object.prototype.hasOwnProperty.call(LABELS, k))
                btn.style.fontSize = 'clamp(11px,1vw,15px)';
            btn.addEventListener('pointerdown', e => {{ e.preventDefault(); if (_vkbFocusKey === null) return; _vkbPressKey(k); }});
            grid.appendChild(btn);
            if (!_vkbKeyElements.has(k)) _vkbKeyElements.set(k, btn);
        }});
    }}

    // ── Helpers ───────────────────────────────────────────────────────────────
    function _setNativeValue(el, val) {{
        const proto  = el.tagName === 'INPUT' ? HTMLInputElement.prototype : HTMLTextAreaElement.prototype;
        const setter = Object.getOwnPropertyDescriptor(proto, 'value')?.set;
        if (setter) setter.call(el, val); else el.value = val;
    }}

    function _vkbRenderPreview() {{
        if (!_vkbPreviewBefore || !_vkbPreviewAfter || !_vkbInputEl) return;
        const isPassword = _vkbInputEl.type === 'password';
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        let txt = isEditable ? (_vkbInputEl.textContent||'') : (_vkbInputEl.value||'');
        if (isPassword) txt = '•'.repeat(txt.length);
        const pos = Math.min(_vkbCursorPos, txt.length);
        _vkbPreviewBefore.data = txt.slice(0, pos).replace(/ /g,'\u00A0');
        _vkbPreviewAfter.data = txt.slice(pos).replace(/ /g,'\u00A0');
    }}

    function _vkbPosition() {{
        if (!_vkbEl || !_vkbInputEl || _vkbEl.style.display === 'none') return;
        let rect;
        try {{ rect = _vkbInputEl.getBoundingClientRect(); }} catch(e) {{ rect = null; }}
        if (!rect) return;
        const margin = 14;
        const numeric = _vkbMode === 'numeric';
        const width = numeric
            ? Math.min(360, Math.max(280, window.innerWidth - 32))
            : Math.min(window.innerWidth - 32, Math.max(620, Math.min(1080, window.innerWidth * 0.72)));
        _vkbEl.style.width = Math.round(width) + 'px';
        const measured = _vkbEl.getBoundingClientRect();
        const height = measured.height || 300;
        const center = Math.max(16 + width / 2, Math.min(window.innerWidth - 16 - width / 2, rect.left + rect.width / 2));
        const above = rect.top - height - margin;
        const below = rect.bottom + margin;
        const top = above >= 12 ? above : Math.min(Math.max(12, below), Math.max(12, window.innerHeight - height - 12));
        _vkbEl.style.left = Math.round(center) + 'px';
        _vkbEl.style.top = Math.round(top) + 'px';
    }}

    function _vkbSetShift(on) {{
        _vkbShifted = on;
        _vkbEl?.querySelector('[data-key=SHIFT]')?.classList.toggle('shifted', on);
        _vkbEl?.querySelectorAll('.doorpi-vkb-key').forEach(k => {{
            const key = k.dataset.key;
            if (key?.length === 1 && /[a-zç]/i.test(key)) k.textContent = on ? key.toUpperCase() : key.toLowerCase();
        }});
    }}

    function _vkbSetFocus(key) {{
        if (_vkbFocusKey === key && _vkbFocusedKeyEl?.isConnected) return;
        _vkbFocusedKeyEl?.classList.remove('focused');
        _vkbFocusKey = key;
        _vkbFocusedKeyEl = _vkbKeyElements.get(key) || null;
        _vkbFocusedKeyEl?.classList.add('focused');
    }}

    function _vkbNotifyHost(message) {{
        try {{ window.chrome.webview.postMessage(message); }} catch(_) {{}}
    }}

    function _vkbEnsureControllerFocus(notifyHost) {{
        if (!_vkbEl || !_vkbInputEl) return false;
        _vkbSetFocus(_vkbFocusKey || (_vkbMode === 'numeric' ? '1' : 'q'));
        if (_vkbEl.style.display !== 'none') _vkbPosition();
        if (notifyHost) _vkbNotifyHost('vkb_opened' + (window.top === window ? '' : ':frame'));
        return true;
    }}

    function _vkbMoveFocusInternal(dir) {{
        if (!_vkbFocusKey) {{ _vkbSetFocus(_vkbMode === 'numeric' ? '1' : 'q'); return; }}
        const rows = _vkbMode === 'numeric' ? NUMERIC_KEY_ROWS : _vkbMode === 'special' ? SPECIAL_KEY_ROWS : KEY_ROWS;
        const bottomKeys = _vkbMode === 'numeric' ? ['CANCEL'] : BOTTOM_KEYS;
        const keySpan = (key) => {{
            if (_vkbMode === 'numeric') return 1;
            if (key === 'SPACE') return 7;
            if (['BKSP','ENTER','CANCEL','SHIFT','SYM','ABC','CURSOR_LEFT','CURSOR_RIGHT','.com'].includes(key)) return 2;
            return 1;
        }};
        const rowLayout = (row) => {{
            let col = 0;
            return row.map(key => {{
                const span = keySpan(key);
                const item = {{ key, start: col, center: col + span / 2, span }};
                col += span;
                return item;
            }});
        }};
        const nearestByCenter = (row, center) => {{
            const layout = rowLayout(row);
            let best = layout[0];
            for (const item of layout) {{
                if (Math.abs(item.center - center) < Math.abs(best.center - center))
                    best = item;
            }}
            return best.key;
        }};
        let rIdx = 0, cIdx = 0, found = false;
        for (let r = 0; r < rows.length && !found; r++)
            for (let c = 0; c < rows[r].length && !found; c++)
                if (rows[r][c] === _vkbFocusKey) {{ rIdx = r; cIdx = c; found = true; }}

        if (bottomKeys.includes(_vkbFocusKey) && (dir === 'LEFT' || dir === 'RIGHT')) {{
            const order = _vkbMode === 'numeric' ? ['CANCEL'] : BOTTOM_KEYS;
            const next  = order.indexOf(_vkbFocusKey) + (dir === 'RIGHT' ? 1 : -1);
            if (next >= 0 && next < order.length) _vkbSetFocus(order[next]);
            return;
        }}
        if (dir === 'UP' || dir === 'DOWN') {{
            const current = rowLayout(rows[rIdx]).find(item => item.key === _vkbFocusKey);
            rIdx = dir === 'UP' ? (rIdx - 1 + rows.length) % rows.length : (rIdx + 1) % rows.length;
            _vkbSetFocus(nearestByCenter(rows[rIdx], current?.center ?? cIdx + 0.5));
            return;
        }}
        if (dir === 'LEFT')  cIdx = (cIdx - 1 + rows[rIdx].length) % rows[rIdx].length;
        if (dir === 'RIGHT') cIdx = (cIdx + 1) % rows[rIdx].length;
        cIdx = Math.min(cIdx, rows[rIdx].length - 1);
        _vkbSetFocus(rows[rIdx][cIdx]);
    }}

    function _vkbInsert(char) {{
        if (!_vkbInputEl) return;
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        _vkbInputEl.focus();
        if (isEditable) {{
            const dt = new DataTransfer(); dt.setData('text/plain', char);
            const ev = new ClipboardEvent('paste', {{ clipboardData:dt, bubbles:true, cancelable:true, composed:true }});
            if (!_vkbInputEl.dispatchEvent(ev)) document.execCommand('insertText', false, char);
            _vkbInputEl.dispatchEvent(new Event('input', {{ bubbles:true, composed:true }}));
            _vkbCursorPos += char.length;
        }} else {{
            const val = _vkbInputEl.value || '';
            const maxLen = parseInt(_vkbInputEl.getAttribute('maxlength') || '', 10);
            if (Number.isFinite(maxLen) && maxLen > 0 && val.length + char.length > maxLen) return;
            _setNativeValue(_vkbInputEl, val.slice(0, _vkbCursorPos) + char + val.slice(_vkbCursorPos));
            _vkbCursorPos += char.length;
            try {{ _vkbInputEl.setSelectionRange(_vkbCursorPos, _vkbCursorPos); }} catch (_) {{}}
            _vkbInputEl.dispatchEvent(new Event('input',  {{ bubbles:true, composed:true }}));
        }}
    }}

    function _vkbDeleteChar() {{
        if (!_vkbInputEl) return;
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        _vkbInputEl.focus();
        if (isEditable) {{
            document.execCommand('delete', false, null);
            _vkbInputEl.dispatchEvent(new Event('input', {{ bubbles:true, composed:true }}));
            _vkbCursorPos = Math.max(0, (_vkbInputEl.textContent||'').length);
        }} else if (_vkbCursorPos > 0) {{
            const val = _vkbInputEl.value || '';
            _setNativeValue(_vkbInputEl, val.slice(0, _vkbCursorPos - 1) + val.slice(_vkbCursorPos));
            _vkbCursorPos--;
            try {{ _vkbInputEl.setSelectionRange(_vkbCursorPos, _vkbCursorPos); }} catch (_) {{}}
            _vkbInputEl.dispatchEvent(new Event('input',  {{ bubbles:true, composed:true }}));
        }}
    }}

    function _vkbTextInField() {{
        if (!_vkbInputEl) return '';
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        return isEditable ? (_vkbInputEl.textContent || '') : (_vkbInputEl.value || '');
    }}

    function _vkbSyncPreviewFromField() {{
        if (!_vkbInputEl) return;
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        if (isEditable) _vkbCursorPos = _vkbTextInField().length;
        else {{
            try {{ _vkbCursorPos = _vkbInputEl.selectionStart ?? _vkbTextInField().length; }}
            catch (_) {{ _vkbCursorPos = _vkbTextInField().length; }}
        }}
        _vkbRenderPreview();
    }}

    function _vkbRequestNativeBackspace() {{
        if (!_vkbInputEl || !_vkbInputEl.isConnected) return;
        try {{ _vkbInputEl.focus({{ preventScroll:true }}); }}
        catch(_) {{ try {{ _vkbInputEl.focus(); }} catch(__) {{}} }}
        _vkbNotifyHost('vkb_native_backspace');
        setTimeout(_vkbSyncPreviewFromField, 32);
    }}

    function _vkbMoveCursorInField(delta) {{
        if (!_vkbInputEl) return;
        const isEditable = _vkbInputEl.isContentEditable || _vkbInputEl.tagName === 'DIV';
        _vkbInputEl.focus();
        if (isEditable) {{
            const key = delta < 0 ? 'ArrowLeft' : 'ArrowRight', kc = delta < 0 ? 37 : 39;
            _vkbInputEl.dispatchEvent(new KeyboardEvent('keydown', {{ bubbles:true, cancelable:true, key, keyCode:kc, which:kc, composed:true }}));
            setTimeout(() => _vkbInputEl?.dispatchEvent(new KeyboardEvent('keyup', {{ bubbles:true, key, keyCode:kc, composed:true }})), 20);
        }} else {{
            _vkbCursorPos = Math.max(0, Math.min((_vkbInputEl.value||'').length, _vkbCursorPos + delta));
            try {{ _vkbInputEl.setSelectionRange(_vkbCursorPos, _vkbCursorPos); }} catch(e) {{}}
        }}
        _vkbRenderPreview();
    }}

    function _vkbPressKey(key) {{
        if (!_vkbInputEl) return;
        if (_vkbMode === 'numeric' && !/^\d$/.test(key) && !['BKSP','ENTER','CANCEL'].includes(key)) return;
        if (key === 'QUOTE') key = String.fromCharCode(34);
        else if (key === 'APOSTROPHE') key = String.fromCharCode(39);
        const accents = {{ '´':'\u0301', '~':'\u0303', '^':'\u0302', '`':'\u0300', '¨':'\u0308' }};
        const flushAccent = () => {{ if (_vkbPendingAccent) _vkbInsert(_vkbPendingAccent); _vkbPendingAccent = null; }};
        if (Object.prototype.hasOwnProperty.call(accents, key)) {{
            if (_vkbPendingAccent === key) {{ _vkbInsert(key); _vkbPendingAccent = null; }}
            else {{ flushAccent(); _vkbPendingAccent = key; }}
            _vkbEl?.querySelectorAll('.doorpi-vkb-key').forEach(el => el.classList.toggle('accent-pending', el.dataset.key === _vkbPendingAccent));
            _vkbRenderPreview();
            return;
        }}
        if (key === 'BKSP') {{ if (_vkbPendingAccent) _vkbPendingAccent = null; else _vkbRequestNativeBackspace(); }}
        else if (key === 'SHIFT') _vkbSetShift(!_vkbShifted);
        else if (key === 'SYM') {{ _vkbRenderKeys('special'); _vkbSetFocus('!'); _vkbRenderPreview(); return; }}
        else if (key === 'ABC') {{ _vkbRenderKeys('text'); _vkbSetShift(_vkbShifted); _vkbSetFocus('q'); _vkbRenderPreview(); return; }}
        else if (key === 'CURSOR_LEFT') {{ flushAccent(); _vkbMoveCursorInField(-1); return; }}
        else if (key === 'CURSOR_RIGHT') {{ flushAccent(); _vkbMoveCursorInField(1); return; }}
        else if (key === 'SPACE') {{ if (_vkbPendingAccent) flushAccent(); else _vkbInsert(' '); }}
        else if (key === 'ENTER') {{ flushAccent(); _vkbSubmit(); return; }}
        else if (key === 'CANCEL') {{ _vkbPendingAccent = null; _vkbClose(); return; }}
        else {{
            let value = key;
            if (key.length === 1 && /[a-zç]/i.test(key)) {{
                value = _vkbShifted ? key.toUpperCase() : key.toLowerCase();
                if (_vkbPendingAccent) {{
                    const composed = (value + accents[_vkbPendingAccent]).normalize('NFC');
                    if (composed.length === 1) value = composed;
                    else {{ _vkbInsert(_vkbPendingAccent); }}
                    _vkbPendingAccent = null;
                }}
                _vkbInsert(value);
                if (_vkbShifted) _vkbSetShift(false);
            }} else {{ flushAccent(); _vkbInsert(value); }}
        }}
        _vkbEl?.querySelectorAll('.doorpi-vkb-key').forEach(el => el.classList.remove('accent-pending'));
        _vkbRenderPreview();
    }}

    function _vkbSubmit() {{
        const el = _vkbInputEl;
        if (!el) return;
        el.focus();
        const down = new KeyboardEvent('keydown', {{ bubbles:true, cancelable:true, key:'Enter', code:'Enter', keyCode:13, which:13, composed:true }});
        const allowed = el.dispatchEvent(down);
        el.dispatchEvent(new KeyboardEvent('keypress', {{ bubbles:true, cancelable:true, key:'Enter', code:'Enter', keyCode:13, which:13, composed:true }}));
        el.dispatchEvent(new KeyboardEvent('keyup', {{ bubbles:true, key:'Enter', code:'Enter', keyCode:13, which:13, composed:true }}));
        if (allowed && (el.tagName === 'TEXTAREA' || el.isContentEditable)) _vkbInsert('\n');
        else if (allowed) {{
            const form = el.form || el.closest?.('form');
            if (form) typeof form.requestSubmit === 'function' ? form.requestSubmit() : form.submit?.();
        }}
        _vkbClose();
    }}

    function _vkbOpen(targetEl) {{
        if (_vkbClosing) return;
        if (window._vkbIsOpen && _vkbInputEl === targetEl) return;
        _vkbPendingAccent = null;

        if (window._vkbIsOpen && _vkbInputEl && _vkbInputEl !== targetEl) {{
            _vkbInputEl.removeEventListener('input', _vkbRenderPreview);
            _vkbInputEl = targetEl;
            _vkbRenderKeys(isNumericInput(targetEl) ? 'numeric' : 'text');
            _vkbSetFocus(_vkbMode === 'numeric' ? '1' : 'q');
            const isEditable = targetEl.isContentEditable || targetEl.tagName === 'DIV';
            let sel = null; try {{ sel = targetEl.selectionStart; }} catch(e) {{}}
            _vkbCursorPos = isEditable ? (targetEl.textContent||'').length : (sel ?? (targetEl.value||'').length);
            _vkbInputEl.addEventListener('input', _vkbRenderPreview);
            _vkbRenderPreview();
            _vkbPosition();
            _vkbEnsureControllerFocus(true);
            return;
        }}

        _vkbInputEl   = targetEl;
        const isEditable = targetEl.isContentEditable || targetEl.tagName === 'DIV';
        let sel = null; try {{ sel = targetEl.selectionStart; }} catch(e) {{}}
        _vkbCursorPos = isEditable ? (targetEl.textContent||'').length : (sel ?? (targetEl.value||'').length);

        _vkbBuild();
        _vkbRenderKeys(isNumericInput(targetEl) ? 'numeric' : 'text');
        _vkbSetFocus(_vkbMode === 'numeric' ? '1' : 'q');
        _vkbNotifyHost('vkb_opening' + (window.top === window ? '' : ':frame'));
        _vkbEl.style.display = 'block';
        if (_vkbMode === 'text') _vkbSetShift(_vkbShifted);
        _vkbRenderPreview();
        _vkbInputEl.addEventListener('input', _vkbRenderPreview);
        _vkbPosition();
        _vkbEnsureControllerFocus(false);

        requestAnimationFrame(() => {{
            _vkbPosition();
            _vkbEl.classList.add('visible');
            window._vkbIsOpen = true;
            _vkbEnsureControllerFocus(false);
            _vkbNotifyHost('vkb_opened' + (window.top === window ? '' : ':frame'));
        }});
    }}

    function _vkbClose() {{
        if (!_vkbEl ||
            (!window._vkbIsOpen &&
             !_vkbEl.classList.contains('visible') &&
             _vkbEl.style.display === 'none')) return;
        _vkbPendingAccent = null;
        _vkbClosing = true;
        window._vkbIsOpen = false;
        _vkbEl.classList.remove('visible');
        _vkbNotifyHost('vkb_closed' + (window.top === window ? '' : ':frame'));
        window.__doorpiScheduleCwsCheck?.();

        if (_vkbInputEl) {{
            _vkbInputEl.removeEventListener('input', _vkbRenderPreview);
            _vkbInputEl = null; 
        }}
        setTimeout(() => {{
            if (_vkbEl && !_vkbEl.classList.contains('visible')) _vkbEl.style.display = 'none';
            _vkbClosing = false;
        }}, 400);
    }}

    window.__doorpiSetInstalledExtensions = (exts) => {{
        _installedExtIds = new Set((exts || []).map(e => e.id));
        window.__doorpiUpdateExtBtn?.(true);
    }};
    window.__doorpiVkbMove        = (dir) => _vkbMoveFocusInternal(dir);
    window.__doorpiVkbConfirm     = ()    => {{ if (_vkbFocusKey) _vkbPressKey(_vkbFocusKey); }};
    window.__doorpiVkbClose       = ()    => _vkbClose();
    window.__doorpiVkbBackspace   = ()    => _vkbRequestNativeBackspace();
    window.__doorpiVkbSpace       = ()    => {{ _vkbInsert(' '); _vkbRenderPreview(); }};
    window.__doorpiVkbCursorLeft  = ()    => _vkbMoveCursorInField(-1);
    window.__doorpiVkbCursorRight = ()    => _vkbMoveCursorInField(1);
    window.__doorpiVkbToggleShift = ()    => _vkbSetShift(!_vkbShifted);
    window.__doorpiVkbToggleLayer = ()    => _vkbPressKey(_vkbMode === 'special' ? 'ABC' : 'SYM');
    window.__doorpiVkbEnter       = ()    => _vkbSubmit();
    window.__doorpiVkbEnsureFocus = (notifyHost = false) => _vkbEnsureControllerFocus(!!notifyHost);
    let _vkbLastHostCommandId = 0;
    function _vkbDispatchHostCommand(data) {{
        if (!data || data.type !== 'doorpiVkbCommand') return;
        const commandId = Number(data.commandId || 0);
        if (commandId && commandId <= _vkbLastHostCommandId) return;
        if (commandId) _vkbLastHostCommandId = commandId;
        switch (data.command) {{
            case 'move':        window.__doorpiVkbMove?.(data.argument); break;
            case 'confirm':     window.__doorpiVkbConfirm?.(); break;
            case 'close':       window.__doorpiVkbClose?.(); break;
            case 'enter':       window.__doorpiVkbEnter?.(); break;
            case 'space':       window.__doorpiVkbSpace?.(); break;
            case 'toggleShift': window.__doorpiVkbToggleShift?.(); break;
            case 'cursorLeft':  window.__doorpiVkbCursorLeft?.(); break;
            case 'cursorRight': window.__doorpiVkbCursorRight?.(); break;
            case 'toggleLayer': window.__doorpiVkbToggleLayer?.(); break;
            case 'backspace':   window.__doorpiVkbBackspace?.(); break;
        }}
    }}
    function _vkbForwardHostCommand(data) {{
        document.querySelectorAll('iframe,frame').forEach(frame => {{
            try {{ frame.contentWindow?.postMessage({{ type:'doorpiVkbFrameCommand', payload:data }}, '*'); }} catch(_) {{}}
        }});
    }}
    window.chrome?.webview?.addEventListener('message', event => {{
        let data = event.data;
        if (typeof data === 'string') {{ try {{ data = JSON.parse(data); }} catch(_) {{ return; }} }}
        if (!data || data.type !== 'doorpiVkbCommand') return;
        _vkbDispatchHostCommand(data);
        _vkbForwardHostCommand(data);
    }});
    window.addEventListener('message', event => {{
        const envelope = event.data;
        if (!envelope || envelope.type !== 'doorpiVkbFrameCommand') return;
        if (window.top === window || event.source !== window.parent) return;
        _vkbDispatchHostCommand(envelope.payload);
        _vkbForwardHostCommand(envelope.payload);
    }});
    window.__doorpiVkbIsActuallyOpen = () => {{
        try {{
            const visible = !!(window._vkbIsOpen &&
                               _vkbEl &&
                               _vkbEl.isConnected &&
                               _vkbEl.style.display !== 'none' &&
                               _vkbEl.classList.contains('visible'));
            const inputOk = !!(_vkbInputEl && _vkbInputEl.isConnected && isInput(_vkbInputEl));
            if (visible && inputOk && !_vkbFocusKey)
                _vkbEnsureControllerFocus(false);
            return !!(visible && inputOk && _vkbFocusKey);
        }} catch(_) {{
            return false;
        }}
    }};
    window.addEventListener('pagehide', () => {{ try {{ _vkbClose(); }} catch(_) {{ window._vkbIsOpen = false; }} }}, true);
    window.addEventListener('beforeunload', () => {{ try {{ _vkbClose(); }} catch(_) {{ window._vkbIsOpen = false; }} }}, true);
    window.addEventListener('resize', () => {{ if (window._vkbIsOpen) _vkbPosition(); }});

// DEPOIS
    document.addEventListener('mousedown', e => {{
        if (eventPathHasClass(e, 'doorpi-vkb-overlay')) {{ e.preventDefault(); return; }}
        const el = inputFromEvent(e);
        if (!_doorpiConsumeVkbControllerIntent(el)) return;
        if (!window._vkbIsOpen && !_vkbClosing) _vkbOpen(el);
    }}, true);

    document.addEventListener('click', e => {{
        if (window._vkbIsOpen && !inputFromEvent(e) && !eventPathHasClass(e, 'doorpi-vkb-overlay'))
            _vkbClose();
    }}, true);

    document.addEventListener('focusout', e => {{
        const targetAtBlur = _vkbInputEl;
        if (!window._vkbIsOpen || !targetAtBlur) return;
        if (e.target !== targetAtBlur && !targetAtBlur.contains?.(e.target)) return;
        setTimeout(() => {{
            if (!window._vkbIsOpen || _vkbInputEl !== targetAtBlur) return;
            const active = deepActiveElement();
            if (active === targetAtBlur || targetAtBlur.contains?.(active) || _vkbEl?.contains(active)) return;
            _vkbClose();
        }}, 120);
    }}, true);

    (function init() {{
        if (!document.body) {{ setTimeout(init, 16); return; }}
        injectChromeWebStoreBtn();
    }})();

}})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private Grid BuildWebAppLoadingHost(WebView2 browser, string appName, string logoImg)
        {
            var host = new Grid
            {
                Background = Brushes.Black,
                ClipToBounds = true
            };

            host.Children.Add(browser);

            _webAppLoadingOverlay = BuildWebAppLoadingOverlay(appName, logoImg);
            Panel.SetZIndex(_webAppLoadingOverlay, 10);
            host.Children.Add(_webAppLoadingOverlay);
            AttachWebAppCloseHoldOverlay(host);
            _webAppLoadingActive = true;
            _webAppLoadingReleaseStarted = false;
            _webAppLoadingStartedAtUtc = DateTime.UtcNow;

            return host;
        }

        private void AttachWebAppCloseHoldOverlay(Panel host)
        {
            try
            {
                if (_webAppCloseHoldPopup != null)
                    _webAppCloseHoldPopup.IsOpen = false;
            }
            catch { }

            _webAppCloseHoldPlacementTarget = host;
            _webAppCloseHoldOverlay = BuildWebAppCloseHoldOverlay();
            _webAppCloseHoldOverlay.Margin = new Thickness(0);
            _webAppCloseHoldPopup = new Popup
            {
                PlacementTarget = host,
                Placement = PlacementMode.Relative,
                StaysOpen = true,
                AllowsTransparency = true,
                IsHitTestVisible = false,
                Child = _webAppCloseHoldOverlay
            };
        }

        private Grid BuildWebAppCloseHoldOverlay()
        {
            var root = new Grid
            {
                Width = 132,
                Height = 132,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 54),
                Visibility = Visibility.Collapsed,
                Opacity = 0,
                IsHitTestVisible = false
            };

            var back = BuildProgressArcPath(108, 5, 1.0, new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)));
            root.Children.Add(back);

            _webAppCloseHoldProgressArc = BuildProgressArcPath(108, 5, 0.001, new SolidColorBrush(Color.FromRgb(44, 174, 255)));
            root.Children.Add(_webAppCloseHoldProgressArc);

            root.Children.Add(new TextBlock
            {
                Text = GetWebAppCloseHoldLabel(),
                Foreground = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)),
                FontSize = 17,
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center
            });

            return root;
        }

        private static string GetWebAppCloseHoldLabel()
        {
            var lang = System.Globalization.CultureInfo.CurrentUICulture.Name;
            return lang.StartsWith("pt", StringComparison.OrdinalIgnoreCase) ? "Encerrar" : "Close";
        }

        private string WebAppTutorialDoneFile
        {
            get
            {
                string root = !string.IsNullOrWhiteSpace(currentUserDataFolder)
                    ? currentUserDataFolder
                    : dataFolder;
                return Path.Combine(root, "webapp-tutorial.done");
            }
        }

        private static bool IsPortugueseUi()
            => System.Globalization.CultureInfo.CurrentUICulture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase);

        private bool ShouldShowWebAppTutorial()
        {
            try { return !File.Exists(WebAppTutorialDoneFile); }
            catch { return true; }
        }

        private void MarkWebAppTutorialDone()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(WebAppTutorialDoneFile) ?? dataFolder);
                File.WriteAllText(WebAppTutorialDoneFile, DateTime.UtcNow.ToString("O"));
            }
            catch { }
        }

        private void TryShowWebAppTutorial()
        {
            if (_webAppTutorialOpen || !ShouldShowWebAppTutorial()) return;

            FrameworkElement? host = _webAppWindow?.Content as FrameworkElement;
            if (host == null && _ytWebView?.Parent is FrameworkElement parent)
                host = parent;
            if (host == null) return;

            try
            {
                _webAppTutorialWindow?.Close();
            }
            catch { }

            _webAppTutorialOverlay = BuildWebAppTutorialOverlay();
            _webAppTutorialPlacementTarget = host;
            host.SizeChanged += OnWebAppTutorialPlacementTargetSizeChanged;
            if (_webAppWindow != null)
            {
                _webAppWindow.LocationChanged += OnWebAppTutorialHostChanged;
                _webAppWindow.SizeChanged += OnWebAppTutorialPlacementTargetSizeChanged;
                _webAppWindow.StateChanged += OnWebAppTutorialHostChanged;
            }

            _webAppTutorialWindow = new Window
            {
                WindowStyle = WindowStyle.None,
                ResizeMode = ResizeMode.NoResize,
                ShowInTaskbar = false,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                WindowStartupLocation = WindowStartupLocation.Manual,
                ShowActivated = true,
                Topmost = _webAppWindow?.Topmost ?? false,
                Owner = _webAppWindow ?? this,
                Content = _webAppTutorialOverlay
            };
            SyncWebAppTutorialOverlaySize();
            _webAppTutorialWindow.Show();
            _webAppTutorialOpen = true;
            _webAppTutorialOverlay.Focus();
            Dispatcher.InvokeAsync(SyncWebAppTutorialOverlaySize);
        }

        private void OnWebAppTutorialHostChanged(object? sender, EventArgs e)
            => SyncWebAppTutorialOverlaySize();

        private void OnWebAppTutorialPlacementTargetSizeChanged(object sender, SizeChangedEventArgs e)
            => SyncWebAppTutorialOverlaySize();

        private void SyncWebAppTutorialOverlaySize()
        {
            if (_webAppTutorialOverlay == null) return;
            double width = Math.Max(_webAppTutorialPlacementTarget?.ActualWidth ?? 0, _webAppWindow?.ActualWidth ?? 0);
            double height = Math.Max(_webAppTutorialPlacementTarget?.ActualHeight ?? 0, _webAppWindow?.ActualHeight ?? 0);
            if (_webAppWindow?.WindowState == WindowState.Maximized)
            {
                width = Math.Max(width, SystemParameters.PrimaryScreenWidth);
                height = Math.Max(height, SystemParameters.PrimaryScreenHeight);
            }
            if (width <= 0) width = SystemParameters.PrimaryScreenWidth;
            if (height <= 0) height = SystemParameters.PrimaryScreenHeight;
            if (width > 0) _webAppTutorialOverlay.Width = width;
            if (height > 0) _webAppTutorialOverlay.Height = height;
            if (_webAppTutorialWindow != null)
            {
                _webAppTutorialWindow.WindowState = WindowState.Normal;
                _webAppTutorialWindow.Left = _webAppWindow?.Left ?? 0;
                _webAppTutorialWindow.Top = _webAppWindow?.Top ?? 0;
                _webAppTutorialWindow.Width = width;
                _webAppTutorialWindow.Height = height;
            }
        }

        private void DismissWebAppTutorial()
        {
            var overlay = _webAppTutorialOverlay;
            if (overlay == null)
            {
                _webAppTutorialOpen = false;
                return;
            }

            MarkWebAppTutorialDone();
            _webAppTutorialOpen = false;

            var fade = new DoubleAnimation
            {
                To = 0,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            fade.Completed += (_, _) =>
            {
                if (_webAppTutorialPlacementTarget != null)
                    _webAppTutorialPlacementTarget.SizeChanged -= OnWebAppTutorialPlacementTargetSizeChanged;
                if (_webAppWindow != null)
                {
                    _webAppWindow.LocationChanged -= OnWebAppTutorialHostChanged;
                    _webAppWindow.SizeChanged -= OnWebAppTutorialPlacementTargetSizeChanged;
                    _webAppWindow.StateChanged -= OnWebAppTutorialHostChanged;
                }
                try { _webAppTutorialWindow?.Close(); } catch { }
                _webAppTutorialWindow = null;
                _webAppTutorialPlacementTarget = null;
                if (_webAppTutorialOverlay == overlay)
                    _webAppTutorialOverlay = null;
                try { _ytWebView?.Focus(); } catch { }
            };
            overlay.BeginAnimation(OpacityProperty, fade);
        }

        private Grid BuildWebAppTutorialOverlay()
        {
            bool pt = IsPortugueseUi();
            var root = new Grid
            {
                Focusable = true,
                Background = new SolidColorBrush(Color.FromArgb(206, 0, 2, 10)),
                Opacity = 0,
                IsHitTestVisible = true
            };
            root.PreviewMouseDown += (_, e) =>
            {
                if (ReferenceEquals(e.OriginalSource, root))
                    e.Handled = true;
            };
            root.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter || e.Key == Key.Space || e.Key == Key.Escape)
                {
                    e.Handled = true;
                    DismissWebAppTutorial();
                }
            };

            var bottomShade = new Border
            {
                Background = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(0, 1),
                    GradientStops = new GradientStopCollection
                    {
                        new GradientStop(Color.FromArgb(0, 0, 2, 10), 0.0),
                        new GradientStop(Color.FromArgb(142, 0, 2, 10), 0.42),
                        new GradientStop(Color.FromArgb(232, 0, 2, 10), 1.0)
                    }
                },
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false
            };
            root.Children.Add(bottomShade);

            var glow = new System.Windows.Shapes.Ellipse
            {
                Width = 820,
                Height = 520,
                Fill = new RadialGradientBrush(
                    Color.FromArgb(82, 36, 135, 210),
                    Color.FromArgb(0, 36, 135, 210)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                IsHitTestVisible = false
            };
            root.Children.Add(glow);

            var panel = new Grid
            {
                Width = 1180,
                MaxWidth = 1180,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(44)
            };
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            panel.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            panel.Children.Add(new TextBlock
            {
                Text = pt ? "COMANDOS DO MODO WEB APP" : "WEB APP CONTROLS",
                Foreground = Brushes.White,
                    FontSize = 42,
                    FontWeight = FontWeights.Light,
                    TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10)
            });

            var subtitle = new TextBlock
            {
                Text = pt ? "Esses sao os comandos para navegar aplicativos web usando o controle." : "Use these commands to control web apps with your controller.",
                Foreground = new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)),
                FontSize = 20,
                FontWeight = FontWeights.Normal,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 58, 0, 0)
            };
            panel.Children.Add(subtitle);

            var diagram = BuildWebAppControllerDiagramSvg(pt);
            Grid.SetRow(diagram, 1);
            panel.Children.Add(diagram);

            var action = new Button
            {
                Content = pt ? "Entendi" : "Got it",
                MinWidth = 188,
                Height = 54,
                Padding = new Thickness(28, 0, 28, 0),
                FontSize = 17,
                FontWeight = FontWeights.Bold,
                Foreground = new SolidColorBrush(Color.FromRgb(5, 7, 13)),
                Background = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromArgb(55, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            };
            action.Click += (_, _) => DismissWebAppTutorial();
            Grid.SetRow(action, 2);
            panel.Children.Add(action);

            var hint = new TextBlock
            {
                Text = pt ? "Pressione A, B ou Start para continuar" : "Press A, B, or Start to continue",
                Foreground = new SolidColorBrush(Color.FromArgb(112, 255, 255, 255)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 76, 0, 0),
                TextWrapping = TextWrapping.Wrap
            };
            Grid.SetRow(hint, 2);
            panel.Children.Add(hint);

            root.Children.Add(panel);

            root.BeginAnimation(OpacityProperty, new DoubleAnimation
            {
                To = 1,
                Duration = TimeSpan.FromMilliseconds(260),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            });

            return root;
        }

        private FrameworkElement BuildWebAppControllerDiagramSvg(bool pt)
        {
            var viewbox = new Viewbox
            {
                Stretch = Stretch.Uniform,
                MaxHeight = 560,
                Margin = new Thickness(0, 14, 0, 2)
            };

            var canvas = new Canvas { Width = 1120, Height = 540 };
            viewbox.Child = canvas;

            Brush textBrush = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
            Brush dimBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
            Brush lineBrush = new SolidColorBrush(Color.FromArgb(190, 132, 211, 255));

            var controller = new Canvas { Width = 580.03, Height = 486 };
            controller.RenderTransform = new TransformGroup
            {
                Children = new TransformCollection
                {
                    new ScaleTransform(0.88, 0.88),
                    new TranslateTransform(0, 0)
                }
            };
            Canvas.SetLeft(controller, 310);
            Canvas.SetTop(controller, 46);
            canvas.Children.Add(controller);

            Brush shellFill = new LinearGradientBrush(
                Color.FromArgb(96, 238, 243, 252),
                Color.FromArgb(58, 142, 154, 180),
                90);
            Brush shellStroke = new SolidColorBrush(Color.FromArgb(230, 225, 236, 255));
            Brush detailFill = new SolidColorBrush(Color.FromArgb(92, 31, 38, 53));
            Brush detailStroke = new SolidColorBrush(Color.FromArgb(185, 225, 236, 255));

            AddSvgPath(controller, "M505.765,150.961c-16.255-10.392-4.528-16.328-21.353-29.192s-85.104-34.639-96.983-24.743s-25.233,11.873-25.233,11.873 h-72.112h-0.122h-72.118c0,0-13.36-1.977-25.233-11.873c-11.873-9.896-80.16,11.873-96.983,24.743 c-16.824,12.864-5.098,18.801-21.353,29.192C58.02,161.353,15.467,304.843,15.467,304.843s-55.417,159.823,43.544,179.12 c0,0,24.241-15.337,45.025-40.08c7.778-9.26,18.33-19.97,29.627-29.78v-3.794c0-20.569,16.738-37.308,37.308-37.308h233.967 c18.514,0,33.923,13.556,36.818,31.261c8.213,3.825,14.309,11.42,16.188,20.453c6.812,6.573,13.017,13.177,18.054,19.168 c20.783,24.743,45.024,40.08,45.024,40.08c98.961-19.297,43.544-179.12,43.544-179.12S522.02,161.347,505.765,150.961z M438.047,148.335c13.728,0,24.89,11.169,24.89,24.89c0,13.721-11.162,24.89-24.89,24.89s-24.89-11.163-24.89-24.89 S424.319,148.335,438.047,148.335z M399.932,186.433c13.721,0,24.89,11.163,24.89,24.89s-11.162,24.89-24.89,24.89 s-24.891-11.169-24.891-24.89S386.204,186.433,399.932,186.433z M332.146,195.398c8.782,0,15.924,7.148,15.924,15.93 s-7.142,15.924-15.924,15.924s-15.925-7.142-15.925-15.924S323.364,195.398,332.146,195.398z M142.139,259.414 c-27.062,0-49.083-22.02-49.083-49.083c0-27.062,22.02-49.076,49.083-49.076c27.063,0,49.076,22.014,49.076,49.076 C191.215,237.394,169.201,259.414,142.139,259.414z M256.399,316.807c0,1.689-1.371,3.061-3.06,3.061h-22.448v22.454 c0,1.689-1.371,3.06-3.06,3.06h-24.235c-1.689,0-3.06-1.37-3.06-3.06v-22.454h-22.448c-1.689,0-3.06-1.371-3.06-3.061v-24.235 c0-1.688,1.371-3.06,3.06-3.06h22.448v-22.454c0-1.689,1.371-3.06,3.06-3.06h24.235c1.689,0,3.06,1.371,3.06,3.06v22.454h22.448 c1.689,0,3.06,1.371,3.06,3.06V316.807z M249.019,227.247c-8.782,0-15.924-7.142-15.924-15.924s7.142-15.931,15.924-15.931 s15.924,7.148,15.924,15.931S257.794,227.247,249.019,227.247z M290.022,177.271c-16.457,0-29.841-13.391-29.841-29.841 c0-16.45,13.391-29.841,29.841-29.841c16.45,0,29.841,13.391,29.841,29.841C319.863,163.88,306.479,177.271,290.022,177.271z M365.299,348.974c-27.063,0-49.077-22.02-49.077-49.082c0-27.063,22.014-49.077,49.077-49.077 c27.062,0,49.076,22.014,49.076,49.077C414.375,326.954,392.361,348.974,365.299,348.974z M438.047,276.311 c-13.728,0-24.89-11.169-24.89-24.89s11.162-24.89,24.89-24.89s24.89,11.163,24.89,24.89S451.774,276.311,438.047,276.311z M479.106,236.213c-13.728,0-24.891-11.169-24.891-24.89c0-13.721,11.163-24.89,24.891-24.89c13.721,0,24.89,11.163,24.89,24.89 S492.827,236.213,479.106,236.213z", shellFill, shellStroke, 2.1);

            AddSvgPath(controller, "M142.139,167.381c-23.69,0-42.962,19.266-42.962,42.957s19.272,42.962,42.962,42.962 c23.685,0,42.957-19.272,42.957-42.962S165.829,167.381,142.139,167.381z M142.139,243.575c-18.329,0-33.244-14.915-33.244-33.244 c0-18.329,14.915-33.244,33.244-33.244c18.33,0,33.244,14.915,33.244,33.244C175.383,228.661,160.474,243.575,142.139,243.575z", detailFill, detailStroke, 1.2);
            AddSvgPath(controller, "M142.139,183.213c-14.957,0-27.124,12.167-27.124,27.124c0,14.957,12.167,27.124,27.124,27.124 c14.958,0,27.124-12.167,27.124-27.124C169.263,195.38,157.096,183.213,142.139,183.213z", detailFill, detailStroke, 1.1);
            AddSvgPath(controller, "M365.299,256.941c-23.685,0-42.957,19.266-42.957,42.957s19.272,42.962,42.957,42.962 c23.684,0,42.956-19.271,42.956-42.962S388.982,256.941,365.299,256.941z M365.299,333.142c-18.33,0-33.244-14.921-33.244-33.25 c0-18.33,14.914-33.244,33.244-33.244c18.329,0,33.243,14.915,33.243,33.244C398.542,318.221,383.628,333.142,365.299,333.142z", detailFill, detailStroke, 1.2);
            AddSvgPath(controller, "M365.299,272.773c-14.958,0-27.124,12.167-27.124,27.124c0,14.957,12.166,27.13,27.124,27.13 c14.957,0,27.123-12.167,27.123-27.13C392.416,284.94,380.256,272.773,365.299,272.773z", detailFill, detailStroke, 1.1);
            AddSvgPath(controller, "M224.771,292.571v-22.454h-18.115v22.454c0,1.689-1.371,3.061-3.06,3.061h-22.448v18.115h22.448 c1.689,0,3.06,1.371,3.06,3.06v22.454h18.115v-22.454c0-1.688,1.371-3.06,3.06-3.06h22.448v-18.115h-22.448 C226.142,295.632,224.771,294.261,224.771,292.571z", detailFill, detailStroke, 1.1);
            AddSvgCircle(controller, 249.019, 211.323, 9.804, detailFill);
            AddSvgCircle(controller, 332.146, 211.323, 9.804, detailFill);
            AddSvgCircle(controller, 399.932, 211.323, 18.77, detailFill);
            AddSvgCircle(controller, 438.047, 173.226, 18.77, detailFill);
            AddSvgCircle(controller, 438.047, 251.421, 18.77, detailFill);
            AddSvgCircle(controller, 479.106, 211.323, 18.77, detailFill);

            AddFaceButton(canvas, 695, 267, "A", Color.FromRgb(82, 203, 116));
            AddFaceButton(canvas, 732, 232, "B", Color.FromRgb(234, 88, 92));
            AddFaceButton(canvas, 662, 232, "X", Color.FromRgb(82, 151, 232));
            AddFaceButton(canvas, 695, 198, "Y", Color.FromRgb(238, 205, 82));
            AddStick(canvas, 435, 231, "L");
            AddStick(canvas, 631, 310, "R");
            AddShoulder(canvas, 390, 128, "L1");
            AddShoulder(canvas, 662, 128, "R1");
            AddXboxGuideButton(canvas, 565, 176);

            AddCallout(canvas, 436, 130, 120, 92,
                "L1", pt ? "Voltar no historico" : "Browser back", lineBrush, textBrush, dimBrush, true);
            AddCallout(canvas, 708, 130, 902, 92,
                "R1", pt ? "Avancar no historico" : "Browser forward", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 565, 176, 472, 18,
                pt ? "Botao Xbox" : "Xbox button", pt ? "Minimiza para o Doorpi" : "Minimizes to Doorpi", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 435, 231, 96, 220,
                pt ? "Analogico esquerdo" : "Left stick", pt ? "Controla o mouse" : "Moves the mouse", lineBrush, textBrush, dimBrush, true);
            AddCallout(canvas, 631, 310, 584, 424,
                pt ? "Analogico direito" : "Right stick", pt ? "Controla o scroll" : "Controls scroll", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 695, 198, 858, 164,
                "Y", pt ? "Espaco / play quando disponivel" : "Space / play when available", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 732, 232, 858, 238,
                "B", pt ? "Pressionar: volta pagina\nSegurar: fecha o app" : "Press: page back\nHold: close app", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 662, 232, 858, 304,
                "X", pt ? "Clique direito" : "Right click", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 695, 267, 858, 430,
                "A", pt ? "Clique do mouse" : "Mouse click", lineBrush, textBrush, dimBrush);

            return viewbox;
        }

        private static void AddSvgPath(Canvas canvas, string data, Brush fill, Brush? stroke, double thickness)
        {
            canvas.Children.Add(new ShapePath
            {
                Data = Geometry.Parse(data),
                Fill = fill,
                Stroke = stroke,
                StrokeThickness = thickness,
                Stretch = Stretch.None
            });
        }

        private static void AddSvgCircle(Canvas canvas, double cx, double cy, double r, Brush fill)
        {
            var circle = new System.Windows.Shapes.Ellipse
            {
                Width = r * 2,
                Height = r * 2,
                Fill = fill
            };
            Canvas.SetLeft(circle, cx - r);
            Canvas.SetTop(circle, cy - r);
            canvas.Children.Add(circle);
        }

        private static void AddXboxGuideButton(Canvas canvas, double cx, double cy)
        {
            var outer = new System.Windows.Shapes.Ellipse
            {
                Width = 44,
                Height = 44,
                Fill = new SolidColorBrush(Color.FromRgb(238, 243, 252)),
                Stroke = new SolidColorBrush(Color.FromArgb(170, 255, 255, 255)),
                StrokeThickness = 1.5
            };
            Canvas.SetLeft(outer, cx - 22);
            Canvas.SetTop(outer, cy - 22);
            canvas.Children.Add(outer);

            var logo = new ShapePath
            {
                Data = Geometry.Parse("M11.9 9.3c-5.1-5.1-6.4-4-6.4-4C2.7 8 1 11.8 1 16c0 3.4 1.1 6.6 3.1 9.1h.1V25C3 21.5 8.9 12.9 11.9 9.3zm14.6-4s-1.3-1.1-6.4 3.9c3 3.6 8.9 12.2 7.7 15.7v.1h.1c1.9-2.5 3.1-5.7 3.1-9.1 0-4.1-1.7-7.9-4.5-10.6zM16 5.4c.5-.2 4.9-2.8 7.8-2.1h.1v-.1C21.5 1.8 19 1 16 1s-5.5.8-7.8 2.2v.1h.1c2.5-.6 6.6 1.5 7.7 2.1zm0 7.7c0-.1 0-.1 0 0C11.4 16.5 3.7 25 6.1 27.3 8.8 29.6 12.2 31 16 31s7.2-1.4 9.9-3.7c2.3-2.4-5.4-10.8-9.9-14.2z"),
                Fill = new SolidColorBrush(Color.FromRgb(22, 28, 40)),
                Stretch = Stretch.None,
                RenderTransform = new TransformGroup
                {
                    Children = new TransformCollection
                    {
                        new ScaleTransform(0.86, 0.86),
                        new TranslateTransform(cx - 14, cy - 14)
                    }
                }
            };
            canvas.Children.Add(logo);
        }

        private FrameworkElement BuildWebAppControllerDiagram(bool pt)
        {
            var viewbox = new Viewbox
            {
                Stretch = Stretch.Uniform,
                MaxHeight = 560,
                Margin = new Thickness(0, 14, 0, 2)
            };

            var canvas = new Canvas { Width = 1120, Height = 540 };
            viewbox.Child = canvas;

            Brush bodyFill = new LinearGradientBrush(
                Color.FromRgb(238, 242, 250),
                Color.FromRgb(148, 158, 178),
                90);
            Brush bodyStroke = new SolidColorBrush(Color.FromArgb(185, 255, 255, 255));
            Brush textBrush = new SolidColorBrush(Color.FromArgb(235, 255, 255, 255));
            Brush dimBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255));
            Brush lineBrush = new SolidColorBrush(Color.FromArgb(190, 132, 211, 255));

            var body = new ShapePath
            {
                Data = Geometry.Parse("M358,178 C407,118 484,132 520,166 C548,191 572,191 600,166 C636,132 713,118 762,178 C809,236 845,368 797,412 C754,452 714,391 679,346 C654,314 632,308 560,308 C488,308 466,314 441,346 C406,391 366,452 323,412 C275,368 311,236 358,178 Z"),
                Fill = bodyFill,
                Stroke = bodyStroke,
                StrokeThickness = 2
            };
            canvas.Children.Add(body);

            AddShoulder(canvas, 375, 126, "L1");
            AddShoulder(canvas, 665, 126, "R1");
            AddStick(canvas, 425, 258, "L");
            AddStick(canvas, 645, 258, "R");
            AddDpad(canvas, 482, 325);
            AddFaceButton(canvas, 726, 247, "Y", Color.FromRgb(238, 205, 82));
            AddFaceButton(canvas, 684, 289, "X", Color.FromRgb(82, 151, 232));
            AddFaceButton(canvas, 768, 289, "B", Color.FromRgb(234, 88, 92));
            AddFaceButton(canvas, 726, 331, "A", Color.FromRgb(82, 203, 116));
            AddSmallButton(canvas, 531, 242, "≡");
            AddSmallButton(canvas, 589, 242, "⋯");

            AddCallout(canvas, 724, 331, 880, 392,
                "A", pt ? "Clique do mouse" : "Mouse click", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 768, 289, 870, 224,
                "B", pt ? "Pressionar: volta pagina\nSegurar: fecha o app" : "Press: page back\nHold: close app", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 425, 258, 148, 220,
                pt ? "Analogico esquerdo" : "Left stick", pt ? "Controla o mouse" : "Moves the mouse", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 645, 258, 836, 122,
                pt ? "Analogico direito" : "Right stick", pt ? "Controla o scroll" : "Controls scroll", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 684, 289, 146, 360,
                "X", pt ? "Clique direito" : "Right click", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 375, 126, 148, 108,
                "L1", pt ? "Voltar no historico" : "Browser back", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 665, 126, 838, 52,
                "R1", pt ? "Avancar no historico" : "Browser forward", lineBrush, textBrush, dimBrush);
            AddCallout(canvas, 726, 247, 884, 306,
                "Y", pt ? "Espaco / play quando disponivel" : "Space / play when available", lineBrush, textBrush, dimBrush);

            return viewbox;
        }

        private static void AddShoulder(Canvas canvas, double x, double y, string text)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = 92,
                Height = 36,
                RadiusX = 18,
                RadiusY = 18,
                Fill = new SolidColorBrush(Color.FromArgb(92, 225, 232, 245)),
                Stroke = new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)),
                StrokeThickness = 2
            };
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            canvas.Children.Add(rect);
            AddCanvasText(canvas, text, x, y + 7, 92, 18, Brushes.Black, 14, FontWeights.Bold);
        }

        private static void AddStick(Canvas canvas, double cx, double cy, string text)
        {
            var outer = new System.Windows.Shapes.Ellipse
            {
                Width = 74,
                Height = 74,
                Fill = new SolidColorBrush(Color.FromArgb(82, 48, 55, 70)),
                Stroke = new SolidColorBrush(Color.FromArgb(205, 225, 236, 255)),
                StrokeThickness = 2.4
            };
            Canvas.SetLeft(outer, cx - 37);
            Canvas.SetTop(outer, cy - 37);
            canvas.Children.Add(outer);

            var inner = new System.Windows.Shapes.Ellipse
            {
                Width = 42,
                Height = 42,
                Fill = new SolidColorBrush(Color.FromArgb(88, 23, 27, 38)),
                Stroke = new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)),
                StrokeThickness = 1.4
            };
            Canvas.SetLeft(inner, cx - 21);
            Canvas.SetTop(inner, cy - 21);
            canvas.Children.Add(inner);
            AddCanvasText(canvas, text, cx - 18, cy - 10, 36, 20, new SolidColorBrush(Color.FromArgb(210, 255, 255, 255)), 12, FontWeights.Bold);
        }

        private static void AddDpad(Canvas canvas, double x, double y)
        {
            var v = new System.Windows.Shapes.Rectangle { Width = 26, Height = 78, RadiusX = 7, RadiusY = 7, Fill = new SolidColorBrush(Color.FromRgb(38, 44, 58)) };
            var h = new System.Windows.Shapes.Rectangle { Width = 78, Height = 26, RadiusX = 7, RadiusY = 7, Fill = new SolidColorBrush(Color.FromRgb(38, 44, 58)) };
            Canvas.SetLeft(v, x + 26);
            Canvas.SetTop(v, y);
            Canvas.SetLeft(h, x);
            Canvas.SetTop(h, y + 26);
            canvas.Children.Add(v);
            canvas.Children.Add(h);
        }

        private static void AddFaceButton(Canvas canvas, double cx, double cy, string text, Color color)
        {
            var circle = new System.Windows.Shapes.Ellipse
            {
                Width = 42,
                Height = 42,
                Fill = new SolidColorBrush(Color.FromArgb(108, 232, 238, 248)),
                Stroke = new SolidColorBrush(Color.FromArgb(205, 255, 255, 255)),
                StrokeThickness = 1.7
            };
            Canvas.SetLeft(circle, cx - 21);
            Canvas.SetTop(circle, cy - 21);
            canvas.Children.Add(circle);
            AddCanvasText(canvas, text, cx - 16, cy - 10, 32, 20, new SolidColorBrush(color), 15, FontWeights.Black);
        }

        private static void AddSmallButton(Canvas canvas, double cx, double cy, string text)
        {
            var pill = new System.Windows.Shapes.Ellipse
            {
                Width = 34,
                Height = 22,
                Fill = new SolidColorBrush(Color.FromRgb(70, 78, 96)),
                Stroke = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                StrokeThickness = 1
            };
            Canvas.SetLeft(pill, cx - 17);
            Canvas.SetTop(pill, cy - 11);
            canvas.Children.Add(pill);
            AddCanvasText(canvas, text, cx - 17, cy - 10, 34, 18, Brushes.White, 12, FontWeights.Bold);
        }

        private static void AddCallout(Canvas canvas, double sx, double sy, double tx, double ty, string title, string desc, Brush lineBrush, Brush titleBrush, Brush descBrush, bool lineToTextEnd = false)
        {
            const double textWidth = 210;
            var textAlignment = lineToTextEnd ? TextAlignment.Right : TextAlignment.Left;
            var line = new System.Windows.Shapes.Line
            {
                X1 = sx,
                Y1 = sy,
                X2 = lineToTextEnd ? tx + textWidth : tx,
                Y2 = ty + 12,
                Stroke = lineBrush,
                StrokeThickness = 1.7,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round
            };
            canvas.Children.Add(line);

            var dot = new System.Windows.Shapes.Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = lineBrush
            };
            Canvas.SetLeft(dot, sx - 4);
            Canvas.SetTop(dot, sy - 4);
            canvas.Children.Add(dot);

            var stack = new StackPanel { Width = textWidth };
            stack.Children.Add(new TextBlock
            {
                Text = title,
                Width = textWidth,
                Foreground = titleBrush,
                FontSize = 18,
                FontWeight = FontWeights.Black,
                TextAlignment = textAlignment,
                TextWrapping = TextWrapping.Wrap
            });
            stack.Children.Add(new TextBlock
            {
                Text = desc,
                Width = textWidth,
                Foreground = descBrush,
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                LineHeight = 17,
                TextAlignment = textAlignment,
                TextWrapping = TextWrapping.Wrap
            });
            Canvas.SetLeft(stack, tx);
            Canvas.SetTop(stack, ty);
            canvas.Children.Add(stack);
        }

        private static void AddCanvasText(Canvas canvas, string text, double x, double y, double width, double height, Brush foreground, double fontSize, FontWeight weight)
        {
            var tb = new TextBlock
            {
                Text = text,
                Width = width,
                Height = height,
                Foreground = foreground,
                FontSize = fontSize,
                FontWeight = weight,
                TextAlignment = TextAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            canvas.Children.Add(tb);
        }

        private ShapePath BuildProgressArcPath(double size, double thickness, double progress, Brush stroke)
        {
            return new ShapePath
            {
                Data = BuildArcGeometry(size, thickness, -90, Math.Max(0.1, Math.Min(359.9, 360 * progress))),
                Width = size,
                Height = size,
                StrokeThickness = thickness,
                Stroke = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private Geometry BuildArcGeometry(double size, double thickness, double startAngle, double sweepAngle)
        {
            var geometry = new PathGeometry();
            double radius = (size - thickness) / 2.0;
            var center = new Point(size / 2.0, size / 2.0);
            var start = PointOnCircle(center, radius, startAngle);
            var end = PointOnCircle(center, radius, startAngle + sweepAngle);

            var figure = new PathFigure
            {
                StartPoint = start,
                IsClosed = false,
                IsFilled = false
            };
            figure.Segments.Add(new ArcSegment
            {
                Point = end,
                Size = new Size(radius, radius),
                RotationAngle = 0,
                IsLargeArc = Math.Abs(sweepAngle) > 180,
                SweepDirection = sweepAngle >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                IsStroked = true
            });
            geometry.Figures.Add(figure);
            return geometry;
        }

        private void UpdateWebAppCloseHoldOverlay(double progress)
        {
            Dispatcher.InvokeAsync(() =>
            {
                EnsureWebAppCloseHoldPopup();
                if (_webAppCloseHoldOverlay == null || _webAppCloseHoldProgressArc == null)
                    return;

                progress = Math.Clamp(progress, 0, 1);
                _webAppCloseHoldProgressArc.Data = BuildArcGeometry(108, 5, -90, Math.Max(0.1, Math.Min(359.9, 360 * progress)));
                if (progress > 0)
                {
                    PositionWebAppCloseHoldPopup();
                    if (_webAppCloseHoldOverlay.Visibility != Visibility.Visible)
                        _webAppCloseHoldOverlay.Visibility = Visibility.Visible;
                    _webAppCloseHoldOverlay.Opacity = Math.Min(1, Math.Max(0.18, progress));
                    if (_webAppCloseHoldPopup != null && !_webAppCloseHoldPopup.IsOpen)
                        _webAppCloseHoldPopup.IsOpen = true;
                }
                else
                {
                    _webAppCloseHoldOverlay.Opacity = 0;
                    _webAppCloseHoldOverlay.Visibility = Visibility.Collapsed;
                    if (_webAppCloseHoldPopup != null)
                        _webAppCloseHoldPopup.IsOpen = false;
                }
            });
        }

        private void HideWebAppCloseHoldOverlay() => UpdateWebAppCloseHoldOverlay(0);

        private void EnsureWebAppCloseHoldPopup()
        {
            if (_webAppCloseHoldPopup != null && _webAppCloseHoldOverlay != null && _webAppCloseHoldProgressArc != null)
                return;

            var target = _webAppCloseHoldPlacementTarget ?? (_webAppWindow?.Content as FrameworkElement) ?? RootGrid;
            _webAppCloseHoldPlacementTarget = target;
            _webAppCloseHoldOverlay = BuildWebAppCloseHoldOverlay();
            _webAppCloseHoldOverlay.Margin = new Thickness(0);
            _webAppCloseHoldPopup = new Popup
            {
                PlacementTarget = target,
                Placement = PlacementMode.Relative,
                StaysOpen = true,
                AllowsTransparency = true,
                IsHitTestVisible = false,
                Child = _webAppCloseHoldOverlay
            };
        }

        private void PositionWebAppCloseHoldPopup()
        {
            if (_webAppCloseHoldPopup == null) return;
            var target = _webAppCloseHoldPlacementTarget ?? _webAppCloseHoldPopup.PlacementTarget as FrameworkElement;
            double width = target?.ActualWidth > 0 ? target.ActualWidth : SystemParameters.PrimaryScreenWidth;
            double height = target?.ActualHeight > 0 ? target.ActualHeight : SystemParameters.PrimaryScreenHeight;
            _webAppCloseHoldPopup.HorizontalOffset = Math.Max(0, (width - 132) / 2);
            _webAppCloseHoldPopup.VerticalOffset = Math.Max(0, height - 132 - 54);
        }

        private Grid BuildWebAppLoadingOverlay(string appName, string logoImg)
        {
            var overlay = new Grid
            {
                Background = new SolidColorBrush(Color.FromRgb(3, 5, 13)),
                Opacity = 1,
                IsHitTestVisible = true
            };

            var stack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                MinWidth = 360
            };

            var logoSource = TryCreateWebAppLoadingLogoSource(logoImg);
            if (logoSource == null)
                logoSource = TryCreateWebAppLoadingLogoSource(ResolveNativeWebAppLogoFallback(appName));
            if (logoSource != null)
            {
                stack.Children.Add(new Image
                {
                    Source = logoSource,
                    Width = 360,
                    MaxHeight = 180,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 58)
                });
            }
            else
            {
                stack.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(appName) ? "Doorpi" : appName,
                    Foreground = Brushes.White,
                    FontSize = 46,
                    FontWeight = FontWeights.SemiBold,
                    TextAlignment = TextAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 0, 0, 58)
                });
            }

            stack.Children.Add(BuildWebAppLoadingSpinner(appName));

            overlay.Children.Add(stack);
            return overlay;
        }

        private ImageSource? TryCreateWebAppLoadingLogoSource(string logoImg)
        {
            try
            {
                string resolved = ResolveDoorpiImageForWpf(logoImg);
                if (string.IsNullOrWhiteSpace(resolved)) return null;

                var bitmap = new System.Windows.Media.Imaging.BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(resolved, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return bitmap;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WebAppLoading] Falha ao carregar logo: " + ex.Message);
                return null;
            }
        }

        private string ResolveDoorpiImageForWpf(string image)
        {
            if (string.IsNullOrWhiteSpace(image)) return "";
            if (image.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase))
            {
                string relative = image["https://app.local/".Length..].Replace('/', Path.DirectorySeparatorChar);
                string wwwroot = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot"));
                string local = Path.GetFullPath(Path.Combine(wwwroot, relative));
                if (local.StartsWith(wwwroot, StringComparison.OrdinalIgnoreCase) && File.Exists(local))
                    return local;
                return "";
            }
            if (image.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase))
            {
                string relative = image["https://data.local/".Length..].Replace('/', Path.DirectorySeparatorChar);
                string local = Path.GetFullPath(Path.Combine(dataFolder, relative));
                string root = Path.GetFullPath(dataFolder);
                if (local.StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(local))
                    return local;
                return "";
            }
            if (File.Exists(image)) return Path.GetFullPath(image);
            if (Uri.TryCreate(image, UriKind.Absolute, out var uri))
                return uri.ToString();
            return "";
        }

        private string ResolveNativeWebAppLogoFallback(string appName)
        {
            string key = (appName ?? "").Trim().ToLowerInvariant();
            string folder = key switch
            {
                var value when value.Contains("youtube") => "youtube",
                var value when value.Contains("netflix") => "netflix",
                var value when value.Contains("twitch") => "twitch",
                var value when value.Contains("kick") => "kick",
                var value when value.Contains("disney") => "disneyplus",
                var value when value.Contains("prime") => "primevideo",
                var value when value.Contains("apple") => "appletv",
                var value when value.Contains("max") => "max",
                var value when value.Contains("crunchy") => "crunchyroll",
                _ => ""
            };
            return string.IsNullOrWhiteSpace(folder)
                ? ""
                : $"https://app.local/native-assets/{folder}/logo.png";
        }

        private FrameworkElement BuildWebAppLoadingSpinner(string appName)
        {
            var accent = GetWebAppLoadingAccent(appName);
            var bright = Color.FromRgb(
                (byte)Math.Min(255, accent.R + 28),
                (byte)Math.Min(255, accent.G + 28),
                (byte)Math.Min(255, accent.B + 28));
            var deep = Color.FromRgb(
                (byte)Math.Max(0, accent.R - 42),
                (byte)Math.Max(0, accent.G - 42),
                (byte)Math.Max(0, accent.B - 42));

            var spinner = new Grid
            {
                Width = 154,
                Height = 154,
                HorizontalAlignment = HorizontalAlignment.Center,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new RotateTransform(0),
                Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    Color = accent,
                    BlurRadius = 16,
                    ShadowDepth = 0,
                    Opacity = 0.46
                }
            };

            spinner.Children.Add(BuildSpinnerArcPath(
                150,
                18,
                -128,
                286,
                new SolidColorBrush(Color.FromArgb(34, deep.R, deep.G, deep.B))));

            var arcBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0.18, 0.16),
                EndPoint = new Point(0.88, 0.92)
            };
            arcBrush.GradientStops.Add(new GradientStop(Color.FromArgb(255, bright.R, bright.G, bright.B), 0.00));
            arcBrush.GradientStops.Add(new GradientStop(Color.FromArgb(255, accent.R, accent.G, accent.B), 0.54));
            arcBrush.GradientStops.Add(new GradientStop(Color.FromArgb(214, deep.R, deep.G, deep.B), 1.00));

            spinner.Children.Add(BuildSpinnerArcPath(150, 16, -128, 286, arcBrush));

            var rotate = new DoubleAnimation
            {
                From = 0,
                To = 360,
                Duration = TimeSpan.FromSeconds(1.18),
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = null
            };
            ((RotateTransform)spinner.RenderTransform).BeginAnimation(RotateTransform.AngleProperty, rotate);

            return spinner;
        }

        private FrameworkElement BuildSpinnerArcPath(double size, double thickness, double startAngle, double sweepAngle, Brush stroke)
        {
            var geometry = new PathGeometry();
            double radius = (size - thickness) / 2.0;
            var center = new Point(size / 2.0, size / 2.0);
            var start = PointOnCircle(center, radius, startAngle);
            var end = PointOnCircle(center, radius, startAngle + sweepAngle);

            var figure = new PathFigure
            {
                StartPoint = start,
                IsClosed = false,
                IsFilled = false
            };
            figure.Segments.Add(new ArcSegment
            {
                Point = end,
                Size = new Size(radius, radius),
                RotationAngle = 0,
                IsLargeArc = Math.Abs(sweepAngle) > 180,
                SweepDirection = sweepAngle >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise,
                IsStroked = true
            });
            geometry.Figures.Add(figure);

            return new ShapePath
            {
                Data = geometry,
                Width = size,
                Height = size,
                StrokeThickness = thickness,
                Stroke = stroke,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
        }

        private static Point PointOnCircle(Point center, double radius, double angleDegrees)
        {
            double radians = angleDegrees * Math.PI / 180.0;
            return new Point(
                center.X + radius * Math.Cos(radians),
                center.Y + radius * Math.Sin(radians));
        }

        private static Color GetWebAppLoadingAccent(string appName)
        {
            string key = (appName ?? "").Trim().ToLowerInvariant();
            if (key.Contains("netflix")) return Color.FromRgb(229, 9, 20);
            if (key.Contains("youtube")) return Color.FromRgb(255, 0, 0);
            if (key.Contains("prime")) return Color.FromRgb(0, 168, 225);
            if (key.Contains("disney")) return Color.FromRgb(68, 156, 255);
            if (key.Contains("twitch")) return Color.FromRgb(145, 70, 255);
            if (key.Contains("kick")) return Color.FromRgb(83, 252, 24);
            if (key.Contains("crunchy")) return Color.FromRgb(244, 117, 33);
            if (key.Contains("max")) return Color.FromRgb(82, 112, 255);
            if (key.Contains("apple")) return Color.FromRgb(230, 236, 255);
            return Color.FromRgb(0, 153, 255);
        }

        private async Task ReleaseWebAppLoadingOverlayAsync()
        {
            if (!_webAppLoadingActive || _webAppLoadingReleaseStarted)
                return;

            _webAppLoadingReleaseStarted = true;

            var elapsed = DateTime.UtcNow - _webAppLoadingStartedAtUtc;
            var minDuration = TimeSpan.FromMilliseconds(1400);
            if (elapsed < minDuration)
                await Task.Delay(minDuration - elapsed);

            ClosePopupWindowAndDispose();

            var overlay = _webAppLoadingOverlay;
            if (overlay == null)
            {
                _webAppLoadingActive = false;
                return;
            }

            await Dispatcher.InvokeAsync(() =>
            {
                var fade = new DoubleAnimation
                {
                    To = 0,
                    Duration = TimeSpan.FromMilliseconds(280),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                };
                fade.Completed += (_, _) =>
                {
                    overlay.Visibility = Visibility.Collapsed;
                    overlay.IsHitTestVisible = false;
                    _webAppLoadingActive = false;
                };
                overlay.BeginAnimation(OpacityProperty, fade);
            });
        }

        private async Task OpenWebViewInlineAsync(string url, bool isYouTube = false, string appName = "", string heroImg = "", string gridImg = "", bool isGenericBrowser = false, string logoImg = "", SteamConnectAttempt? steamConnection = null, SteamGridBrowser? steamGridBrowser = null, SocialLinkAttempt? socialLink = null)
        {
            string openingUser = currentUserId;
            long openingGeneration = Interlocked.Read(ref _themeProfileGeneration);
            bool SameProfile() => openingUser == currentUserId &&
                                  openingGeneration == Interlocked.Read(ref _themeProfileGeneration);
            if (isYouTube) await EasyListLoad.Value;
            if (!SameProfile()) return;
            ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
            HideWebAppCloseHoldOverlay();

            bool isUtility = steamConnection != null || steamGridBrowser != null || socialLink != null || url.Contains("chromewebstore.google.com");
            bool isTrailerCapture = isGenericBrowser && _genericBrowserCaptureWebAppUrl &&
                                    string.Equals(_genericBrowserCaptureTarget, "gameTrailer", StringComparison.OrdinalIgnoreCase);

            if (_ytWebView != null)
            {
                if (isUtility && _webAppWindow == null && steamConnection == null && steamGridBrowser == null && socialLink == null)
                {
                    Panel.SetZIndex(_ytWebView, 1000);
                    _ytWebView.Visibility = Visibility.Visible;
                    _ytWebView.Focus();
                    return;
                }
                else if (_webAppWindow != null)
                {
                    if (_currentWebAppUrl == url)
                    {
                        var existingView = _ytWebView;
                        SendGameLaunchStatus("gameLaunching", appName, heroImg, gridImg, "app");

                        _webAppWindow.WindowState = WindowState.Maximized;
                        if (isYouTube)
                        {
                            if (!IsSystemCursorHidden()) EnsureCursorHidden();
                            _mainScreenMouseVisible = false;
                            IntPtr youtubeWindow = new System.Windows.Interop.WindowInteropHelper(_webAppWindow).Handle;
                            ParkCursorAtPrimaryScreenBottomLeft();
                            ScheduleYouTubeCursorParking(youtubeWindow);
                        }
                        _webAppWindow.Activate();
                        _ytWebView.Focus();
                        _ytWebView.CoreWebView2?.ExecuteScriptAsync("window.focus();");

                        SendGameLaunchStatus("gameLaunchReady");
                        await Task.Delay(800);
                        if (!SameProfile() || !ReferenceEquals(existingView, _ytWebView) || _ytClosing) return;

                        ReleaseDoorpiTopmost();
                        if (this.WindowState != WindowState.Minimized)
                            this.WindowState = WindowState.Minimized;
                        StartMediaControllerMode();

                        if (!isYouTube)
                            EnsureCursorVisible();

                        SendGameLaunchStatus("gameLaunchDone");
                        return;
                    }
                    else
                    {
                        CloseYouTubeInline();
                        await Task.Delay(300);
                    }
                }
                else
                {
                    CloseYouTubeInline();
                    await Task.Delay(300);
                }
            }

            if (!SameProfile() || _ytWebView != null) return;
            _currentWebAppUrl = url;

            if (!isUtility && !isTrailerCapture) SendGameLaunchStatus("gameLaunching", appName, heroImg, gridImg, "app");

            _ytClosing = false;
            _mediaWebViewProcessDegraded = false;
            _isCurrentSiteYouTube = isYouTube;
            _isGenericBrowserMode = isGenericBrowser;
            _vkbIsOpen = false;
            _vkbOwnerView = null;
            _webAppLoadingActive = false;
            _webAppLoadingReleaseStarted = false;
            _webAppLoadingOverlay = null;
            bool webAppReadySent = false;
            bool doorpiLaunchReleasedToWebApp = false;

            void ReleaseDoorpiLaunchToWebAppWindow()
            {
                if (doorpiLaunchReleasedToWebApp || isUtility || isTrailerCapture || _webAppWindow == null)
                    return;

                doorpiLaunchReleasedToWebApp = true;

                try
                {
                    if (_webAppWindow.WindowState == WindowState.Minimized)
                        _webAppWindow.WindowState = WindowState.Maximized;

                    _webAppWindow.Activate();
                    _ytWebView?.Focus();
                }
                catch { }

                SendGameLaunchStatus("gameLaunchDone");

                ReleaseDoorpiTopmost();
                _ = TrySuspendDoorpiHomeWebViewAsync();

                if (isYouTube && _webAppWindow != null)
                    ScheduleYouTubeCursorParking(new System.Windows.Interop.WindowInteropHelper(_webAppWindow).Handle);

                if (this.WindowState != WindowState.Minimized)
                    this.WindowState = WindowState.Minimized;
            }

            var permissionView = new WebView2
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
            };
            _ytWebView = permissionView;
            bool CurrentView() => !_ytClosing && ReferenceEquals(permissionView, _ytWebView) && SameProfile();

            async Task MarkWebAppReadyAsync(bool allowTutorial)
            {
                if (webAppReadySent || !CurrentView())
                    return;

                webAppReadySent = true;
                ReleaseDoorpiLaunchToWebAppWindow();
                await ReleaseWebAppLoadingOverlayAsync();
                if (allowTutorial && !isYouTube && CurrentView())
                    Dispatcher.Invoke(TryShowWebAppTutorial);
            }

            try { _ytWebView.DefaultBackgroundColor = System.Drawing.Color.Black; } catch { }

            if (isUtility)
            {
                webView.Visibility = Visibility.Collapsed;
                _ = TrySuspendDoorpiHomeWebViewAsync();
                Panel.SetZIndex(_ytWebView, 1000);
                RootGrid.Children.Add(_ytWebView);
                AttachWebAppCloseHoldOverlay(RootGrid);
            }
            else
            {
                _webAppWindow = new Window
                {
                    Title = string.IsNullOrEmpty(appName) ? "Doorpi Web App" : appName,
                    WindowStyle = WindowStyle.None,
                    WindowState = isTrailerCapture ? WindowState.Normal : WindowState.Maximized,
                    Width = isTrailerCapture ? Math.Min(1420, SystemParameters.WorkArea.Width * 0.82) : SystemParameters.WorkArea.Width,
                    Height = isTrailerCapture ? Math.Min(900, SystemParameters.WorkArea.Height * 0.82) : SystemParameters.WorkArea.Height,
                    MinWidth = isTrailerCapture ? Math.Min(760, SystemParameters.WorkArea.Width * 0.72) : 0,
                    MinHeight = isTrailerCapture ? Math.Min(500, SystemParameters.WorkArea.Height * 0.72) : 0,
                    WindowStartupLocation = isTrailerCapture ? WindowStartupLocation.CenterOwner : WindowStartupLocation.Manual,
                    ResizeMode = isTrailerCapture ? ResizeMode.NoResize : ResizeMode.CanResize,
                    Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(8, 10, 18)),
                    ShowInTaskbar = false,
                    Owner = isTrailerCapture ? this : null
                };

                if (isGenericBrowser)
                {
                    var browserShell = BuildGenericBrowserShell(_ytWebView, appName, logoImg);
                    if (!isTrailerCapture)
                        AttachWebAppCloseHoldOverlay(browserShell);
                    _webAppWindow.Content = browserShell;
                }
                else
                {
                    _webAppWindow.Content = BuildWebAppLoadingHost(_ytWebView, appName, logoImg);
                }

                _webAppWindow.Closed += (s, e) =>
                {
                    if (!_ytClosing) Dispatcher.Invoke(() => CloseYouTubeInline());
                };
                if (isTrailerCapture)
                {
                    _webAppWindow.PreviewKeyDown += (_, e) =>
                    {
                        if (e.Key != Key.Escape || _ytClosing)
                            return;

                        e.Handled = true;
                        CloseYouTubeInline(skipStoreCompletion: true);
                    };
                }
                _webAppWindow.Deactivated += (s, e) =>
                {
                    Interlocked.Exchange(ref _lastWebAppDeactivatedUtcTicks, DateTime.UtcNow.Ticks);
                };
                _webAppWindow.StateChanged += (s, e) =>
                {
                    // Se a janela de Web App foi minimizada, devolvemos o foco pro Doorpi!
                    if (CurrentView() && _webAppWindow?.WindowState == WindowState.Minimized)
                    {
                        StopMediaControllerMode();
                        ResumeDoorpiHomeWebView();
                        Dispatcher.Invoke(() => FocusDoorpiKeepSession());
                    }
                };

                _webAppWindow.Show();
                Interlocked.Exchange(
                    ref _activeWebAppWindowHandleValue,
                    new System.Windows.Interop.WindowInteropHelper(_webAppWindow).Handle.ToInt64());
                if (isYouTube)
                {
                    if (!IsSystemCursorHidden()) EnsureCursorHidden();
                    _mainScreenMouseVisible = false;
                    IntPtr youtubeWindow = new(Interlocked.Read(ref _activeWebAppWindowHandleValue));
                    ParkCursorAtPrimaryScreenBottomLeft();
                    ScheduleYouTubeCursorParking(youtubeWindow);
                }
                LogMediaControllerDiagnostic(
                    "web-window-handle-ready",
                    extra: $"hwnd=0x{Interlocked.Read(ref _activeWebAppWindowHandleValue):X}");
                await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Render);
            }

            if (!CurrentView()) return;
            MediaWebViewProfileIdentity profile = ResolveMediaWebViewProfile(url, isYouTube);
            var permissionContext = CreateMediaPermissionContext(profile, appName, isGenericBrowser, isUtility || isTrailerCapture);
            RegisterMediaWebViewProfile(profile);
            _activeMediaWebViewProfileName = profile.ProfileName;

            bool enableBrowserExtensions = !isYouTube && !isUtility;
            string defaultProcessPriority = "normal";
            var env = await GetMediaWebViewEnvironmentAsync(isYouTube);
            if (!CurrentView()) return;
            _activeMediaWebViewEnvironment = env;
            if (isGenericBrowser)
                _genericBrowserEnvironment = env;
            await EnsureWebViewWithProfileAsync(permissionView, env, profile.ProfileName);
            if (currentUserId != permissionContext.UserId || !CurrentView()) return;
            if (steamConnection != null) await AttachSteamConnectAsync(permissionView.CoreWebView2, steamConnection);
            if (socialLink != null) await AttachSocialLinkAsync(permissionView.CoreWebView2, socialLink);
            if (steamGridBrowser != null)
            {
                permissionView.ZoomFactor = 1.35;
                await AttachSteamGridBrowserAsync(permissionView.CoreWebView2, steamGridBrowser);
            }
            if (!CurrentView()) return;
            await ConfigureWebPermissionsAsync(permissionView.CoreWebView2, permissionContext);
            if (!CurrentView()) return;
            await RestoreRetainedMediaSessionCookiesAsync(
                permissionView.CoreWebView2,
                profile.ProfileName,
                url);
            if (!CurrentView()) return;
            LogWebViewDiagnostic(
                $"profile-open name={profile.ProfileName} owner={profile.OwnerUserId} app={profile.AppKey} kind={profile.EnvironmentKind}");
            LogWebViewProcessSnapshot($"open-start url={url} generic={isGenericBrowser} youtube={isYouTube} utility={isUtility}", _ytWebView.CoreWebView2);
            await AttachMediaWebViewDiagnosticsAsync(_ytWebView.CoreWebView2, url, appName, isGenericBrowser, isYouTube, isUtility);
            if (!CurrentView()) return;
            QueueWebViewProcessPriorityNormalization(_ytWebView.CoreWebView2, "open-start", defaultProcessPriority);
            try
            {
                string folderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot");
                _ytWebView.CoreWebView2.SetVirtualHostNameToFolderMapping(
                    "app.local", folderPath, CoreWebView2HostResourceAccessKind.Allow);
                AttachStateResourceHost(_ytWebView.CoreWebView2, trustedHome: false);
            }
            catch { }

            var trackingPreventionLevel = (!isYouTube && !isUtility)
                ? CoreWebView2TrackingPreventionLevel.None
                : CoreWebView2TrackingPreventionLevel.Balanced;
            _ytWebView.CoreWebView2.Profile.PreferredTrackingPreventionLevel = trackingPreventionLevel;
            LogWebViewSiteDiagnostic($"tracking-prevention level={trackingPreventionLevel} url={TruncateForLog(url)}");

            _ytWebView.CoreWebView2.NewWindowRequested += OnNewWindowRequested;
            _ytWebView.CoreWebView2.ProcessFailed += OnMediaWebViewProcessFailed;
            if (enableBrowserExtensions)
                await LoadExtensionsAsync(_ytWebView.CoreWebView2);
            if (!CurrentView()) return;

            if (isYouTube)
            {
                _ytWebView.CoreWebView2.Settings.UserAgent = YT_UA;
                LogWebViewSiteDiagnostic($"user-agent mode=youtube value={TruncateForLog(YT_UA)}");
            }
            else
            {
                string nativeUserAgent = await BuildBrandedUserAgentAsync(_ytWebView.CoreWebView2);
                _ytWebView.CoreWebView2.Settings.UserAgent = nativeUserAgent;
                LogWebViewSiteDiagnostic($"user-agent mode=native value={TruncateForLog(nativeUserAgent)}");
            }
            ApplyProductionWebViewSettings(_ytWebView.CoreWebView2, allowDefaultContextMenus: true);

            if (isGenericBrowser)
            {
                try
                {
                    Directory.CreateDirectory(UserDownloadsFolder);
                    _ytWebView.CoreWebView2.Profile.DefaultDownloadFolderPath = UserDownloadsFolder;
                }
                catch { }

                _ytWebView.CoreWebView2.DownloadStarting += OnGenericBrowserDownloadStarting;
                _ytWebView.CoreWebView2.ContainsFullScreenElementChanged += OnGenericBrowserContainsFullScreenElementChanged;
            }

            RegisterMediaWebResourceInterception(_ytWebView.CoreWebView2, isYouTube, isUtility);
            _ytWebView.CoreWebView2.WebMessageReceived += YtOnWebMessageReceived;

            if (!isUtility)
            {
                _ytWebView.CoreWebView2.DocumentTitleChanged += (s, _) =>
                {
                    if (!CurrentView()) return;
                    string title = _ytWebView?.CoreWebView2?.DocumentTitle ?? "";
                    if (isGenericBrowser)
                    {
                        UpdateGenericBrowserActiveTab(title: title);
                        Dispatcher.Invoke(UpdateGenericBrowserChrome);
                    }
                    if (!string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(_currentWebAppUrl))
                        DiscordRpcManager.Instance.UpdateState("media", _currentWebAppUrl, title);
                };
            }
            _ytWebView.CoreWebView2.NavigationStarting += (s, e) =>
            {
                if (!CurrentView()) return;
                if (isGenericBrowser)
                    LogMediaControllerDiagnostic("navigation-starting", extra: $"uri={TruncateForLog(e.Uri ?? "", 260)} redirect={e.IsRedirected} user={e.IsUserInitiated}");

                if (isGenericBrowser)
                    RequestMediaMouseInputAbort();

                if (_vkbOwnerView == _ytWebView ||
                    _genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None ||
                    (_isGenericBrowserMode && _vkbIsOpen))
                {
                    ResetGenericBrowserKeyboardForNavigation();
                }

                string sourceBefore = _ytWebView?.CoreWebView2?.Source ?? "";
                LogWebViewSiteDiagnostic(
                    $"navigation-start uri={TruncateForLog(e.Uri ?? "")} userInitiated={e.IsUserInitiated} redirect={e.IsRedirected} sourceBefore={TruncateForLog(sourceBefore)}");

                if (isGenericBrowser && !string.IsNullOrWhiteSpace(e.Uri))
                    UpdateGenericBrowserActiveTab(pendingUrl: e.Uri, isLoading: true);

            };

            _ytWebView.CoreWebView2.DOMContentLoaded += async (_, _) =>
            {
                if (!isUtility && !isYouTube)
                    await MarkWebAppReadyAsync(allowTutorial: true);
            };

            if (isYouTube)
            {
                await YtInjectAdBlockerAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
#if DEBUG
                await YtInjectStateLoggerAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
#endif
                await YtInjectGamepadAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
                await YtInjectZoomHackAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
                await YtInjectForceUserSelectionAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
                await YtInjectPlayerBackgroundAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
                _ytWebView.ZoomFactor = 0.3;
            }
            else
            {
                await YtInjectGenericSiteAsync(_ytWebView.CoreWebView2, isGenericBrowser);
            }

            if (!CurrentView()) return;
            if (!isUtility && !isGenericBrowser && CanTrackRegisteredMediaWebApp(_currentWebAppUrl ?? url))
            {
                await InjectNativeMediaActivityTrackerAsync(_ytWebView.CoreWebView2);
                if (!CurrentView()) return;
                AttachNativeMediaMetadataResponseProbe(_ytWebView.CoreWebView2, _currentWebAppUrl ?? url);
            }

            _ytWebView.CoreWebView2.NavigationCompleted += async (s, e) =>
            {
                if (!CurrentView() || s is not CoreWebView2 navigationCore) return;
                QueueWebViewProcessPriorityNormalization(navigationCore, "navigation-completed", defaultProcessPriority);
                LogWebViewSiteDiagnostic(
                    $"navigation-completed success={e.IsSuccess} status={e.HttpStatusCode} error={e.WebErrorStatus} source={TruncateForLog(navigationCore.Source ?? "")}");

                // O Spotify mantém parte da autenticação em cookies de sessão. O Chromium
                // não os reabre depois que o processo do Doorpi termina, portanto atualizamos
                // nosso cofre DPAPI logo depois dos redirects de login, sem depender do usuário
                // fechar o web app manualmente.
                if (e.IsSuccess && ShouldRetainMediaSessionCookies(navigationCore.Source))
                {
                    string sessionProfileName = profile.ProfileName;
                    string sessionSource = navigationCore.Source ?? "";
                    _ = CaptureRetainedMediaSessionCookiesAsync(
                        navigationCore,
                        sessionProfileName,
                        sessionSource,
                        force: true);
                    _ = CaptureRetainedMediaSessionCookiesAfterDelayAsync(
                        navigationCore,
                        sessionProfileName,
                        sessionSource);
                }

                if (isGenericBrowser)
                {
                    string currentSource = navigationCore.Source ?? _genericBrowserActiveTab.Url;
                    UpdateGenericBrowserActiveTab(
                        currentSource,
                        currentSource,
                        _ytWebView.CoreWebView2.DocumentTitle ?? _genericBrowserActiveTab.Title,
                        isLoading: false);
                    Dispatcher.Invoke(UpdateGenericBrowserChrome);

                }
                // Utilitários (SteamGridDB, Chrome Web Store): garante cursor visível após qualquer navegação
                if (isUtility)
                {
                    Dispatcher.Invoke(EnsureCursorVisible);
                    return;
                }

                if (!isUtility)
                    await MarkWebAppReadyAsync(allowTutorial: true);
            };

            if (isGenericBrowser)
                UpdateGenericBrowserActiveTab(url, url, "", isLoading: true);
            _ytWebView.CoreWebView2.Navigate(url);
            _ytWebView.Focus();
            _ytWebView.KeyDown += YtOnKeyDown;
            _ytWebView.KeyUp += YtOnKeyUp;
            if (isGenericBrowser)
                _ytWebView.GotFocus += OnGenericBrowserMainWebViewGotFocus;

            _ytWebView.CoreWebView2.SourceChanged += async (s, args) =>
            {
                if (!CurrentView()) return;
                QueueWebViewProcessPriorityNormalization(_ytWebView.CoreWebView2, "source-changed", defaultProcessPriority);

                string newUrl = _ytWebView.CoreWebView2.Source;
                if (isGenericBrowser)
                {
                    LogMediaControllerDiagnostic("source-changed", extra: $"url={TruncateForLog(newUrl, 260)}");
                    RequestMediaMouseInputAbort();
                    if (_genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None ||
                        _vkbOwnerView == _ytWebView ||
                        _vkbIsOpen)
                    {
                        ResetGenericBrowserKeyboardForNavigation();
                    }
                    UpdateGenericBrowserActiveTab(newUrl, newUrl);
                    Dispatcher.Invoke(UpdateGenericBrowserChrome);
                    if (_genericBrowserCaptureWebAppUrl &&
                        string.Equals(_genericBrowserCaptureTarget, "gameTrailer", StringComparison.OrdinalIgnoreCase) &&
                        IsYouTubeTrailerPageUrl(newUrl))
                    {
                        TryCompleteGenericBrowserWebAppUrlCapture(newUrl);
                        return;
                    }
                }

                if (newUrl.Contains("chromewebstore.google.com/detail/"))
                    await InjectInstalledExtensionsAsync(_ytWebView.CoreWebView2);
            };

            if (isYouTube)
            {
                if (!IsSystemCursorHidden()) EnsureCursorHidden();
                _mainScreenMouseVisible = false;
                ParkCursorAtPrimaryScreenBottomLeft();
            }
            else if (_mainScreenMouseVisible)
            {
                EnsureCursorHidden();
                _mainScreenMouseVisible = false;
            }
            if (!isYouTube)
                EnsureCursorVisible();

            if (isGenericBrowser)
                _ytWebView.Focus();

            StartMediaControllerMode();
            if (isYouTube && _webAppWindow != null)
                ScheduleYouTubeCursorParking(new System.Windows.Interop.WindowInteropHelper(_webAppWindow).Handle);
            SendRuntimeSessionsToUI();
        }
        private static async Task InjectNativeMediaActivityTrackerAsync(CoreWebView2 cw)
        {
            const string script = """
(function() {
    if (window.__doorpiMediaActivity) return;
    window.__doorpiMediaActivity = true;

    let lastState = '';
    let lastPayload = '';
    let publicMetadata = { key: '', title: '', image: '', sourceUrl: '' };
    let publicMetadataRequest = null;
    const networkMetadata = { title: '', seriesTitle: '', artwork: [], sourceUrl: '', matchedBy: '' };
    const youtubeCategoryByVideoId = new Map();
    const youtubeCategoryRequests = new Map();
    let providerChannelMetadata = { key: '', avatar: '', banner: '', livePreview: '', requestedAt: 0 };
    let providerChannelRequest = null;
    let playbackProbeMedia = null;
    let playbackProbePosition = 0;
    let playbackProbeAt = 0;

    function clean(value, maxLength) {
        const text = String(value || '').replace(/\s+/g, ' ').trim();
        return text.length > maxLength ? text.slice(0, maxLength).trim() : text;
    }

    function mediaPlaybackProbe() {
        const media = Array.from(document.querySelectorAll('video, audio'))
            .filter(item => !item.ended && (!item.paused || item === playbackProbeMedia))
            .sort((a, b) => {
                const activeOrder = Number(!b.paused) - Number(!a.paused);
                if (activeOrder) return activeOrder;
                const aVideoArea = a.tagName === 'VIDEO' ? a.clientWidth * a.clientHeight : 0;
                const bVideoArea = b.tagName === 'VIDEO' ? b.clientWidth * b.clientHeight : 0;
                return bVideoArea - aVideoArea;
            })[0] || null;

        if (!media) {
            playbackProbeMedia = null;
            playbackProbePosition = 0;
            playbackProbeAt = 0;
            return { media: null, state: '', advanced: false, buffering: false };
        }

        const now = performance.now();
        const position = Number.isFinite(media.currentTime) ? media.currentTime : 0;
        const sameMedia = playbackProbeMedia === media;
        const elapsed = sameMedia ? Math.max(0, (now - playbackProbeAt) / 1000) : 0;
        const positionDelta = sameMedia ? position - playbackProbePosition : 0;
        const eligible = !media.paused && !media.ended && !media.seeking && media.readyState >= 2;
        const plausibleAdvance = positionDelta > 0.05 && positionDelta <= Math.max(15, elapsed * 4);
        // Pequena tolerÃ¢ncia para eventos play/playing emitidos quase juntos.
        // Fora dela, somente avanÃ§o real de currentTime confirma reproduÃ§Ã£o.
        const advanced = eligible && (!sameMedia || elapsed < 0.75 || plausibleAdvance);
        const buffering = eligible && sameMedia && elapsed >= 0.75 && !plausibleAdvance;

        playbackProbeMedia = media;
        playbackProbePosition = position;
        playbackProbeAt = now;
        return {
            media,
            state: advanced ? 'playing' : 'paused',
            advanced,
            buffering
        };
    }

    function fallbackCreator() {
        const parts = location.pathname.split('/').filter(Boolean);
        if (!parts.length) return '';
        const ignored = new Set(['videos', 'directory', 'search', 'browse', 'categories', 'watch', 'tv']);
        const first = parts[0].toLowerCase();
        if (ignored.has(first) || /^[a-z]{2}(?:-[a-z]{2})?$/.test(first) ||
            /\.(?:php|html?|aspx?|jsp)$/i.test(first)) return '';
        return decodeURIComponent(parts[0]).replace(/[-_]+/g, ' ');
    }

    function providerChannelSlug() {
        const host = location.hostname.toLowerCase();
        if (!(host === 'kick.com' || host.endsWith('.kick.com') ||
              host === 'twitch.tv' || host.endsWith('.twitch.tv'))) return '';
        const parts = location.pathname.split('/').filter(Boolean);
        if (!parts.length) return '';
        const slug = clean(decodeURIComponent(parts[0]), 100).toLowerCase();
        const reserved = new Set([
            'browse', 'categories', 'category', 'directory', 'following', 'search',
            'videos', 'clips', 'settings', 'subscriptions', 'wallet', 'dashboard'
        ]);
        return reserved.has(slug) || !/^[a-z0-9_-]+$/i.test(slug) ? '' : slug;
    }

    function largestSrcsetUrl(value) {
        return String(value || '').split(',').map(item => {
            const parts = item.trim().split(/\s+/);
            const descriptor = parts[1] || '';
            const size = parseFloat(descriptor) || 0;
            return { url: parts[0] || '', size };
        }).filter(item => item.url).sort((a, b) => b.size - a.size)[0]?.url || '';
    }

    function normalizeTwitchAvatarUrl(value) {
        return absoluteHttpUrl(value).replace(
            /-profile_image-\d+x\d+(\.(?:png|jpe?g|webp))(?:\?.*)?$/i,
            '-profile_image-300x300$1');
    }

    function refreshProviderChannelMetadata() {
        const host = location.hostname.toLowerCase();
        const slug = providerChannelSlug();
        const provider = host === 'kick.com' || host.endsWith('.kick.com')
            ? 'kick'
            : host === 'twitch.tv' || host.endsWith('.twitch.tv') ? 'twitch' : '';
        const key = provider && slug ? `${provider}:${slug}` : '';
        if (!key) return providerChannelMetadata;
        if (providerChannelMetadata.key !== key) {
            providerChannelMetadata = { key, avatar: '', banner: '', livePreview: '', requestedAt: 0 };
            providerChannelRequest = null;
        }

        if (provider === 'twitch') {
            // Para o perfil do Doorpi usamos identidade estÃ¡vel do canal,
            // nunca um frame efÃªmero da transmissÃ£o.
            providerChannelMetadata.livePreview = '';
            for (const image of Array.from(document.images)) {
                const alt = clean(image.alt, 100).toLowerCase();
                const closestLink = image.closest('a[href]');
                let linkedSlug = '';
                try {
                    linkedSlug = closestLink
                        ? new URL(closestLink.href, location.href).pathname.split('/').filter(Boolean)[0]?.toLowerCase() || ''
                        : '';
                } catch (_) {}
                const imageUrl = largestSrcsetUrl(image.srcset) || image.currentSrc || image.src;
                if ((alt === slug || linkedSlug === slug) && /jtv_user_pictures|profile_image/i.test(imageUrl)) {
                    providerChannelMetadata.avatar = normalizeTwitchAvatarUrl(imageUrl);
                    break;
                }
            }
            return providerChannelMetadata;
        }

        for (const image of Array.from(document.images)) {
            const alt = clean(image.alt, 100).toLowerCase();
            const imageUrl = largestSrcsetUrl(image.srcset) || image.currentSrc || image.src;
            if (alt === slug && /files\.kick\.com\/images\/user\/|profile_image/i.test(imageUrl)) {
                providerChannelMetadata.avatar = absoluteHttpUrl(imageUrl);
                break;
            }
        }

        if (!providerChannelRequest && Date.now() - providerChannelMetadata.requestedAt >= 60000) {
            providerChannelMetadata.requestedAt = Date.now();
            providerChannelRequest = fetch(`https://kick.com/api/v2/channels/${encodeURIComponent(slug)}`, { credentials: 'include' })
                .then(response => response.ok ? response.json() : null)
                .then(channel => {
                    if (!channel || providerChannelMetadata.key !== key) return;
                    const user = channel.user || {};
                    providerChannelMetadata.avatar = absoluteHttpUrl(
                        user.profile_pic || user.profile_picture || channel.profile_picture ||
                        channel.profile_pic || providerChannelMetadata.avatar);
                    providerChannelMetadata.banner = absoluteHttpUrl(
                        channel.banner_image?.url || channel.offline_banner_image?.url || '');
                    providerChannelMetadata.livePreview = absoluteHttpUrl(
                        channel.livestream?.thumbnail?.url || channel.livestream?.thumbnail_url || '');
                })
                .catch(() => {})
                .finally(() => { providerChannelRequest = null; });
        }
        return providerChannelMetadata;
    }

    function absoluteHttpUrl(value) {
        try {
            const url = new URL(String(value || ''), location.href);
            return url.protocol === 'https:' || url.protocol === 'http:' ? url.href : '';
        } catch (_) {
            return '';
        }
    }

    function looksLikeArtworkUrl(value) {
        const url = absoluteHttpUrl(value);
        if (!url || /(?:onetrust|helpcenter|consent|\/logos?\/|log\.go\.com)/i.test(url)) return false;
        if (/\.(?:mp4|mp4a|m4s|m3u8|mpd)(?:[?#]|$)/i.test(url)) return false;
        return /\.(?:jpe?g|png|webp|avif)(?:[?#]|$)/i.test(url) ||
            /(?:nflximg|nflxso)\.net/i.test(url) ||
            /disney\.images\.edge\.bamgrid\.com/i.test(url) ||
            /prod-ripcut-delivery\.disney-plus\.net/i.test(url) ||
            /(?:images?|artwork|thumbnail|thumb|poster|boxart)[\/.?=_-]/i.test(url);
    }

    function rememberYouTubePlayerCategories(payload) {
        const host = location.hostname.toLowerCase();
        if (!(host === 'youtube.com' || host.endsWith('.youtube.com')) ||
            !payload || typeof payload !== 'object') return;

        let visited = 0;
        function visit(node, depth) {
            if (!node || typeof node !== 'object' || depth > 8 || visited++ > 5000) return;
            if (Array.isArray(node)) {
                node.slice(0, 200).forEach(item => visit(item, depth + 1));
                return;
            }

            const videoDetails = node.videoDetails;
            const microformatRoot = node.microformat;
            const microformat = microformatRoot &&
                (microformatRoot.playerMicroformatRenderer || microformatRoot.microformatDataRenderer);
            const videoId = clean(
                (videoDetails && videoDetails.videoId) || (microformat && microformat.externalVideoId),
                40);
            const category = clean(
                (microformat && (microformat.categoryId || microformat.category)) ||
                (videoDetails && videoDetails.categoryId),
                80);
            const musicVideoType = clean(
                (videoDetails && videoDetails.musicVideoType) || node.musicVideoType,
                100);
            if (/^[\w-]{11}$/.test(videoId) && category) {
                rememberYouTubeCategory(videoId, category);
            }
            if (/^[\w-]{11}$/.test(videoId) &&
                /^MUSIC_VIDEO_TYPE_(?!UNKNOWN$)[A-Z0-9_]+$/i.test(musicVideoType))
            {
                rememberYouTubeCategory(videoId, 'music-video-type:' + musicVideoType);
            }

            for (const value of Object.values(node)) {
                if (value && typeof value === 'object') visit(value, depth + 1);
            }
        }
        visit(payload, 0);
    }

    function rememberYouTubeCategory(videoId, category) {
        videoId = clean(videoId, 40);
        category = clean(category, 80);
        if (!/^[\w-]{11}$/.test(videoId) || !category) return false;
        youtubeCategoryByVideoId.delete(videoId);
        youtubeCategoryByVideoId.set(videoId, category);
        while (youtubeCategoryByVideoId.size > 24)
            youtubeCategoryByVideoId.delete(youtubeCategoryByVideoId.keys().next().value);
        return true;
    }

    function jsonObjectAfterMarker(text, marker) {
        const markerIndex = text.indexOf(marker);
        if (markerIndex < 0) return '';
        const start = text.indexOf('{', markerIndex + marker.length);
        if (start < 0) return '';

        let depth = 0;
        let inString = false;
        let escaped = false;
        for (let index = start; index < text.length; index++) {
            const character = text[index];
            if (inString) {
                if (escaped) escaped = false;
                else if (character === '\\') escaped = true;
                else if (character === '"') inString = false;
                continue;
            }
            if (character === '"') {
                inString = true;
                continue;
            }
            if (character === '{') depth++;
            else if (character === '}' && --depth === 0) return text.slice(start, index + 1);
        }
        return '';
    }

    function rememberYouTubeCategoryFromWatchHtml(videoId, html) {
        if (!html || html.length > 6000000) return false;
        let found = false;

        try {
            const page = new DOMParser().parseFromString(html, 'text/html');
            const domVideoId = clean(page.querySelector('meta[itemprop="videoId"]')?.content, 40);
            const genre = clean(
                page.querySelector('meta[itemprop="genre"]')?.content ||
                page.querySelector('meta[name="genre"]')?.content,
                80);
            if (domVideoId === videoId && genre)
                found = rememberYouTubeCategory(videoId, genre) || found;
        } catch (_) {}

        const markers = [
            'var ytInitialPlayerResponse =',
            'ytInitialPlayerResponse =',
            '"ytInitialPlayerResponse":'
        ];
        for (const marker of markers) {
            const raw = jsonObjectAfterMarker(html, marker);
            if (!raw) continue;
            try {
                const response = JSON.parse(raw);
                rememberYouTubePlayerCategories(response);
                const microformat = response.microformat &&
                    (response.microformat.playerMicroformatRenderer || response.microformat.microformatDataRenderer);
                const responseVideoId = clean(
                    (response.videoDetails && response.videoDetails.videoId) ||
                    (microformat && microformat.externalVideoId),
                    40);
                const category = clean(
                    (microformat && (microformat.categoryId || microformat.category)) ||
                    (response.videoDetails && response.videoDetails.categoryId),
                    80);
                const musicVideoType = clean(
                    response.videoDetails && response.videoDetails.musicVideoType,
                    100);
                if (responseVideoId === videoId && category)
                    found = rememberYouTubeCategory(videoId, category) || found;
                if (responseVideoId === videoId &&
                    /^MUSIC_VIDEO_TYPE_(?!UNKNOWN$)[A-Z0-9_]+$/i.test(musicVideoType))
                {
                    found = rememberYouTubeCategory(
                        videoId,
                        'music-video-type:' + musicVideoType) || found;
                }
                if (found || youtubeCategoryByVideoId.has(videoId)) return true;
            } catch (_) {}
        }
        return found || youtubeCategoryByVideoId.has(videoId);
    }

    function requestYouTubeWatchCategory(videoId) {
        if (!/^[\w-]{11}$/.test(videoId) || youtubeCategoryByVideoId.has(videoId)) return;
        const previous = youtubeCategoryRequests.get(videoId);
        const now = Date.now();
        if (previous && (previous.pending || now - previous.at < 30000)) return;

        const state = { pending: true, at: now };
        youtubeCategoryRequests.set(videoId, state);
        while (youtubeCategoryRequests.size > 24)
            youtubeCategoryRequests.delete(youtubeCategoryRequests.keys().next().value);
        networkMetadata.matchedBy = 'youtube-category:requesting';
        const watchUrl = '/watch?v=' + encodeURIComponent(videoId) +
            '&app=desktop&hl=en&bpctr=9999999999&has_verified=1';
        fetch(watchUrl, { credentials: 'same-origin', cache: 'no-store' })
            .then(response => {
                const type = response.headers.get('content-type') || '';
                if (!response.ok || !/(?:text\/html|application\/xhtml)/i.test(type)) return '';
                return response.text();
            })
            .then(html => {
                const found = !!html && rememberYouTubeCategoryFromWatchHtml(videoId, html);
                if (!found && !youtubeCategoryByVideoId.has(videoId))
                    networkMetadata.matchedBy = 'youtube-category:not-found';
            })
            .catch(() => {
                networkMetadata.matchedBy = 'youtube-category:request-failed';
            })
            .finally(() => {
                state.pending = false;
                state.at = Date.now();
            });
    }

    function inspectNetworkMetadata(payload, responseUrl) {
        if (!payload || typeof payload !== 'object') return;
        rememberYouTubePlayerCategories(payload);
        const pathParts = location.pathname.split('/').filter(Boolean);
        const targetId = clean(pathParts[pathParts.length - 1], 120).toLowerCase();
        const pageTitle = clean(document.title, 180)
            .replace(/\s*[|-]\s*(?:Netflix|Disney\+).*$/i, '').trim().toLowerCase();
        const titleKeys = ['episodeTitle', 'videoTitle', 'fullTitle', 'seriesTitle', 'collectionTitle', 'title', 'name'];
        const idKeyPattern = /^(?:id|videoId|movieId|contentId|entityId|encodedSeriesId|programId|mediaId)$/i;
        let visited = 0;

        function nearby(node, depth, result) {
            if (!node || depth > 5 || result.visited++ > 1200) return;
            if (Array.isArray(node)) {
                node.slice(0, 80).forEach(item => nearby(item, depth + 1, result));
                return;
            }
            if (typeof node !== 'object') return;
            if (!result.title) {
                const entries = Object.entries(node);
                for (const preferredKey of titleKeys) {
                    const match = entries.find(([key, value]) =>
                        key.toLowerCase() === preferredKey.toLowerCase() && typeof value === 'string');
                    const candidate = clean(match && match[1], 180);
                    if (candidate.length >= 2 && !/^(?:netflix|disney\+|disney plus)$/i.test(candidate)) {
                        result.title = candidate;
                        break;
                    }
                }
            }
            for (const [key, value] of Object.entries(node)) {
                if (typeof value === 'string') {
                    if (!result.title && titleKeys.some(candidate => candidate.toLowerCase() === key.toLowerCase())) {
                        const candidate = clean(value, 180);
                        if (candidate.length >= 2 && !/^(?:netflix|disney\+|disney plus)$/i.test(candidate))
                            result.title = candidate;
                    }
                    if (looksLikeArtworkUrl(value) && result.artwork.length < 12)
                        result.artwork.push(absoluteHttpUrl(value));
                } else if (typeof value === 'object') {
                    nearby(value, depth + 1, result);
                }
            }
        }

        function visit(node, depth) {
            if (!node || depth > 14 || visited++ > 30000) return;
            if (Array.isArray(node)) {
                node.slice(0, 500).forEach(item => visit(item, depth + 1));
                return;
            }
            if (typeof node !== 'object') return;

            let directIdMatch = false;
            let directTitleMatch = false;
            for (const [key, value] of Object.entries(node)) {
                if (typeof value !== 'string' && typeof value !== 'number') continue;
                const normalized = clean(value, 240).toLowerCase();
                if (targetId && idKeyPattern.test(key) && normalized === targetId) directIdMatch = true;
                if (pageTitle && titleKeys.some(candidate => candidate.toLowerCase() === key.toLowerCase()) && normalized === pageTitle)
                    directTitleMatch = true;
            }

            if (directIdMatch || directTitleMatch) {
                const result = { title: '', artwork: [], visited: 0 };
                nearby(node, 0, result);
                if (!networkMetadata.title && result.title) networkMetadata.title = result.title;
                for (const artworkUrl of result.artwork) {
                    if (!networkMetadata.artwork.includes(artworkUrl) && networkMetadata.artwork.length < 16)
                        networkMetadata.artwork.push(artworkUrl);
                }
                networkMetadata.sourceUrl = clean(responseUrl, 1000);
                networkMetadata.matchedBy = directIdMatch ? 'content-id' : 'page-title';
            }

            for (const value of Object.values(node)) {
                if (typeof value === 'object') visit(value, depth + 1);
            }
        }
        visit(payload, 0);
    }

    function installNetworkMetadataObserver() {
        try {
            const originalFetch = window.fetch;
            if (typeof originalFetch === 'function') {
                window.fetch = function(...args) {
                    const promise = originalFetch.apply(this, args);
                    promise.then(response => {
                        try {
                            const type = response.headers.get('content-type') || '';
                            const length = Number(response.headers.get('content-length') || 0);
                            if (/json/i.test(type) && (!length || length <= 6000000)) {
                                response.clone().text().then(text => {
                                    if (text.length > 6000000) return;
                                    try { inspectNetworkMetadata(JSON.parse(text), response.url); } catch (_) {}
                                }).catch(() => {});
                            }
                        } catch (_) {}
                    }).catch(() => {});
                    return promise;
                };
            }

            const originalOpen = XMLHttpRequest.prototype.open;
            XMLHttpRequest.prototype.open = function(method, url, ...rest) {
                this.__doorpiMetadataUrl = String(url || '');
                this.addEventListener('load', function() {
                    try {
                        const type = this.getResponseHeader('content-type') || '';
                        if (!/json/i.test(type)) return;
                        if (this.responseType === 'json' && this.response) {
                            inspectNetworkMetadata(this.response, this.responseURL || this.__doorpiMetadataUrl || '');
                            return;
                        }
                        if (this.responseType && this.responseType !== 'text') return;
                        const text = String(this.responseText || '');
                        if (!text || text.length > 6000000) return;
                        inspectNetworkMetadata(JSON.parse(text), this.responseURL || this.__doorpiMetadataUrl || '');
                    } catch (_) {}
                }, { once: true });
                return originalOpen.call(this, method, url, ...rest);
            };
        } catch (_) {}
    }

    installNetworkMetadataObserver();

    function readJsonLd() {
        const result = { artwork: [], seriesTitle: '', seasonTitle: '', episodeNumber: '', contentType: '', genre: '', videoId: '' };
        const seenArtwork = new Set();
        let visited = 0;

        function addArtwork(value) {
            const values = Array.isArray(value) ? value : [value];
            for (const candidate of values) {
                const raw = typeof candidate === 'string'
                    ? candidate
                    : candidate && typeof candidate === 'object'
                        ? (candidate.url || candidate.contentUrl || candidate.thumbnailUrl)
                        : '';
                const src = absoluteHttpUrl(raw);
                if (src && !seenArtwork.has(src) && result.artwork.length < 8) {
                    seenArtwork.add(src);
                    result.artwork.push(src);
                }
            }
        }

        function visit(node, depth) {
            if (!node || depth > 6 || visited++ > 250) return;
            if (Array.isArray(node)) {
                node.slice(0, 40).forEach(item => visit(item, depth + 1));
                return;
            }
            if (typeof node !== 'object') return;

            const rawType = Array.isArray(node['@type']) ? node['@type'][0] : node['@type'];
            const type = clean(rawType, 60);
            if (!result.contentType && type) result.contentType = type;
            if (!result.genre && node.genre) {
                const rawGenre = Array.isArray(node.genre) ? node.genre[0] : node.genre;
                result.genre = clean(
                    rawGenre && typeof rawGenre === 'object' ? (rawGenre.name || rawGenre.value) : rawGenre,
                    80);
            }
            if (!result.videoId) {
                const identifier = typeof node.identifier === 'string'
                    ? node.identifier
                    : node.identifier && (node.identifier.value || node.identifier.name);
                const cleanIdentifier = clean(identifier, 40);
                if (/^[\w-]{11}$/.test(cleanIdentifier)) result.videoId = cleanIdentifier;
                for (const rawUrl of [node.url, node.embedUrl, node.contentUrl]) {
                    if (result.videoId || typeof rawUrl !== 'string') continue;
                    try {
                        const parsed = new URL(rawUrl, location.href);
                        const pathMatch = parsed.pathname.match(/^\/(?:embed|shorts)\/([\w-]{11})/);
                        const candidate = parsed.searchParams.get('v') || (pathMatch && pathMatch[1]) || '';
                        if (/^[\w-]{11}$/.test(candidate)) result.videoId = candidate;
                    } catch (_) {}
                }
            }
            addArtwork(node.image);
            addArtwork(node.thumbnailUrl);
            addArtwork(node.thumbnail);

            if (!result.seriesTitle) {
                result.seriesTitle = clean(node.partOfSeries && (node.partOfSeries.name || node.partOfSeries.headline), 180);
            }
            if (!result.seasonTitle) {
                result.seasonTitle = clean(node.partOfSeason && (node.partOfSeason.name || node.partOfSeason.seasonNumber), 120);
            }
            if (!result.episodeNumber && node.episodeNumber != null) {
                result.episodeNumber = clean(node.episodeNumber, 40);
            }

            for (const [key, value] of Object.entries(node)) {
                if (key === 'image' || key === 'thumbnail' || key === 'thumbnailUrl') continue;
                if (typeof value === 'object') visit(value, depth + 1);
            }
        }

        for (const script of Array.from(document.querySelectorAll('script[type="application/ld+json"]')).slice(0, 12)) {
            try { visit(JSON.parse(script.textContent || 'null'), 0); } catch (_) {}
        }
        return result;
    }

    function currentYouTubeVideoId(metadata) {
        const shortMatch = location.pathname.match(/^\/shorts\/([\w-]{11})/);
        const hashMatch = location.hash.match(/[?&]v=([\w-]{11})(?:[&#]|$)/);
        const fromLocation = new URL(location.href).searchParams.get('v') ||
            (shortMatch && shortMatch[1]) || (hashMatch && hashMatch[1]) || '';
        if (/^[\w-]{11}$/.test(fromLocation)) return fromLocation;

        for (const item of Array.from((metadata && metadata.artwork) || [])) {
            try {
                const artworkUrl = new URL(String(item && item.src || ''), location.href);
                if (!artworkUrl.hostname.endsWith('ytimg.com')) continue;
                const artworkMatch = artworkUrl.pathname.match(/\/vi(?:_webp)?\/([\w-]{11})\//);
                if (artworkMatch) return artworkMatch[1];
            } catch (_) {}
        }
        return '';
    }

    function isYouTubeMusicVideo(jsonLd, metadata) {
        const host = location.hostname.toLowerCase();
        const isYouTubeHost = host === 'youtube.com' || host === 'www.youtube.com' || host === 'm.youtube.com';
        const isNormalVideoPage = location.pathname === '/watch' || location.pathname.startsWith('/shorts/');
        const isTvVideoPage = location.pathname === '/tv' &&
            (/^#\/watch\?/i.test(location.hash) || /[?&#]v=/i.test(location.hash));
        if (!isYouTubeHost || (!isNormalVideoPage && !isTvVideoPage)) return false;

        const currentVideoId = currentYouTubeVideoId(metadata);
        if (!/^[\w-]{11}$/.test(currentVideoId)) return false;

        const candidates = [];
        const addCandidate = value => {
            const candidate = clean(value, 80);
            if (candidate) candidates.push(candidate);
        };
        const readPlayerResponse = value => {
            if (!value) return;
            let response = value;
            if (typeof response === 'string') {
                try { response = JSON.parse(response); } catch (_) { return; }
            }
            if (!response || typeof response !== 'object') return;
            const microformat = response.microformat &&
                (response.microformat.playerMicroformatRenderer || response.microformat.microformatDataRenderer);
            const responseVideoId = clean(
                (response.videoDetails && response.videoDetails.videoId) ||
                (microformat && microformat.externalVideoId),
                40);
            if (responseVideoId !== currentVideoId) return;
            addCandidate(microformat && microformat.category);
            addCandidate(microformat && microformat.categoryId);
            addCandidate(response.videoDetails && response.videoDetails.categoryId);
            const musicVideoType = clean(
                response.videoDetails && response.videoDetails.musicVideoType,
                100);
            if (/^MUSIC_VIDEO_TYPE_(?!UNKNOWN$)[A-Z0-9_]+$/i.test(musicVideoType))
                addCandidate('music-video-type:' + musicVideoType);
        };

        try { readPlayerResponse(window.ytInitialPlayerResponse); } catch (_) {}
        try { readPlayerResponse(window.ytplayer?.config?.args?.raw_player_response); } catch (_) {}
        addCandidate(youtubeCategoryByVideoId.get(currentVideoId));
        const domVideoId = clean(document.querySelector('meta[itemprop="videoId"]')?.content, 40);
        if (domVideoId === currentVideoId) {
            addCandidate(document.querySelector('meta[itemprop="genre"]')?.content);
            addCandidate(document.querySelector('meta[name="genre"]')?.content);
        }
        if (jsonLd && jsonLd.videoId === currentVideoId) addCandidate(jsonLd.genre);
        if (!youtubeCategoryByVideoId.has(currentVideoId)) requestYouTubeWatchCategory(currentVideoId);
        else addCandidate(youtubeCategoryByVideoId.get(currentVideoId));

        const musicCategories = new Set([
            'music', 'musica', 'musique', 'musik', 'muziek', 'muzyka', 'muzica', 'musikk',
            'muzik', 'μουσικη', 'музыка', '음악', '音楽', '音乐', '音樂', 'संगीत'
        ]);
        const isMusic = candidates.some(value => {
            const normalized = value.normalize('NFD').replace(/[\u0300-\u036f]/g, '').trim().toLowerCase();
            return normalized === '10' ||
                musicCategories.has(normalized) ||
                /^music-video-type:music_video_type_(?!unknown$)[a-z0-9_]+$/.test(normalized);
        });
        const knownCategory = clean(youtubeCategoryByVideoId.get(currentVideoId), 80);
        if (knownCategory) networkMetadata.matchedBy = 'youtube-category:' + knownCategory;
        return isMusic;
    }

    function domTitle() {
        const selectors = [
            '[data-uia="video-title"]',
            '[data-uia*="video-title"]',
            '[data-testid*="video-title"]',
            '[data-testid*="content-title"]',
            '.video-title',
            '.player-title',
            '.ellipsize-text',
            'img[class*="title"][alt]',
            'img[class*="logo"][alt]',
            'h1'
        ];
        const ignored = new Set(['netflix', 'disney+', 'disney plus', 'prime video', 'max', 'crunchyroll']);
        for (const selector of selectors) {
            for (const node of Array.from(document.querySelectorAll(selector)).slice(0, 12)) {
                const value = clean(node.getAttribute?.('aria-label') || node.getAttribute?.('alt') || node.textContent, 180);
                if (value.length >= 2 && !ignored.has(value.toLowerCase()) && !/^temporada\s+\d+$/i.test(value)) return value;
            }
        }
        return '';
    }

    function domMusicMetadata() {
        const result = { title: '', artist: '', album: '' };
        const firstText = selectors => {
            for (const selector of selectors) {
                const node = document.querySelector(selector);
                const value = clean(node && (node.getAttribute?.('aria-label') || node.textContent), 180);
                if (value) return value;
            }
            return '';
        };
        result.title = firstText([
            '[data-testid="nowplaying-track-link"]',
            '[data-testid="context-item-link"]',
            'ytmusic-player-bar .title',
            'ytmusic-player-bar yt-formatted-string.title'
        ]);
        result.artist = firstText([
            '[data-testid="context-item-info-artist"]',
            '[data-testid="now-playing-widget"] [data-encore-id="textLink"]',
            'ytmusic-player-bar .byline',
            'ytmusic-player-bar yt-formatted-string.byline'
        ]);
        result.album = firstText([
            '[data-testid="context-item-info-album"]',
            'ytmusic-player-bar .album'
        ]);
        return result;
    }

    function domMusicPlaybackState() {
        const button = document.querySelector(
            '[data-testid="control-button-playpause"], ytmusic-player-bar #play-pause-button');
        if (!button) return '';
        const label = clean(
            button.getAttribute?.('aria-label') ||
            button.getAttribute?.('title') ||
            button.querySelector?.('[aria-label]')?.getAttribute('aria-label'),
            80).toLowerCase();
        if (/pause|pausar|暂停|一時停止/.test(label)) return 'playing';
        if (/play|reproduzir|tocar|播放|再生/.test(label)) return 'paused';
        return '';
    }

    function refreshPublicMetadata() {
        const match = location.hostname.endsWith('netflix.com') && location.pathname.match(/^\/watch\/(\d+)/i);
        if (!match) return;
        const key = `netflix:${match[1]}`;
        if (publicMetadata.key === key || publicMetadataRequest) return;
        publicMetadataRequest = fetch(`/title/${match[1]}?preventIntent=true`, { credentials: 'include' })
            .then(response => response.ok ? response.text().then(html => ({ html, url: response.url })) : null)
            .then(result => {
                if (!result) return;
                const page = new DOMParser().parseFromString(result.html, 'text/html');
                const title = clean(page.querySelector('meta[property="og:title"]')?.content || page.title, 180)
                    .replace(/\s*[|-]\s*Netflix.*$/i, '').trim();
                const image = absoluteHttpUrl(page.querySelector('meta[property="og:image"]')?.content);
                publicMetadata = {
                    key,
                    title: /^netflix$/i.test(title) ? '' : title,
                    image,
                    sourceUrl: result.url || ''
                };
            })
            .catch(() => {})
            .finally(() => { publicMetadataRequest = null; });
    }

    function snapshot(forcedState) {
        const playbackProbe = mediaPlaybackProbe();
        const media = playbackProbe.media;
        const video = media && media.tagName === 'VIDEO' ? media : null;
        const metadata = navigator.mediaSession && navigator.mediaSession.metadata;
        const mediaSessionState = navigator.mediaSession && navigator.mediaSession.playbackState;
        const musicHost = location.hostname === 'open.spotify.com' || location.hostname === 'music.youtube.com';
        const musicPlaybackState = musicHost ? domMusicPlaybackState() : '';
        // Quando o site expÃµe um elemento de mÃ­dia, o relÃ³gio real dele tem
        // precedÃªncia sobre Media Session. Assim buffering e pause nÃ£o contam.
        // Spotify e players isolados continuam usando Media Session/DOM.
        const state = forcedState || (media
            ? playbackProbe.state
            : (mediaSessionState === 'playing' || musicPlaybackState === 'playing' ? 'playing' : 'paused'));
        const duration = media && Number.isFinite(media.duration) ? media.duration : 0;
        const isLiveVideo = !!video && !Number.isFinite(video.duration);
        const reliableDocumentFallback = !!video && !video.muted && (duration >= 60 || isLiveVideo);
        const ogTitle = clean(document.querySelector('meta[property="og:title"]')?.content, 180);
        const jsonLd = readJsonLd();
        const mediaTitle = clean(metadata && metadata.title, 180);
        const musicDom = musicHost ? domMusicMetadata() : { title: '', artist: '', album: '' };
        refreshPublicMetadata();
        const playerTitle = domTitle();
        const documentTitle = clean(document.title, 180);
        const isHumanTitle = value => {
            const candidate = clean(value, 180);
            return candidate.length >= 2 &&
                !/^(?:netflix|disney\+|disney plus)$/i.test(candidate) &&
                !/^(?:details?|standard|default|hero|tile|poster)(?:[_-](?:details?|standard|default|hero|tile|poster))*$/i.test(candidate) &&
                !/^[a-z0-9]+(?:_[a-z0-9]+)+$/.test(candidate);
        };
        const networkTitleRaw = clean(networkMetadata.title, 180);
        const networkTitle = isHumanTitle(networkTitleRaw) ? networkTitleRaw : '';
        const publicTitle = publicMetadata.title;
        const disneyDocumentTitle = location.hostname.endsWith('disneyplus.com') && isHumanTitle(documentTitle) ? documentTitle : '';
        const title = mediaTitle || musicDom.title || playerTitle || disneyDocumentTitle || networkTitle || publicTitle || (reliableDocumentFallback ? (ogTitle || documentTitle) : '');
        const artist = clean((metadata && metadata.artist) || musicDom.artist, 140);
        const album = clean((metadata && metadata.album) || musicDom.album, 180);
        const youtubeMusicVideo = isYouTubeMusicVideo(jsonLd, metadata);
        const isMusic = musicHost || youtubeMusicVideo ||
            (!!media && media.tagName === 'AUDIO' && !!metadata && !!mediaTitle && !!artist);
        const creator = artist || fallbackCreator();
        const artwork = [];
        const seenArtwork = new Set();
        const providerArtwork = refreshProviderChannelMetadata();

        function addArtwork(src, source, sizes, type, score) {
            let absolute = absoluteHttpUrl(src);
            const twitchChannelIdentity = providerArtwork.key.startsWith('twitch:') &&
                /jtv_user_pictures|profile_image/i.test(absolute) &&
                ['media-session', 'open-graph', 'twitter', 'public-page'].includes(source);
            if (twitchChannelIdentity) {
                absolute = normalizeTwitchAvatarUrl(absolute);
                source = 'channel-avatar';
                sizes = '300x300';
                score = Math.max(135, Number(score) || 0);
            }
            if (!absolute || seenArtwork.has(absolute) || artwork.length >= 16) return;
            try {
                const candidateUrl = new URL(absolute);
                if (candidateUrl.origin === location.origin && candidateUrl.pathname === location.pathname &&
                    !looksLikeArtworkUrl(absolute)) return;
            } catch (_) { return; }
            if (source === 'video-poster') {
                try {
                    const posterUrl = new URL(absolute);
                    if (posterUrl.origin === location.origin && posterUrl.pathname === location.pathname) return;
                } catch (_) { return; }
            }
            if (source !== 'media-session' && source !== 'video-poster' && !looksLikeArtworkUrl(absolute)) return;
            seenArtwork.add(absolute);
            artwork.push({ src: absolute, source, sizes: clean(sizes, 40), type: clean(type, 80), score });
        }

        const mediaSessionArtwork = Array.from((metadata && metadata.artwork) || []);
        addArtwork(providerArtwork.banner, 'channel-banner', '', '', 140);
        addArtwork(providerArtwork.avatar, 'channel-avatar', '300x300', '', 135);
        addArtwork(providerArtwork.livePreview, 'channel-live-preview', '1280x720', '', 130);
        mediaSessionArtwork.forEach((item, index) =>
            addArtwork(item && item.src, 'media-session', item && item.sizes, item && item.type, 100 - index));
        addArtwork(video && (video.poster || video.getAttribute('poster')), 'video-poster', '', '', 90);
        addArtwork(document.querySelector('meta[property="og:image:secure_url"]')?.content, 'open-graph', '', '', 82);
        addArtwork(document.querySelector('meta[property="og:image"]')?.content, 'open-graph', '', '', 80);
        addArtwork(document.querySelector('meta[name="twitter:image"]')?.content, 'twitter', '', '', 72);
        jsonLd.artwork.forEach((src, index) => addArtwork(src, 'json-ld', '', '', 64 - index));
        addArtwork(publicMetadata.image, 'public-page', '', '', 78);
        networkMetadata.artwork.forEach((src, index) => addArtwork(src, 'network-metadata', '', '', 88 - index));

        Array.from(document.images).slice(0, 300).forEach(image => {
            const width = image.naturalWidth || image.width || 0;
            const height = image.naturalHeight || image.height || 0;
            const ratio = height > 0 ? width / height : 0;
            if (width * height >= 70000 && ratio >= 0.8 && ratio <= 2.6)
                addArtwork(image.currentSrc || image.src, 'dom-image', `${width}x${height}`, '', 76);
        });

        let inspectedBackgrounds = 0;
        for (const element of Array.from(document.querySelectorAll('[style], [class]'))) {
            if (inspectedBackgrounds++ >= 500) break;
            const rect = element.getBoundingClientRect();
            if (rect.width * rect.height < 70000 || rect.width < 260 || rect.height < 120) continue;
            let background = '';
            try { background = getComputedStyle(element).backgroundImage || ''; } catch (_) {}
            const match = background.match(/url\(["']?([^"')]+)["']?\)/i);
            if (match) addArtwork(match[1], 'css-background', `${Math.round(rect.width)}x${Math.round(rect.height)}`, '', 74);
        }

        Array.from(performance.getEntriesByType('resource')).slice(-3000).reverse().forEach(entry => {
            const url = String(entry.name || '');
            if (looksLikeArtworkUrl(url) && (entry.initiatorType === 'img' || /(?:nflximg|nflxso|bamgrid|disney-plus)/i.test(url)))
                addArtwork(url, 'resource-image', '', '', entry.initiatorType === 'img' ? 58 : 48);
        });

        artwork.sort((a, b) => b.score - a.score);
        const payload = JSON.stringify({
            state,
            title,
            creator,
            album,
            seriesTitle: isMusic ? '' : jsonLd.seriesTitle,
            seasonTitle: jsonLd.seasonTitle,
            episodeNumber: jsonLd.episodeNumber,
            contentType: isMusic ? 'music' : jsonLd.contentType,
            pageUrl: location.href,
            titleSource: mediaTitle ? 'media-session' : playerTitle ? 'player-dom' : networkTitle ? 'network-metadata' : publicTitle ? 'public-page' : ogTitle ? 'open-graph' : 'document-title',
            networkMetadataMatchedBy: networkMetadata.matchedBy,
            mediaSessionAvailable: !!metadata,
            isLive: isLiveVideo,
            playbackPositionAvailable: !!media && Number.isFinite(media.currentTime),
            playbackAdvanced: playbackProbe.advanced,
            isBuffering: playbackProbe.buffering,
            mediaSessionArtworkCount: mediaSessionArtwork.length,
            mediaSessionArtworkSchemes: [...new Set(mediaSessionArtwork.map(item => {
                try { return new URL(String(item && item.src || ''), location.href).protocol.replace(':', ''); }
                catch (_) { return 'invalid'; }
            }))].join(','),
            artwork,
            position: media && Number.isFinite(media.currentTime) ? media.currentTime : 0,
            duration
        });

        if (state !== 'playing' && lastState !== 'playing') return;
        if (payload === lastPayload && state !== 'playing') return;
        lastState = state;
        lastPayload = payload;
        try {
            window.chrome.webview.postMessage('doorpi_media_activity:' + encodeURIComponent(payload));
        } catch(_) {}
    }

    setInterval(() => snapshot(''), 5000);
    document.addEventListener('play', () => setTimeout(() => snapshot(''), 250), true);
    document.addEventListener('playing', () => setTimeout(() => snapshot(''), 250), true);
    document.addEventListener('pause', () => setTimeout(() => snapshot('paused'), 100), true);
    document.addEventListener('waiting', () => snapshot('paused'), true);
    document.addEventListener('stalled', () => snapshot('paused'), true);
    window.addEventListener('pagehide', () => snapshot('stopped'));
})();
""";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<CoreWebView2, object> _nativeMediaMetadataProbeCores = new();

        private void AttachNativeMediaMetadataResponseProbe(CoreWebView2 core, string sourceUrl)
        {
            string initialAppId = ResolveNativeMediaProbeAppId(sourceUrl);
            if (initialAppId is not ("netflix" or "disneyplus")) return;
            if (!_nativeMediaMetadataProbeCores.TryAdd(core, new object())) return;
            string owner = currentUserId;
            long generation = Interlocked.Read(ref _themeProfileGeneration);
            bool diagnostics = IsWebViewSiteDiagnosticsEnabled();

            core.WebResourceResponseReceived += async (_, args) =>
            {
                try
                {
                    if (!IsCurrentSession(owner, generation) || _ytWebView?.CoreWebView2 != core) return;
                    string appId = ResolveNativeMediaProbeAppId(core.Source ?? "");
                    if (appId is not ("netflix" or "disneyplus")) appId = initialAppId;
                    string requestUrl = args.Request?.Uri ?? "";
                    if (!IsPotentialNativeMediaMetadataResponse(appId, requestUrl) ||
                        args.Response == null || args.Response.StatusCode is < 200 or >= 300) return;
                    if (!diagnostics && !MediaResponsePolicy.SuppliesMetadata(appId, requestUrl)) return;

                    string contentType;
                    string contentLengthValue;
                    try { contentType = args.Response.Headers.GetHeader("Content-Type") ?? ""; }
                    catch { contentType = ""; }
                    try { contentLengthValue = args.Response.Headers.GetHeader("Content-Length") ?? ""; }
                    catch { contentLengthValue = ""; }
                    bool potentiallyJson = contentType.Contains("json", StringComparison.OrdinalIgnoreCase) ||
                                           contentType.Contains("graphql", StringComparison.OrdinalIgnoreCase) ||
                                           contentType.Contains("text/plain", StringComparison.OrdinalIgnoreCase) ||
                                           requestUrl.Contains("graphql", StringComparison.OrdinalIgnoreCase) ||
                                           requestUrl.Contains("pathEvaluator", StringComparison.OrdinalIgnoreCase) ||
                                           requestUrl.Contains("memberapi", StringComparison.OrdinalIgnoreCase);
                    if (!potentiallyJson) return;
                    if (long.TryParse(contentLengthValue, out long contentLength) && contentLength > 6_000_000) return;

                    await using Stream? content = await args.Response.GetContentAsync();
                    if (content == null) return;
                    using var reader = new StreamReader(content, System.Text.Encoding.UTF8, true, 8192, leaveOpen: false);
                    var body = new System.Text.StringBuilder();
                    char[] buffer = new char[8192];
                    while (true)
                    {
                        int read = await reader.ReadAsync(buffer.AsMemory());
                        if (read == 0) break;
                        body.Append(buffer, 0, read);
                        if (body.Length > 6_000_000) return;
                    }

                    if (!IsCurrentSession(owner, generation) || _ytWebView?.CoreWebView2 != core) return;
                    string playerUrl = core.Source ?? "";
                    await RecordNativeMediaNetworkProbeAsync(owner, generation, diagnostics,
                        appId,
                        playerUrl,
                        requestUrl,
                        contentType,
                        body.ToString()).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[MediaNetworkProbe] Resposta ignorada: " + ex.Message);
                }
            };
        }

        private static string ResolveNativeMediaProbeAppId(string sourceUrl)
        {
            if (!Uri.TryCreate(sourceUrl, UriKind.Absolute, out Uri? uri)) return "";
            if (uri.Host.EndsWith("netflix.com", StringComparison.OrdinalIgnoreCase)) return "netflix";
            if (uri.Host.EndsWith("disneyplus.com", StringComparison.OrdinalIgnoreCase)) return "disneyplus";
            return "";
        }

        private static bool IsPotentialNativeMediaMetadataResponse(string appId, string requestUrl)
        {
            if (!Uri.TryCreate(requestUrl, UriKind.Absolute, out Uri? uri)) return false;
            string host = uri.Host;
            string path = uri.AbsolutePath;
            if (appId == "disneyplus")
            {
                if (!host.EndsWith("bamgrid.com", StringComparison.OrdinalIgnoreCase) &&
                    !host.EndsWith("disneyplus.com", StringComparison.OrdinalIgnoreCase)) return false;
                return !path.Contains("/dust", StringComparison.OrdinalIgnoreCase) &&
                       !path.Contains("/telemetry", StringComparison.OrdinalIgnoreCase) &&
                       !path.Contains("/log", StringComparison.OrdinalIgnoreCase);
            }
            if (appId == "netflix")
            {
                if (!host.EndsWith("netflix.com", StringComparison.OrdinalIgnoreCase)) return false;
                return !path.Contains("/log", StringComparison.OrdinalIgnoreCase) &&
                       !path.Contains("telemetry", StringComparison.OrdinalIgnoreCase) &&
                       !path.Contains("/events", StringComparison.OrdinalIgnoreCase) &&
                       !path.Contains("/tracking", StringComparison.OrdinalIgnoreCase);
            }
            return false;
        }
        // ── Fechar app ────────────────────────────────────────────────────────
        public void CloseYouTubeInline(bool skipStoreCompletion = false)
        {
            ResetWebKeyboardBackState(suppressUntilPhysicalRelease: IsWebKeyboardBackPhysicallyDown());
            HideWebAppCloseHoldOverlay();

            var ytWebView = _ytWebView;
            if (_ytClosing || ytWebView == null) return;
            _ytClosing = true;
            using var closeTrace = BootStartupTrace.Measure("webapp-close");
            FinalizeMediaHistorySession(saveEligibleActivity: true);
            bool closingBrowser = _isGenericBrowserMode;
            Application.Current.Deactivated -= OnApplicationDeactivated;
            bool shouldFinalizeStoreFromThisWebClose =
                !skipStoreCompletion &&
                _isStoreLauncherSession &&
                string.Equals(_storeSessionKind, "web", StringComparison.OrdinalIgnoreCase);
            bool shouldReturnToWebAppForm = _isGenericBrowserMode && _genericBrowserCaptureWebAppUrl;
            string browserCaptureTarget = _genericBrowserCaptureTarget;
            bool doorpiRestoredAfterWebClose = false;

            void RestoreDoorpiAfterWebAppWindowClosed()
            {
                if (doorpiRestoredAfterWebClose)
                    return;

                doorpiRestoredAfterWebClose = true;
                ResumeDoorpiHomeWebView();
                webView.Visibility = Visibility.Visible;
                this.WindowState = WindowState.Maximized;
            }

            StopMediaControllerMode();
            _vkbIsOpen = false;
            _vkbOwnerView = null;
            EnsureCursorHidden();
            _mainScreenMouseVisible = false;

            ClosePopupWindowAndDispose();

            var coreWebView = ytWebView.CoreWebView2;
            EndSteamConnectAttempt(coreWebView);
            EndSocialLinkAttempt(coreWebView);
            var closedSteamGridBrowser = _steamGridBrowser is { } browser &&
                (browser.Core == null || ReferenceEquals(browser.Core, coreWebView)) ? browser : null;
            if (closedSteamGridBrowser != null) _steamGridBrowser = null;
            Task sessionCookieCapture = CaptureRetainedMediaSessionCookiesAsync(
                coreWebView,
                _activeMediaWebViewProfileName,
                _currentWebAppUrl ?? "");
            LogWebViewProcessSnapshot("close-start", coreWebView);

            if (!_mediaWebViewProcessDegraded)
            {
                try
                {
                    if (coreWebView != null)
                    {
                        _ = coreWebView.ExecuteScriptAsync(
                            "try{document.querySelectorAll('video,audio').forEach(v=>v.pause());}catch(e){}");
                    }
                }
                catch { }
            }

                    ytWebView.KeyDown -= YtOnKeyDown;
                    ytWebView.KeyUp -= YtOnKeyUp;
            ytWebView.GotFocus -= OnGenericBrowserMainWebViewGotFocus;
            if (coreWebView != null)
            {
                try { coreWebView.WebResourceRequested -= YtOnWebResourceRequested; } catch { }
                try { coreWebView.WebMessageReceived -= YtOnWebMessageReceived; } catch { }
                try { coreWebView.NewWindowRequested -= OnNewWindowRequested; } catch { }
                try { coreWebView.ProcessFailed -= OnMediaWebViewProcessFailed; } catch { }
                try { coreWebView.DownloadStarting -= OnGenericBrowserDownloadStarting; } catch { }
                try { coreWebView.ContainsFullScreenElementChanged -= OnGenericBrowserContainsFullScreenElementChanged; } catch { }
            }

            if (_genericBrowserKeyboardTarget != GenericBrowserKeyboardTarget.None)
                CloseGenericBrowserKeyboard(false);

            if (_doorpiFileBrowserSession?.HostedInBrowser == true)
                CloseDoorpiFileBrowser(_doorpiFileBrowserSession, null);

            var webAppWindow = _webAppWindow;
            Interlocked.Exchange(ref _activeWebAppWindowHandleValue, 0);
            _webAppWindow = null;
            try
            {
                if (webAppWindow != null)
                {
                    webAppWindow.Content = null;
                    webAppWindow.Close();
                }
            }
            catch { }
            if (webAppWindow != null)
                RestoreDoorpiAfterWebAppWindowClosed();

            CloseGenericBrowserExtensionsPopup();
            CloseGenericBrowserDownloadsPopup();
            if (_webAppTutorialPlacementTarget != null)
                _webAppTutorialPlacementTarget.SizeChanged -= OnWebAppTutorialPlacementTargetSizeChanged;
            if (webAppWindow != null)
            {
                webAppWindow.LocationChanged -= OnWebAppTutorialHostChanged;
                webAppWindow.SizeChanged -= OnWebAppTutorialPlacementTargetSizeChanged;
                webAppWindow.StateChanged -= OnWebAppTutorialHostChanged;
            }
            try { _webAppTutorialWindow?.Close(); } catch { }
            _webAppTutorialWindow = null;
            _webAppTutorialPlacementTarget = null;
            _webAppTutorialOverlay = null;
            _webAppTutorialOpen = false;

            try
            {
                if (ytWebView.Parent is Panel parent)
                    parent.Children.Remove(ytWebView);
                else
                    RootGrid.Children.Remove(ytWebView);
            }
            catch { }

            RestoreDoorpiAfterWebAppWindowClosed();
            LogWebViewDiagnostic("close-end");
            _ytWebView = null;
            _activeMediaWebViewProfileName = "";
            _activeMediaWebViewEnvironment = null;
            _genericBrowserShell = null;
            _genericBrowserToolbarRow = null;
            _genericBrowserToolbar = null;
            _genericBrowserAddressBox = null;
            _genericBrowserAddressPlaceholder = null;
            _genericBrowserBackButton = null;
            _genericBrowserForwardButton = null;
            _genericBrowserDownloadsButton = null;
            _genericBrowserDownloadsPopup = null;
            _genericBrowserDownloadsPanel = null;
            _genericBrowserDownloadsBadge = null;
            _genericBrowserDownloadsSettingsOpen = false;
            try { _doorpiFileBrowserOverlayView?.Dispose(); } catch { }
            if (_doorpiFileBrowserOverlayWindow != null)
            {
                try { _doorpiFileBrowserOverlayWindow.Content = null; } catch { }
                try { _doorpiFileBrowserOverlayWindow.Close(); } catch { }
            }
            _doorpiFileBrowserOverlayView = null;
            _doorpiFileBrowserOverlayWindow = null;
            _doorpiFileBrowserOverlayInitTask = null;
            _doorpiFileBrowserImageResourceCores.Clear();
            _genericBrowserWidgetsPanel = null;
            _genericBrowserWidgetsPopup = null;
            _webAppLoadingOverlay = null;
            _webAppLoadingActive = false;
            _webAppLoadingReleaseStarted = false;
            try
            {
                if (_webAppCloseHoldOverlay?.Parent is Panel closeHoldParent)
                    closeHoldParent.Children.Remove(_webAppCloseHoldOverlay);
            }
            catch { }
            try
            {
                if (_webAppCloseHoldPopup != null)
                    _webAppCloseHoldPopup.IsOpen = false;
            }
            catch { }
            _webAppCloseHoldPopup = null;
            _webAppCloseHoldPlacementTarget = null;
            _webAppCloseHoldOverlay = null;
            _webAppCloseHoldProgressArc = null;
            try { _genericBrowserExtensionPopupView?.Dispose(); } catch { }
            _genericBrowserExtensionPopupView = null;
            _genericBrowserEnvironment = null;
            _isGenericBrowserMode = false;
            StopGenericBrowserWebAppUrlCapture();
            ClearWebAppSession();

            RestoreDoorpiAfterWebAppWindowClosed();
            _ = DisposeMediaWebViewAfterSessionCaptureAsync(ytWebView, sessionCookieCapture, closingBrowser);
            // Compute audio and running sessions only after clearing the closed web app.
            ForceFocus();
            if (shouldReturnToWebAppForm)
            {
                try
                {
                    webView.CoreWebView2?.PostWebMessageAsString(
                        System.Text.Json.JsonSerializer.Serialize(new
                        {
                            type = "webAppBrowserCaptureCanceled",
                            target = browserCaptureTarget
                        }));
                }
                catch { }
            }
            webView.CoreWebView2?.PostWebMessageAsString(closedSteamGridBrowser == null
                ? "{\"type\":\"mediaAppClosed\"}"
                : System.Text.Json.JsonSerializer.Serialize(new
                {
                    type = "mediaAppClosed", returnTo = "steamGrid",
                    requestId = closedSteamGridBrowser.RequestId, keyCopied = closedSteamGridBrowser.KeyCopied
                }));
            // ForceFocus posts the refreshed sessions after restoring keyboard focus.
            // Só fecha sessão de loja quando a própria loja está rodando em modo web.
            if (shouldFinalizeStoreFromThisWebClose)
                FinalizeStoreSessionFromWebClose();
        }

        // ── Handlers ─────────────────────────────────────────────────────────
        private async void OnMediaWebViewProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
        {
            Debug.WriteLine("[WebApp] WebView2 falhou: " + e.ProcessFailedKind);
            _mediaWebViewProcessDegraded = true;
            LogWebViewDiagnostic($"process-failed kind={e.ProcessFailedKind} reason={e.Reason} exitCode={e.ExitCode} description={e.ProcessDescription}");
            LogWebViewProcessSnapshot("process-failed-snapshot", sender as CoreWebView2);

            if (e.ProcessFailedKind is not (CoreWebView2ProcessFailedKind.RenderProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive
                or CoreWebView2ProcessFailedKind.FrameRenderProcessExited
                or CoreWebView2ProcessFailedKind.BrowserProcessExited))
                return;

            await Dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    if (_webAppLoadingActive)
                        await ReleaseWebAppLoadingOverlayAsync();
                    SendGameLaunchStatus("gameLaunchDone");
                    EnsureCursorVisible();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[WebApp] Falha ao recuperar WebView degradado: " + ex.Message);
                }
            });
        }

        private void YtOnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Home)
            {
                Interlocked.Exchange(ref _webKeyboardHomeRequested, 1);
                e.Handled = true;
                return;
            }

            if (e.Key == Key.Escape)
            {
                if (!_webKeyboardBackSuppressUntilRelease)
                    _webKeyboardBackHeld = true;
                e.Handled = true;
                return;
            }

            if (e.Key == Key.BrowserBack)
            {
                if (HandleGenericBrowserExtensionsBack())
                {
                    e.Handled = true;
                    return;
                }

                e.Handled = true;
                if (_ytWebView?.CoreWebView2 != null)
                {
                    if (_ytWebView.CoreWebView2.CanGoBack)
                    {
                        _ytWebView.CoreWebView2.GoBack();
                    }
                }
            }
        }

        private void YtOnKeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _webKeyboardBackHeld = false;
                _webKeyboardBackSuppressUntilRelease = false;
                e.Handled = true;
            }
        }

        private async void YtOnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            string msg;
            try { msg = e.TryGetWebMessageAsString(); }
            catch (ArgumentException) { return; }
            if (msg == null) return;
            if (msg.StartsWith(SteamConnectionCapture.Prefix, StringComparison.Ordinal)) return;

            bool isPopup = (_popupWebView != null && sender == _popupWebView.CoreWebView2);
            var senderView = isPopup ? _popupWebView : _ytWebView;
            if (senderView == null || !ReferenceEquals(sender, senderView.CoreWebView2)) return;
            if (_steamGridBrowser != null &&
                (msg == "close_app" || (isPopup && msg is "web_keyboard_back_down" or "web_keyboard_back_up" or "web_keyboard_home"))) return;

            if (msg.StartsWith("doorpi_media_activity:", StringComparison.Ordinal))
            {
                try
                {
                    string payload = Uri.UnescapeDataString(msg["doorpi_media_activity:".Length..]);
                    var node = JsonNode.Parse(payload);
                    string state = node?["state"]?.GetValue<string>() ?? "";
                    string title = node?["title"]?.GetValue<string>() ?? "";
                    string creator = node?["creator"]?.GetValue<string>() ?? "";
                    string album = node?["album"]?.GetValue<string>() ?? "";
                    string seriesTitle = node?["seriesTitle"]?.GetValue<string>() ?? "";
                    string seasonTitle = node?["seasonTitle"]?.GetValue<string>() ?? "";
                    string episodeNumber = node?["episodeNumber"]?.GetValue<string>() ?? "";
                    string contentType = node?["contentType"]?.GetValue<string>() ?? "";
                    string pageUrl = node?["pageUrl"]?.GetValue<string>() ?? "";
                    string titleSource = node?["titleSource"]?.GetValue<string>() ?? "";
                    bool mediaSessionAvailable = node?["mediaSessionAvailable"]?.GetValue<bool>() ?? false;
                    bool isLive = node?["isLive"]?.GetValue<bool>() ?? false;
                    bool playbackPositionAvailable = node?["playbackPositionAvailable"]?.GetValue<bool>() ?? false;
                    bool playbackAdvanced = node?["playbackAdvanced"]?.GetValue<bool>() ?? false;
                    bool isBuffering = node?["isBuffering"]?.GetValue<bool>() ?? false;
                    int mediaSessionArtworkCount = node?["mediaSessionArtworkCount"]?.GetValue<int>() ?? 0;
                    string mediaSessionArtworkSchemes = node?["mediaSessionArtworkSchemes"]?.GetValue<string>() ?? "";
                    string networkMetadataMatchedBy = node?["networkMetadataMatchedBy"]?.GetValue<string>() ?? "";
                    double position = node?["position"]?.GetValue<double>() ?? 0;
                    double duration = node?["duration"]?.GetValue<double>() ?? 0;
                    var artwork = new List<MediaArtworkCandidate>();
                    if (node?["artwork"] is JsonArray artworkNodes)
                    {
                        foreach (JsonNode? artworkNode in artworkNodes.Take(16))
                        {
                            if (artworkNode == null) continue;
                            artwork.Add(new MediaArtworkCandidate
                            {
                                Url = artworkNode["src"]?.GetValue<string>() ?? "",
                                Source = artworkNode["source"]?.GetValue<string>() ?? "",
                                Sizes = artworkNode["sizes"]?.GetValue<string>() ?? "",
                                MimeType = artworkNode["type"]?.GetValue<string>() ?? "",
                                Score = artworkNode["score"]?.GetValue<double>() ?? 0
                            });
                        }
                    }
                    ApplyResolvedNativeMediaMetadata(
                        pageUrl,
                        ref title,
                        ref seriesTitle,
                        ref seasonTitle,
                        ref episodeNumber,
                        ref contentType,
                        ref titleSource,
                        ref networkMetadataMatchedBy,
                        artwork);
                    string source = _currentWebAppUrl ?? "";
                    TrackWebMediaActivity(source, state, title, creator, position, duration,
                        new MediaMetadataSnapshot
                        {
                            AlbumTitle = album,
                            SeriesTitle = seriesTitle,
                            SeasonTitle = seasonTitle,
                            EpisodeNumber = episodeNumber,
                            ContentType = contentType,
                            PageUrl = pageUrl,
                            TitleSource = titleSource,
                            MediaSessionAvailable = mediaSessionAvailable,
                            IsLive = isLive,
                            PlaybackPositionAvailable = playbackPositionAvailable,
                            PlaybackAdvanced = playbackAdvanced,
                            IsBuffering = isBuffering,
                            MediaSessionArtworkCount = Math.Max(0, mediaSessionArtworkCount),
                            MediaSessionArtworkSchemes = mediaSessionArtworkSchemes,
                            NetworkMetadataMatchedBy = networkMetadataMatchedBy,
                            Artwork = artwork
                        });
                    if (string.Equals(state, "playing", StringComparison.OrdinalIgnoreCase) &&
                        ShouldRetainMediaSessionCookies(source) && sender is CoreWebView2 senderCore)
                    {
                        // Também renova o cofre durante o uso. A rotina possui throttle interno,
                        // então os heartbeats do player não causam escrita contínua em disco.
                        _ = CaptureRetainedMediaSessionCookiesAsync(
                            senderCore,
                            _activeMediaWebViewProfileName,
                            source);
                    }
                    if (string.Equals(state, "playing", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(title))
                        DiscordRpcManager.Instance.UpdateState("media", source, title, creator);
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[MediaHistory] Mensagem ignorada: " + ex.Message);
                }
                return;
            }

            if (msg == "vkb_native_backspace")
            {
                if (_vkbIsOpen && _vkbOwnerView == senderView)
                    SendVirtualKey(0x08);
                return;
            }

            bool isMainYouTubeMessage = _isCurrentSiteYouTube && !isPopup;
            if (isMainYouTubeMessage && msg.StartsWith("youtube_close_hold_progress:", StringComparison.Ordinal))
            {
                string rawProgress = msg["youtube_close_hold_progress:".Length..];
                if (double.TryParse(
                        rawProgress,
                        System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture,
                        out double progress))
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (_vkbIsOpen && _vkbOwnerView != null)
                            HideWebAppCloseHoldOverlay();
                        else
                            UpdateWebAppCloseHoldOverlay(Math.Clamp(progress, 0, 1));
                    });
                }
                return;
            }
            if (isMainYouTubeMessage && msg == "youtube_close_hold_cancel")
            {
                Dispatcher.Invoke(HideWebAppCloseHoldOverlay);
                return;
            }
            if (isMainYouTubeMessage && msg == "youtube_close_hold_complete")
            {
                Dispatcher.Invoke(() =>
                {
                    HideWebAppCloseHoldOverlay();
                    if (!_vkbIsOpen || _vkbOwnerView == null)
                        CloseYouTubeInline();
                });
                return;
            }

            if (_isGenericBrowserMode && msg.StartsWith("native_vkb_open:"))
            {
                if (DateTime.UtcNow < _genericBrowserVkbSuppressUntilUtc)
                {
                    LogMediaControllerDiagnostic("native-vkb-open-suppressed", extra: $"msg={TruncateForLog(msg, 260)}");
                    return;
                }

                try
                {
                    string payload = Uri.UnescapeDataString(msg["native_vkb_open:".Length..]);
                    var node = JsonNode.Parse(payload);
                    double bottom = node?["bottom"]?.GetValue<double>() ?? 0;
                    double top = node?["top"]?.GetValue<double>() ?? bottom;
                    double left = node?["left"]?.GetValue<double>() ?? 0;
                    double right = node?["right"]?.GetValue<double>() ?? left;
                    int requestId = Interlocked.Increment(ref _genericBrowserVkbOpenRequestId);
                    string sourceAtRequest = "";
                    try { sourceAtRequest = senderView.CoreWebView2?.Source ?? ""; } catch { }
                    LogMediaControllerDiagnostic("native-vkb-open-request", extra: $"request={requestId} source={TruncateForLog(sourceAtRequest, 260)} payload={TruncateForLog(payload, 220)}");

                    await Task.Delay(180).ConfigureAwait(false);

                    if (requestId != Interlocked.CompareExchange(ref _genericBrowserVkbOpenRequestId, requestId, requestId) ||
                        DateTime.UtcNow < _genericBrowserVkbSuppressUntilUtc ||
                        !_isGenericBrowserMode)
                    {
                        LogMediaControllerDiagnostic("native-vkb-open-canceled", extra: $"request={requestId} suppress={DateTime.UtcNow < _genericBrowserVkbSuppressUntilUtc} generic={_isGenericBrowserMode}");
                        return;
                    }

                    string sourceNow = "";
                    try { sourceNow = Dispatcher.Invoke(() => senderView.CoreWebView2?.Source ?? ""); } catch { return; }
                    if (!string.Equals(sourceAtRequest, sourceNow, StringComparison.Ordinal))
                    {
                        LogMediaControllerDiagnostic("native-vkb-open-source-changed", extra: $"request={requestId} before={TruncateForLog(sourceAtRequest, 220)} now={TruncateForLog(sourceNow, 220)}");
                        return;
                    }

                    Dispatcher.Invoke(() =>
                    {
                        var field = GenericBrowserFieldToScreen(senderView, left, top, right, bottom);
                        LogMediaControllerDiagnostic("native-vkb-open-dispatch", extra: $"request={requestId} field={field}");
                        OpenGenericBrowserKeyboard(GenericBrowserKeyboardTarget.WebInput, field, senderView);
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("[DoorpiBrowser] Falha ao abrir VKB nativo: " + ex.Message);
                }
                return;
            }

            if (_isGenericBrowserMode && msg == "native_vkb_closed")
            {
                LogMediaControllerDiagnostic("native-vkb-closed-message");
                Dispatcher.Invoke(() =>
                {
                    if (_genericBrowserKeyboardTarget == GenericBrowserKeyboardTarget.WebInput)
                        CloseGenericBrowserKeyboard(false);
                });
                return;
            }

            if (msg.StartsWith("vkb_opening", StringComparison.Ordinal) ||
                msg.StartsWith("vkb_opened", StringComparison.Ordinal))
            {
                LogMediaControllerDiagnostic("js-vkb-open-message", extra: msg);
                _vkbIsOpen = true;
                _vkbOwnerView = senderView;
                _vkbHasFocus = true;
                _webJsVkbOwnerInChildFrame = msg.EndsWith(":frame", StringComparison.Ordinal);
                _webJsVkbVisibleValid = true;
                _webJsVkbLastValidationUtc = DateTime.MinValue;
                _webJsVkbOpenedAtUtc = DateTime.UtcNow;
                if (isPopup)
                    _ = Dispatcher.InvokeAsync(EnsurePopupVkbControllerFocus);
                return;
            }
            if (msg.StartsWith("vkb_closed", StringComparison.Ordinal))
            {
                LogMediaControllerDiagnostic("js-vkb-closed-message");
                Interlocked.Increment(ref _webJsVkbCloseVersion);
                _vkbIsOpen = false;
                _vkbOwnerView = null;
                _vkbHasFocus = false;
                _webJsVkbOwnerInChildFrame = false;
                _webJsVkbVisibleValid = false;
                _webJsVkbOpenedAtUtc = DateTime.MinValue;
                return;
            }
            else if (msg.StartsWith("smtc:"))
            {
                var parts = msg.Split(':', 4);
                if (parts.Length < 2) return;

                string smtcTitle = parts.Length > 2 ? Uri.UnescapeDataString(parts[2]) : "";
                string smtcArtist = parts.Length > 3 ? Uri.UnescapeDataString(parts[3]) : "";

                if (parts[1] == "playing" && !string.IsNullOrWhiteSpace(smtcTitle))
                    DiscordRpcManager.Instance.UpdateState("media", _currentWebAppUrl ?? "", smtcTitle, smtcArtist);
            }
            if (msg == "player_loaded")
            {
                Dispatcher.Invoke(() => { if (_ytWebView != null) _ytWebView.ZoomFactor = 1.0; });
            }
            else if (msg == "web_keyboard_back_down")
            {
                if (!_webKeyboardBackSuppressUntilRelease)
                    _webKeyboardBackHeld = true;
            }
            else if (msg == "web_keyboard_back_up")
            {
                _webKeyboardBackHeld = false;
                _webKeyboardBackSuppressUntilRelease = false;
            }
            else if (msg == "web_keyboard_home")
            {
                Interlocked.Exchange(ref _webKeyboardHomeRequested, 1);
            }
            else if (msg == "close_app")
            {
                Dispatcher.Invoke(() => { if (isPopup) _popupWindow?.Close(); else CloseYouTubeInline(); });
            }
            else if (msg == "gp_right_click")
            {
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (msg.StartsWith("auto_install_extension_json:"))
            {
                if (!IsWebMessageFromHost(e, "chromewebstore.google.com")) return;
                try
                {
                    string encoded = msg["auto_install_extension_json:".Length..];
                    string payload = Uri.UnescapeDataString(encoded);
                    using var document = System.Text.Json.JsonDocument.Parse(payload);
                    var root = document.RootElement;
                    string extUrl = root.TryGetProperty("url", out var urlValue) ? urlValue.GetString() ?? "" : "";
                    string extName = root.TryGetProperty("name", out var nameValue) ? nameValue.GetString() ?? "" : "";
                    string extDescription = root.TryGetProperty("description", out var descriptionValue) ? descriptionValue.GetString() ?? "" : "";
                    string extImageUrl = root.TryGetProperty("imageUrl", out var imageValue) ? imageValue.GetString() ?? "" : "";

                    if (!Uri.TryCreate(extUrl, UriKind.Absolute, out var parsedUrl) ||
                        !string.Equals(parsedUrl.Host, "chromewebstore.google.com", StringComparison.OrdinalIgnoreCase)) return;

                    extName = extName.Trim();
                    bool genericExtensionName = string.IsNullOrWhiteSpace(extName) ||
                        extName.Equals("Chrome Web Store", StringComparison.OrdinalIgnoreCase) ||
                        extName.StartsWith("Chrome Web Store -", StringComparison.OrdinalIgnoreCase) ||
                        extName.Equals("ExtensÃµes", StringComparison.OrdinalIgnoreCase) ||
                        extName.Equals("Extensions", StringComparison.OrdinalIgnoreCase);
                    if (genericExtensionName)
                    {
                        string[] segments = parsedUrl.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                        int extensionIdIndex = Array.FindIndex(segments, segment =>
                            segment.Length == 32 && segment.All(character => character is >= 'a' and <= 'p'));
                        if (extensionIdIndex > 0)
                        {
                            string slug = Uri.UnescapeDataString(segments[extensionIdIndex - 1]).Replace('-', ' ').Trim();
                            if (!string.IsNullOrWhiteSpace(slug))
                                extName = System.Globalization.CultureInfo.CurrentCulture.TextInfo.ToTitleCase(slug);
                        }
                    }
                    if (string.IsNullOrWhiteSpace(extName)) extName = "ExtensÃ£o selecionada";
                    extDescription = extDescription.Trim();
                    extImageUrl = extImageUrl.Trim();
                    if (extName.Length > 200) extName = extName[..200];
                    if (extDescription.Length > 1000) extDescription = extDescription[..1000];
                    if (!Uri.TryCreate(extImageUrl, UriKind.Absolute, out var parsedImage) ||
                        (parsedImage.Scheme != Uri.UriSchemeHttps && parsedImage.Scheme != Uri.UriSchemeHttp))
                        extImageUrl = "";

                    Dispatcher.Invoke(() =>
                    {
                        try
                        {
                            System.Windows.Clipboard.SetText(extUrl);
                            webView.CoreWebView2.PostWebMessageAsString(
                                System.Text.Json.JsonSerializer.Serialize(new
                                {
                                    type = "clipboardText",
                                    text = extUrl,
                                    extensionCandidate = new
                                    {
                                        url = extUrl,
                                        name = extName,
                                        description = extDescription,
                                        imageUrl = extImageUrl
                                    }
                                }));
                        }
                        catch { }
                    });
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"[Doorpi] Não foi possível preparar a extensão selecionada: {ex.Message}");
                }
            }
            else if (msg.StartsWith("auto_install_extension:"))
            {
                if (!IsWebMessageFromHost(e, "chromewebstore.google.com")) return;
                string extUrl = msg["auto_install_extension:".Length..];
                Dispatcher.Invoke(() =>
                {
                    try
                    {
                        System.Windows.Clipboard.SetText(extUrl);
                        webView.CoreWebView2.PostWebMessageAsString(
                            System.Text.Json.JsonSerializer.Serialize(new { type = "clipboardText", text = extUrl }));
                    }
                    catch { }
                });
            }
            else if (msg.StartsWith("yt_state:"))
            {
                LogYouTubeTvState(msg["yt_state:".Length..]);
            }
            else if (msg == "doorpi_profile_hacked_done") { /* ack */ }
        }

        private static void LogYouTubeTvState(string payload)
        {
#if !DEBUG
            return;
#else
            try
            {
                string dir = DoorpiPaths.LogsFolder;
                Directory.CreateDirectory(dir);

                string line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {payload}{Environment.NewLine}";
                File.AppendAllText(Path.Combine(dir, "youtube-tv-state.log"), line);
                Debug.WriteLine("[YouTubeTV] " + payload);
            }
            catch { }
#endif
        }

        private static bool IsWebMessageFromHost(CoreWebView2WebMessageReceivedEventArgs e, string expectedHost)
        {
            try
            {
                if (!Uri.TryCreate(e.Source, UriKind.Absolute, out var source))
                    return false;

                return string.Equals(source.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
                       string.Equals(source.Host, expectedHost, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void YtOnWebResourceRequested(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            try
            {
                var uriStr = e.Request.Uri;
                if (string.IsNullOrEmpty(uriStr)) return;

                // ── Bloqueia trackers/ads que crasham o React do SteamGridDB ──────────
                if (uriStr.Contains("crwdcntrl.net") ||
                    uriStr.Contains("eyeota.") ||
                    uriStr.Contains("freestar.") ||
                    uriStr.Contains("ramp.js") ||
                    uriStr.Contains("playwire.com") ||
                    uriStr.Contains("confiant.") ||
                    uriStr.Contains("adsafeprotected"))
                {
                    YtBlockRequest(e);
                    return;
                }
                // ── EasyList — só bloqueia no YouTube TV ─────────────────────────────
                if (_isCurrentSiteYouTube && IsBlockedByEasyList(uriStr))
                {
                    YtBlockRequest(e);
                    return;
                }

                if (!_isCurrentSiteYouTube) return;


                // Apenas injeta o User-Agent do PS4 para manter a interface de TV ...
                if (uriStr.Contains("youtube.com") || uriStr.Contains("ytimg.com") ||
                    uriStr.Contains("googlevideo.com") || uriStr.Contains("yt3.ggpht.com"))
                {
                    e.Request.Headers.SetHeader("User-Agent", YT_UA);
                }
            }
            catch { }
        }

        private void YtBlockRequest(CoreWebView2WebResourceRequestedEventArgs e)
        {
            if (_ytWebView?.CoreWebView2?.Environment == null) return;
            string headers = "Access-Control-Allow-Origin: *\nAccess-Control-Allow-Methods: GET, POST, OPTIONS\nAccess-Control-Allow-Headers: *";
            e.Response = _ytWebView.CoreWebView2.Environment.CreateWebResourceResponse(null, 204, "No Content", headers);
        }

        private static async Task YtInjectAdBlockerAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    if (window.__doorpiInjected) return;
    window.__doorpiInjected = true;

    let originalYtcfgSet = null;
    let _ytcfg = window.ytcfg;
    Object.defineProperty(window, 'ytcfg', {
        get: function() { return _ytcfg; },
        set: function(newValue) {
            _ytcfg = newValue;
            if (_ytcfg && typeof _ytcfg.set === 'function') {
                if (!originalYtcfgSet) {
                    originalYtcfgSet = _ytcfg.set;
                    _ytcfg.set = function() {
                        let args = Array.prototype.slice.call(arguments);
                        let config = args[0];
                        if (typeof config === 'object' && config !== null) {
                            if (config.INNERTUBE_CONTEXT && config.INNERTUBE_CONTEXT.client) {
                                config.INNERTUBE_CONTEXT.client.platform = 'DESKTOP';
                                config.INNERTUBE_CONTEXT.client.clientFormFactor = 'UNKNOWN_FORM_FACTOR';
                                config.INNERTUBE_CONTEXT.client.osName = 'Windows';
                                config.INNERTUBE_CONTEXT.client.deviceMake = 'Doorpi';
                            }
                        }
                        return originalYtcfgSet.apply(this, args);
                    };
                }
            }
        },
        configurable: true
    });

    function overrideClientPayload(bodyStr) {
        try {
            let json = JSON.parse(bodyStr);
            if (json.context && json.context.client) {
                json.context.client.platform = 'DESKTOP';
                json.context.client.clientFormFactor = 'UNKNOWN_FORM_FACTOR';
                json.context.client.osName = 'Windows';
                json.context.client.deviceMake = 'Doorpi';
                return JSON.stringify(json);
            }
        } catch(e) {}
        return bodyStr;
    }

    function processJSON(obj) {
        if (!obj || typeof obj !== 'object') return false;
        let modified = false;
        if (Array.isArray(obj)) {
            for (let i = obj.length - 1; i >= 0; i--) {
                let item = obj[i];
                if (item && typeof item === 'object') {
                    if (item.tvMastheadAdRenderer || item.adSlotRenderer ||
                        item.promoShelfRenderer   || item.brandVideoSingletonRenderer ||
                        item.statementBannerRenderer) {
                        obj.splice(i, 1); modified = true;
                    } else { if (processJSON(item)) modified = true; }
                }
            }
        } else {
            const adKeys =['adPlacements','adSlots','playerAds','adBreakHeartbeatParams'];
            for (let key of Object.keys(obj)) {
                if (adKeys.includes(key)) { delete obj[key]; modified = true; }
                else if (obj[key] && typeof obj[key] === 'object') {
                    if (processJSON(obj[key])) modified = true;
                }
            }
        }
        return modified;
    }

    const origParse = JSON.parse;
    function containsAdMarkers(raw) {
        if (typeof raw !== 'string' || raw.length < 16) return false;
        return /adPlacements|adSlots|playerAds|adBreakHeartbeatParams|tvMastheadAdRenderer|adSlotRenderer|promoShelfRenderer|brandVideoSingletonRenderer|statementBannerRenderer/.test(raw);
    }

    // O bootstrap inicial do YouTube pode entregar player ads antes de qualquer
    // fetch/XHR observável. Inspecione apenas JSON que já contenha uma assinatura
    // explícita de anúncio; os demais parses não pagam o custo da árvore recursiva.
    JSON.parse = function() {
        const raw = arguments[0];
        const result = origParse.apply(this, arguments);
        if (containsAdMarkers(raw)) {
            try { processJSON(result); } catch(e) {}
        }
        return result;
    };

    function shouldCleanResponse(url) {
        return /\/youtubei\/v1\/(player|browse|next|search|guide)(?:[/?]|$)/i.test(url || '');
    }

    const origFetch = window.fetch;
    if (origFetch) {
        window.fetch = async function(...args) {
            let url = typeof args[0] === 'string' ? args[0] : (args[0]?.url || '');
            if (url.includes('/youtubei/v1/') && args[1] && typeof args[1].body === 'string')
                args[1].body = overrideClientPayload(args[1].body);
            const res = await origFetch.apply(this, args);
            if (shouldCleanResponse(url)) {
                try {
                    // Use o parser original para que a barreira global acima não
                    // processe a mesma resposta clonada duas vezes.
                    const json = origParse(await res.clone().text());
                    if (processJSON(json))
                        return new Response(JSON.stringify(json), {
                            status: res.status, statusText: res.statusText, headers: res.headers
                        });
                } catch(e) {}
            }
            return res;
        };
    }

    const origOpen = XMLHttpRequest.prototype.open;
    const origSend = XMLHttpRequest.prototype.send;
    XMLHttpRequest.prototype.open = function() {
        this._reqUrl = arguments[1] || '';
        return origOpen.apply(this, arguments);
    };
    XMLHttpRequest.prototype.send = function(body) {
        if (this._reqUrl && this._reqUrl.includes('/youtubei/v1/') && typeof body === 'string')
            body = overrideClientPayload(body);
        this.addEventListener('readystatechange', function() {
            if (this.readyState === 4 && shouldCleanResponse(this._reqUrl) && !this._doorpiCleaned) {
                try {
                    let isJson = this.responseType === 'json';
                    let data = isJson ? this.response : origParse(this.responseText);
                    if (processJSON(data)) {
                        let str = JSON.stringify(data);
                        Object.defineProperty(this, 'response',     { get: () => isJson ? data : str });
                        Object.defineProperty(this, 'responseText', { get: () => str });
                        this._doorpiCleaned = true;
                    }
                } catch(e) {}
            }
        });
        return origSend.call(this, body);
    };

    if ('serviceWorker' in navigator) {
        navigator.serviceWorker.getRegistrations()
            .then(regs => { for (let r of regs) r.unregister(); })
            .catch(() => {});
    }
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectZoomHackAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    const check = setInterval(() => {
        if (document.querySelector('.html5-main-video')) {
            window.chrome.webview.postMessage('player_loaded');
            clearInterval(check);
        }
    }, 500);
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectGamepadAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    if (window.__doorpiGamepadInjected) return;
    window.__doorpiGamepadInjected = true;

    // The native C# controller loop is the only input owner. This injected layer
    // only hides the browser Gamepad API from sites that would otherwise react twice.
    const doorpiGetGamepads = () => [];
    try {
        Object.defineProperty(navigator, 'getGamepads', {
            value: function() { return []; },
            configurable: true
        });
    } catch(_) {}
    try {
        Object.defineProperty(Navigator.prototype, 'getGamepads', {
            value: function() { return []; },
            configurable: true
        });
    } catch(_) {}
    try {
        window.addEventListener('gamepadconnected', e => e.stopImmediatePropagation(), true);
        window.addEventListener('gamepaddisconnected', e => e.stopImmediatePropagation(), true);
    } catch(_) {}

    if (window.top !== window) return;

    let buttonStates = {}, buttonHoldTimes = {}, buttonRepeatCount = {};
    let activeGamepadSources = new Set();
    let lastFireByKey = {};
    const YT_INITIAL_REPEAT_MS = 700;
    const YT_REPEAT_MS = 130;
    const YT_CLOSE_HOLD_MS = 1450;
    const YT_CLOSE_INDICATOR_MS = 220;
    const closeHoldStartedAt = new Map();
    let closeHoldUiActive = false;
    let closeHoldCompleted = false;
    let closeHoldLastPostAt = 0;

    function fireKey(code, key, source) {
        const now = Date.now();
        const fireKeyId = `${source || 'pad'}:${key}`;
        if (key !== 'Escape' && lastFireByKey[fireKeyId] && now - lastFireByKey[fireKeyId] < 160) return;
        lastFireByKey[fireKeyId] = now;

        document.dispatchEvent(new KeyboardEvent('keydown', { bubbles: true, cancelable: true, keyCode: code, which: code, key: key }));
        setTimeout(() => {
            document.dispatchEvent(new KeyboardEvent('keyup', { bubbles: true, cancelable: true, keyCode: code, which: code, key: key }));
        }, 20);
    }

    window.handleBackButton = function(source) {
        fireKey(27, 'Escape', source);
    };

    function processButton(source, idx, pressed, code, key) {
        const stateKey = `${source}:${idx}`;
        if (idx === 1) {
            if (pressed && !buttonStates[stateKey])  { window.handleBackButton(source); buttonStates[stateKey] = true; }
            else if (!pressed)                       buttonStates[stateKey] = false;
            return;
        }
        if (pressed) {
            if (!buttonStates[stateKey]) {
                fireKey(code, key, source);
                buttonStates[stateKey] = true; buttonHoldTimes[stateKey] = Date.now(); buttonRepeatCount[stateKey] = 0;
            } else {
                let held = Date.now() - buttonHoldTimes[stateKey];
                if (held > YT_INITIAL_REPEAT_MS) {
                    let expected = Math.floor((held - YT_INITIAL_REPEAT_MS) / YT_REPEAT_MS);
                    if (expected > buttonRepeatCount[stateKey]) { fireKey(code, key, source); buttonRepeatCount[stateKey] = expected; }
                }
            }
        } else { buttonStates[stateKey] = false; }
    }

    function clearGamepadSource(source) {
        const prefix = `${source}:`;
        for (const key of Object.keys(buttonStates)) if (key.startsWith(prefix)) delete buttonStates[key];
        for (const key of Object.keys(buttonHoldTimes)) if (key.startsWith(prefix)) delete buttonHoldTimes[key];
        for (const key of Object.keys(buttonRepeatCount)) if (key.startsWith(prefix)) delete buttonRepeatCount[key];
        for (const key of Object.keys(lastFireByKey)) if (key.startsWith(prefix)) delete lastFireByKey[key];
        closeHoldStartedAt.delete(source);
    }

    function isDoorpiVkbOpen() {
        try {
            return window._vkbIsOpen === true || window.__doorpiVkbIsActuallyOpen?.() === true;
        } catch(_) {
            return window._vkbIsOpen === true;
        }
    }

    function postCloseHold(message) {
        try { window.chrome.webview.postMessage(message); } catch(_) {}
    }

    function updateCloseHold(pads, allowInput) {
        const now = performance.now();
        const seen = new Set();
        let anyBPressed = false;
        let longestHoldMs = 0;

        if (allowInput && !isDoorpiVkbOpen()) {
            pads.forEach((gp, arrayIndex) => {
                const source = `gp${Number.isInteger(gp.index) ? gp.index : arrayIndex}`;
                seen.add(source);
                if (!gp.buttons[1]?.pressed) {
                    closeHoldStartedAt.delete(source);
                    return;
                }

                anyBPressed = true;
                if (!closeHoldStartedAt.has(source)) closeHoldStartedAt.set(source, now);
                longestHoldMs = Math.max(longestHoldMs, now - closeHoldStartedAt.get(source));
            });
        }

        for (const source of Array.from(closeHoldStartedAt.keys())) {
            if (!seen.has(source)) closeHoldStartedAt.delete(source);
        }

        if (closeHoldCompleted) {
            if (!anyBPressed) closeHoldCompleted = false;
            return;
        }

        if (!anyBPressed) {
            if (closeHoldUiActive) postCloseHold('youtube_close_hold_cancel');
            closeHoldUiActive = false;
            closeHoldLastPostAt = 0;
            return;
        }

        const progress = Math.max(0, Math.min(1,
            (longestHoldMs - YT_CLOSE_INDICATOR_MS) /
            (YT_CLOSE_HOLD_MS - YT_CLOSE_INDICATOR_MS)));

        if (progress > 0 && (now - closeHoldLastPostAt >= 45 || progress >= 1)) {
            closeHoldUiActive = true;
            closeHoldLastPostAt = now;
            postCloseHold(`youtube_close_hold_progress:${progress.toFixed(4)}`);
        }

        if (longestHoldMs >= YT_CLOSE_HOLD_MS) {
            closeHoldCompleted = true;
            closeHoldUiActive = false;
            closeHoldStartedAt.clear();
            postCloseHold('youtube_close_hold_complete');
        }
    }

    const map = {
        0:[13,'Enter'], 2:[170,'*'],
        4:[115,'F4'],   5:[116,'F5'], 6:[113,'F2'], 7:[114,'F3'],
        12:[38,'ArrowUp'], 13:[40,'ArrowDown'], 14:[37,'ArrowLeft'], 15:[39,'ArrowRight'],
    };

    function pollGamepad() {
        try {
            const seen = new Set();
            const pads = Array.from(doorpiGetGamepads?.() ?? []).filter(Boolean);
            const allowInput = document.hasFocus();
            if (allowInput) {
                pads.forEach((gp, arrayIndex) => {
                    const source = `gp${Number.isInteger(gp.index) ? gp.index : arrayIndex}`;
                    seen.add(source);
                    if (!activeGamepadSources.has(source)) clearGamepadSource(source);

                    for (const [idx,[code,key]] of Object.entries(map))
                        processButton(source, Number(idx), !!gp.buttons[idx]?.pressed, code, key);
                    const dpadUp = !!gp.buttons[12]?.pressed;
                    const dpadDown = !!gp.buttons[13]?.pressed;
                    const dpadLeft = !!gp.buttons[14]?.pressed;
                    const dpadRight = !!gp.buttons[15]?.pressed;
                    const axisX = gp.axes[0] || 0;
                    const axisY = gp.axes[1] || 0;
                    processButton(source, 100, !dpadUp && !dpadDown && axisY < -0.5, 38, 'ArrowUp');
                    processButton(source, 101, !dpadUp && !dpadDown && axisY >  0.5, 40, 'ArrowDown');
                    processButton(source, 102, !dpadLeft && !dpadRight && axisX < -0.5, 37, 'ArrowLeft');
                    processButton(source, 103, !dpadLeft && !dpadRight && axisX >  0.5, 39, 'ArrowRight');
                    processButton(source, 1, !!gp.buttons[1]?.pressed, 27, 'Escape');
                });
            }
            updateCloseHold(pads, allowInput);
            activeGamepadSources.forEach(source => { if (!seen.has(source)) clearGamepadSource(source); });
            activeGamepadSources = seen;
        } catch(_) {}
        requestAnimationFrame(pollGamepad);
    }
    pollGamepad();
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectStateLoggerAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    if (window.__doorpiYtStateLogger) return;
    window.__doorpiYtStateLogger = true;

    let _last = '';
    let _ticks = 0;

    function has(sel) {
        try {
            if (document.querySelector(sel)) return true;
            for (const el of document.querySelectorAll('*')) {
                if (el.shadowRoot && el.shadowRoot.querySelector(sel)) return true;
            }
        } catch(_) {}
        return false;
    }

    function count(sel) {
        try {
            let total = document.querySelectorAll(sel).length;
            for (const el of document.querySelectorAll('*')) {
                if (el.shadowRoot) total += el.shadowRoot.querySelectorAll(sel).length;
            }
            return total;
        } catch(_) { return -1; }
    }

    function pageTypeFromBody() {
        try {
            const classes = Array.from(document.body?.classList || []);
            return classes.filter(c => c.indexOf('WEB_PAGE_TYPE_') === 0).join('|');
        } catch(_) { return ''; }
    }

    function post(reason) {
        try {
            const payload = {
                reason,
                href: location.href,
                pathname: location.pathname,
                hash: location.hash,
                title: document.title || '',
                readyState: document.readyState,
                bodyClasses: Array.from(document.body?.classList || []).slice(0, 40).join(' '),
                pageType: pageTypeFromBody(),
                ytcfgPageType: (window.ytcfg?.get?.('PAGE_TYPE') || window.ytcfg?.get?.('WEB_PAGE_TYPE') || ''),
                loggedIn: window.ytcfg?.get?.('LOGGED_IN'),
                hasApp: has('ytlr-app'),
                hasAccountSelector: has('ytlr-account-selector'),
                hasWelcome: has('ytlr-welcome'),
                hasWatch: has('ytlr-watch,#watch'),
                hasPlayer: has('ytlr-player,video'),
                accountSelectorCount: count('ytlr-account-selector'),
                hostCount: count('ytlr-app,ytlr-watch,ytlr-browse,ytlr-guide')
            };
            const key = JSON.stringify(payload);
            if (key === _last && reason !== 'heartbeat') return;
            _last = key;
            window.chrome.webview.postMessage('yt_state:' + key);
        } catch(_) {}
    }

    post('document-created');
    document.addEventListener('DOMContentLoaded', () => post('dom-content-loaded'), true);
    window.addEventListener('load', () => post('window-load'), true);
    window.addEventListener('hashchange', () => post('hashchange'), true);
    window.addEventListener('popstate', () => post('popstate'), true);

    const observer = new MutationObserver(() => post('mutation'));
    const waitBody = setInterval(() => {
        try {
            if (!document.body) return;
            clearInterval(waitBody);
            observer.observe(document.body, { childList: true, subtree: true, attributes: true, attributeFilter: ['class'] });
            post('observer-start');
        } catch(_) {}
    }, 50);

    const heartbeat = setInterval(() => {
        _ticks++;
        post(_ticks % 5 === 0 ? 'heartbeat' : 'poll');
        if (_ticks >= 60) clearInterval(heartbeat);
    }, 500);
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectForceUserSelectionAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    try {
        if (sessionStorage.getItem('doorpi_profile_hacked_once')) return;
        sessionStorage.setItem('doorpi_profile_hacked_once', '1');
    } catch(e) {}

    if (window.__doorpiProfileHacked) return;
    window.__doorpiProfileHacked = true;

    function showOverlay() {
        try {
            if (document.getElementById('doorpi-overlay-solid')) return;
            const ov = document.createElement('div');
            ov.id = 'doorpi-overlay-solid';
            ov.style.cssText = 'position:fixed;inset:0;background:#282828;z-index:2147483647;pointer-events:auto;opacity:1;transition:none';
            (document.documentElement || document.body).appendChild(ov);
        } catch(e) {}
    }

    function hideOverlay() {
        try {
            const ov = document.getElementById('doorpi-overlay-solid');
            if (ov) ov.remove();
        } catch(e) {}
    }

    function isAccountSelector() {
        try { return !!(document.body?.classList?.contains('WEB_PAGE_TYPE_ACCOUNT_SELECTOR')); }
        catch(e) { return false; }
    }
    function isWelcomePage() {
        try {
            return !!(document.body?.classList?.contains('WEB_PAGE_TYPE_WELCOME') ||
                      document.body?.classList?.contains('WEB_PAGE_TYPE_CHANNEL_CREATION'));
        } catch(e) { return false; }
    }
    function isBrowsePage() {
        try {
            return !!(document.body?.classList?.contains('WEB_PAGE_TYPE_BROWSE') ||
                      document.body?.classList?.contains('WEB_PAGE_TYPE_WATCH'));
        } catch(e) { return false; }
    }
    function isDone() { return isAccountSelector() || isWelcomePage(); }

    function logHack(action) {
        try {
            window.chrome.webview.postMessage('yt_state:' + JSON.stringify({
                reason: 'profile-hack-' + action,
                href: location.href,
                pathname: location.pathname,
                hash: location.hash,
                title: document.title || '',
                bodyClasses: Array.from(document.body?.classList || []).slice(0, 40).join(' '),
                isAccountSelector: isAccountSelector(),
                isWelcomePage: isWelcomePage()
            }));
        } catch(e) {}
    }

    function fireEscape() {
        logHack('escape');
        try {
            document.dispatchEvent(new KeyboardEvent('keydown', { bubbles:true, cancelable:true, keyCode:27, which:27, key:'Escape' }));
            setTimeout(() => {
                document.dispatchEvent(new KeyboardEvent('keyup', { bubbles:true, cancelable:true, keyCode:27, which:27, key:'Escape' }));
            }, 10);
        } catch(e) {}
    }

    function finish() {
        logHack('done');
        hideOverlay();
        try { window.chrome.webview.postMessage('doorpi_profile_hacked_done'); } catch(e) {}
    }

    function startLoop() {
        if (isDone()) { finish(); return; }
        logHack('start');
        showOverlay();

        const safetyTimer = setTimeout(() => {
            clearInterval(poller);
            logHack('timeout');
            hideOverlay();
            try { window.chrome.webview.postMessage('doorpi_profile_hacked_done'); } catch(e) {}
        }, 60000);

        const poller = setInterval(() => {
            try {
                if (isWelcomePage()) {
                    clearInterval(poller); clearTimeout(safetyTimer);
                    hideOverlay();
                    try { window.chrome.webview.postMessage('doorpi_profile_hacked_done'); } catch(e) {}
                    return;
                }
                if (isAccountSelector()) {
                    clearInterval(poller); clearTimeout(safetyTimer);
                    finish(); return;
                }
                fireEscape(); fireEscape();
            } catch(e) {}
        }, 80);
    }

    function waitForApp() {
        const selectors = 'ytlr-app, ytlr-watch, #watch, .ytlr-masthead-renderer, #thumbnail-items';
        if (isBrowsePage() || document.querySelector(selectors)) { startLoop(); return; }

        const observer = new MutationObserver(() => {
            try {
                if (isBrowsePage() || document.querySelector(selectors)) { observer.disconnect(); startLoop(); }
            } catch(e) {}
        });

        const waitBody = setInterval(() => {
            try {
                if (document.body) {
                    clearInterval(waitBody);
                    if (isDone()) { finish(); return; }
                    if (isBrowsePage() || document.querySelector(selectors)) { startLoop(); return; }
                    observer.observe(document.body, { childList: true, subtree: true });
                }
            } catch(e) {}
        }, 16);
    }

    try {
        window.addEventListener('beforeunload', hideOverlay);
        window.addEventListener('unload',       hideOverlay);
    } catch(e) {}

    waitForApp();
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectUltrawideFixAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    if (window.__doorpiUltrawide) return;
    window.__doorpiUltrawide = true;

    const SELECTORS =[
        '#container', 'ytlr-tv-surface-content-renderer', 'yt-virtual-list',
        'ytlr-animated-overlay', 'ytlr-rich-grid-renderer', 'ytlr-search-container',
        'ytlr-two-column-renderer',
        'ytlr-two-column-browse-results-renderer', 'ytlr-section-list-renderer',
        'ytlr-item-section-renderer', 'ytlr-horizontal-list-renderer',
    ];

    function isAccountPage() {
        return !!(document.body?.classList?.contains('WEB_PAGE_TYPE_ACCOUNT_SELECTOR') ||
                  document.body?.classList?.contains('WEB_PAGE_TYPE_WELCOME')          ||
                  document.body?.classList?.contains('WEB_PAGE_TYPE_CHANNEL_CREATION'));
    }

    function applyFix(el)        { if (!el) return; el.style.setProperty('width','100vw','important'); el.style.setProperty('max-width','100vw','important'); }
    function applyAccountFix(el) { if (!el) return; applyFix(el); el.style.setProperty('background-size','cover','important'); }
    function applyLogoFix(el)    { if (!el) return; el.style.setProperty('left','86vw','important'); }
    function applyLockupFix(el)  {
        if (!el) return;
        applyFix(el);
        el.style.setProperty('display','flex','important');
        el.style.setProperty('flex-direction','column','important');
        el.style.setProperty('align-items','center','important');
    }

    function fakeScrollToForceLoad() {
        document.querySelectorAll('ytlr-horizontal-list-renderer, yt-virtual-list').forEach(el => {
            try { el.scrollTop += 1; requestAnimationFrame(() => { el.scrollTop -= 1; }); } catch(_) {}
        });
    }

    function forceVirtualListRecalc() {
        const targets =[
            ...document.querySelectorAll('yt-virtual-list'),
            ...document.querySelectorAll('ytlr-rich-grid-renderer'),
            ...document.querySelectorAll('ytlr-section-list-renderer'),
            ...document.querySelectorAll('ytlr-item-section-renderer'),
            ...document.querySelectorAll('ytlr-horizontal-list-renderer'),
        ];
        targets.forEach(el => {
            try {
                const orig = el.getBoundingClientRect.bind(el);
                el.getBoundingClientRect = function() {
                    const r = orig();
                    return { ...r, width: window.innerWidth, right: window.innerWidth, toJSON: r.toJSON };
                };
            } catch(_) {}
            try { const ro = new ResizeObserver(()=>{}); ro.observe(el); ro.unobserve(el); ro.disconnect(); } catch(_) {}
            try { el.dispatchEvent(new Event('resize', { bubbles: false })); } catch(_) {}
            try { el.updateLayoutParameters?.(); } catch(_) {}
            try { el.requestUpdate?.(); } catch(_) {}
        });
        window.dispatchEvent(new UIEvent('resize', { view: window, bubbles: true }));
        setTimeout(fakeScrollToForceLoad, 50);
    }

    let _recalcScheduled = false;
    function scheduleRecalc() {
        if (_recalcScheduled) return;
        _recalcScheduled = true;
        setTimeout(() => {
            _recalcScheduled = false;
            forceVirtualListRecalc();
            setTimeout(forceVirtualListRecalc, 600);
        }, 200);
    }

    function tryFix() {
        document.querySelectorAll('ytlr-logo-entity').forEach(applyLogoFix);
        document.querySelectorAll('*').forEach(el => {
            if (!el.shadowRoot) return;
            el.shadowRoot.querySelectorAll('ytlr-logo-entity').forEach(applyLogoFix);
        });
        document.querySelectorAll('ytlr-account-selector').forEach(applyAccountFix);
        document.querySelectorAll('*').forEach(el => {
            if (!el.shadowRoot) return;
            el.shadowRoot.querySelectorAll('ytlr-account-selector').forEach(applyAccountFix);
        });
        if (isAccountPage()) return;
        document.querySelectorAll('yt-lockup-view-model').forEach(applyLockupFix);
        document.querySelectorAll('*').forEach(el => {
            if (!el.shadowRoot) return;
            el.shadowRoot.querySelectorAll('yt-lockup-view-model').forEach(applyLockupFix);
        });
        let applied = false;
        SELECTORS.forEach(sel => { document.querySelectorAll(sel).forEach(el => { applyFix(el); applied = true; }); });
        document.querySelectorAll('*').forEach(el => {
            if (!el.shadowRoot) return;
            SELECTORS.forEach(sel => { el.shadowRoot.querySelectorAll(sel).forEach(el2 => { applyFix(el2); applied = true; }); });
        });
        if (applied) scheduleRecalc();
    }

    const observer = new MutationObserver(tryFix);
    function start() { tryFix(); observer.observe(document.body, { childList: true, subtree: true }); }
    if (document.body) start();
    else { const wait = setInterval(() => { if (document.body) { clearInterval(wait); start(); } }, 16); }
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }

        private static async Task YtInjectPlayerBackgroundAsync(CoreWebView2 cw)
        {
            const string script = @"
(function() {
    if (window.__doorpiPlayerBg) return;
    window.__doorpiPlayerBg = true;

    const BLUR_PX = 24, OPACITY = 0.55, BG_ID = 'doorpi-player-bg', STYLE_ID = 'doorpi-player-style';
    let _canvas = null, _ctx = null, _src = null;

    function injectCSS() {
        if (document.getElementById(STYLE_ID)) return;
        const sn = document.querySelector('style[nonce]');
        const nonce = sn?.nonce || sn?.getAttribute('nonce') || '';
        const el = document.createElement('style'); el.id = STYLE_ID;
        if (nonce) el.nonce = nonce;
        el.textContent =
            'ytlr-player::before,ytlr-player::after{display:none!important;background:transparent!important;}' +
            'ytlr-player{background:transparent!important;position:relative!important;z-index:0!important;}';
        (document.head || document.documentElement).appendChild(el);
    }

    function ensureBg() {
        if (document.getElementById(BG_ID)) return;
        const bg = document.createElement('div');
        bg.id = BG_ID;
        bg.style.cssText = 'position:fixed!important;inset:0!important;z-index:-1!important;pointer-events:none!important;overflow:hidden!important;';
        _canvas = document.createElement('canvas');
        _canvas.width = window.innerWidth || 1920;
        _canvas.height = window.innerHeight || 1080;
        _canvas.style.cssText =
            'position:absolute!important;inset:0!important;width:100%!important;height:100%!important;' +
            'filter:blur(' + BLUR_PX + 'px)!important;opacity:' + OPACITY + '!important;transform:scale(1.08)!important;';
        _ctx = _canvas.getContext('2d');
        _ctx.fillStyle = '#0f0f0f';
        _ctx.fillRect(0, 0, _canvas.width, _canvas.height);
        bg.appendChild(_canvas);
        document.body.appendChild(bg);
        window.addEventListener('resize', () => {
            if (!_canvas) return;
            _canvas.width = window.innerWidth; _canvas.height = window.innerHeight;
            if (!_src) { _ctx.fillStyle = '#0f0f0f'; _ctx.fillRect(0, 0, _canvas.width, _canvas.height); }
        }, { passive: true });
    }

    function drawLoop() {
        requestAnimationFrame(drawLoop);
        if (!_src || !_ctx || !_canvas || _src.readyState < 2) return;
        try { _ctx.drawImage(_src, 0, 0, _canvas.width, _canvas.height); } catch(e) {}
    }

    let _currentVideo = null;
    function findVideo() {
        let v = document.querySelector('video.html5-main-video');
        if (v) return v;
        for (const host of document.querySelectorAll('*')) {
            if (!host.shadowRoot) continue;
            v = host.shadowRoot.querySelector('video.html5-main-video');
            if (v) return v;
        }
        return null;
    }

    const domObserver = new MutationObserver(() => {
        const found = findVideo();
        if (found && found !== _currentVideo) {
            _currentVideo = found;
            const tryStart = () => { _src = found; };
            if (found.readyState >= 2) tryStart();
            else {
                found.addEventListener('loadeddata', tryStart, { once: true, passive: true });
                found.addEventListener('playing',    tryStart, { once: true, passive: true });
            }
        } else if (!found && _currentVideo) { _currentVideo = null; _src = null; }
    });

    function start() {
        if (!document.body) { setTimeout(start, 50); return; }
        ensureBg(); injectCSS(); drawLoop();
        domObserver.observe(document.documentElement, { childList: true, subtree: true });
    }
    start();
})();";
            await cw.AddScriptToExecuteOnDocumentCreatedAsync(script);
        }
    }
}
