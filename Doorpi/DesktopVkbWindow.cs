using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Doorpi
{
    public enum VkbLayer { Alpha, Special }

    public class VkbKey
    {
        public string Value { get; set; } = "";
        public string Display { get; set; } = "";
        public int Columns { get; set; } = 1;
        public bool IsAction { get; set; }
        public string? ControllerIcon { get; set; }
    }

    public enum VkbHoldAction
    {
        MoveUp,
        MoveDown,
        MoveLeft,
        MoveRight,
        Press,
        CursorLeft,
        CursorRight,
        ToggleLayer
    }

    public class DesktopVkbWindow : Window
    {
        // ── Strings de Localização ──
        public string StrBackspace { get; private set; } = "Apagar";
        public string StrEnter { get; private set; } = "Enter";
        public string StrClose { get; private set; } = "Fechar";
        public string StrShift { get; private set; } = "Maiúsc";
        public string StrSpace { get; private set; } = "Espaço";
        public string StrSym { get; private set; } = "&123";
        public string StrAbc { get; private set; } = "ABC";

        // ── Win32 & Ocultação do Teclado Nativo ──
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        private DispatcherTimer? _topmostTimer;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            SetWindowLong(helper.Handle, GWL_EXSTYLE, GetWindowLong(helper.Handle, GWL_EXSTYLE) | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);

            Task.Run(() => {
                try { foreach (var p in System.Diagnostics.Process.GetProcessesByName("TabTip")) p.Kill(); }
                catch { }
            });

            _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _topmostTimer.Tick += (s, ev) => SetWindowPos(helper.Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            _topmostTimer.Start();
        }

        protected override void OnClosed(EventArgs e)
        {
            _topmostTimer?.Stop();
            StopHold();
            base.OnClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo
        {
            public int Size;
            public ScreenRect Monitor, Work;
            public uint Flags;
        }
        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(ScreenPoint point, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        private double _topPosition, _bottomPosition;

        // O ponto do I-beam e os limites do WebView chegam em pixels da tela.
        // Converter também a origem da área útil (pode ser negativa no segundo monitor).
        internal void PositionAt(Rect screenTarget, bool nearField = true)
        {
            var point = new ScreenPoint
            {
                X = (int)(screenTarget.X + screenTarget.Width / 2),
                Y = (int)(screenTarget.Y + screenTarget.Height / 2)
            };
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
            var dpi = VisualTreeHelper.GetDpi(this);
            var work = SystemParameters.WorkArea;
            const uint MonitorDefaultToNearest = 2;
            if (GetMonitorInfo(MonitorFromPoint(point, MonitorDefaultToNearest), ref info))
            {
                var w = info.Work;
                work = new Rect(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
                work.Scale(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY);
            }
            screenTarget.Scale(1 / dpi.DpiScaleX, 1 / dpi.DpiScaleY);
            ConfigureLayout(work, nearField ? screenTarget : null);
        }

        internal void ConfigureLayout(Rect work, Rect? field = null)
        {
            double edge = Math.Round(Math.Min(work.Width, work.Height) * .018);
            // Limitar pela altura evita ampliar o teclado pela largura extra de um ultrawide.
            double preferred = Math.Max(548, work.Height * .65 + 24);
            Width = Math.Floor(Math.Min(preferred, Math.Min(work.Width, work.Height) * .82));
            Height = Math.Ceiling(Width * KeyboardHeight / KeyboardWidth);
            _topPosition = work.Top + edge;
            _bottomPosition = work.Bottom - edge - Height;
            double center = field is Rect anchor ? anchor.X + anchor.Width / 2 : work.X + work.Width / 2;
            Left = Math.Clamp(Math.Round(center - Width / 2), work.Left + edge, work.Right - edge - Width);
            Top = _bottomPosition;
            if (field is not Rect target) return;

            // Um clique nativo só informa o cursor. Reserve espaço para a linha de texto.
            double gap = target.Height > 0 ? 12 : Math.Max(34, work.Height * .03);
            double below = target.Bottom + gap;
            double above = target.Top - gap - Height;
            if (below <= _bottomPosition) Top = Math.Max(_topPosition, below);
            else if (above >= _topPosition) Top = Math.Min(_bottomPosition, above);
            else if (target.Top - work.Top > work.Bottom - target.Bottom) Top = _topPosition;
        }

        public void TogglePosition() =>
            Top = Top < (_topPosition + _bottomPosition) / 2 ? _bottomPosition : _topPosition;

        private VkbKey[][] _alphaKeys = Array.Empty<VkbKey[]>();
        private VkbKey[][] _specialKeys = Array.Empty<VkbKey[]>();
        private VkbKey[][] CurrentKeys => _layer == VkbLayer.Alpha ? _alphaKeys : _specialKeys;

        private VkbLayer _layer = VkbLayer.Alpha;
        private int _row = 1;
        private int _track;
        private int _col = 0;
        private bool _shifted = false;

        // ── Variável de estado para a Acentuação (Dead Keys) ──
        private string? _pendingAccent = null;

        private KeyVisual[][] _uiKeys = null!;

        private readonly DispatcherTimer _holdTimer = new DispatcherTimer();
        private Action? _pendingRepeat;
        private bool _initialFired;

        private const int HOLD_INITIAL_MS = 380;
        private const int HOLD_REPEAT_MS = 75;

        public event Action<string>? OnKeyPressed;
        public event Action? OnCloseRequested;

        public DesktopVkbWindow()
        {
            BuildKeyLayouts();
            WireHoldTimer();

            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Background = Surface;
            Topmost = true;
            ShowActivated = false;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ConfigureLayout(SystemParameters.WorkArea);
            BuildUI();
        }

        public void SetLocalization(string bksp, string enter, string close, string shift, string space, string sym, string abc)
        {
            StrBackspace = bksp ?? StrBackspace;
            StrEnter = enter ?? StrEnter;
            StrClose = close ?? StrClose;
            StrShift = shift ?? StrShift;
            StrSpace = space ?? StrSpace;
            StrSym = sym ?? StrSym;
            StrAbc = abc ?? StrAbc;

            BuildKeyLayouts();
            RefreshVisuals();
        }

        // Mesma ordem, colunas e atalhos do teclado interno (240-virtual-keyboard.js).
        private void BuildKeyLayouts()
        {
            static VkbKey[] Row(string text) =>
                text.Select(ch => new VkbKey { Value = ch.ToString(), Display = ch.ToString() }).ToArray();

            static VkbKey Command(string value, string display, int columns, string? hint = null) =>
                new() { Value = value, Display = display, Columns = columns, IsAction = true, ControllerIcon = hint };

            VkbKey[] Commands(VkbKey layer) => new[]
            {
                Command("SHIFT", StrShift, 2, "L3"), layer, Command(".com", ".com", 2),
                Command("SPACE", StrSpace, 4, "Y"), Command("BKSP", StrBackspace, 2, "X")
            };
            var footer = new[]
            {
                Command("CURSOR_LEFT", "←", 2, "LB"), Command("CURSOR_RIGHT", "→", 2, "RB"),
                Command("CANCEL", StrClose, 4, "B"), Command("ENTER", StrEnter, 4, "☰")
            };

            _alphaKeys = new[]
            {
                Row("1234567890-@"), Row("qwertyuiop´/"), Row("asdfghjklç~:"), Row("zxcvbnm,.^?_"),
                Commands(Command("SYM", StrSym, 2, "LT")), footer
            };
            _specialKeys = new[]
            {
                Row("!@#$%&*()_+–"), Row("/\\|=÷×{}[]`°"), Row(":;\"'€£¥©®¢¨§"), Row("<>¿¡~´^,.?-…"),
                Commands(Command("ABC", StrAbc, 2, "LT")), footer
            };
        }

        private void WireHoldTimer()
        {
            _holdTimer.Tick += (_, __) => {
                if (!_initialFired) { _initialFired = true; _holdTimer.Interval = TimeSpan.FromMilliseconds(HOLD_REPEAT_MS); }
                _pendingRepeat?.Invoke();
            };
        }

        public void BeginHold(VkbHoldAction action)
        {
            StopHold();
            Action? act = BuildAction(action);
            _pendingRepeat = act;
            _initialFired = false;
            _holdTimer.Interval = TimeSpan.FromMilliseconds(HOLD_INITIAL_MS);
            _holdTimer.Start();
            act?.Invoke();
        }

        public void EndHold(VkbHoldAction _) => StopHold();
        public void StopHold() { _holdTimer.Stop(); _pendingRepeat = null; }

        private Action? BuildAction(VkbHoldAction action)
        {
            switch (action)
            {
                case VkbHoldAction.MoveUp: return () => MoveSelection(-1, 0);
                case VkbHoldAction.MoveDown: return () => MoveSelection(1, 0);
                case VkbHoldAction.MoveLeft: return () => MoveSelection(0, -1);
                case VkbHoldAction.MoveRight: return () => MoveSelection(0, 1);
                case VkbHoldAction.Press: return PressCurrentKey;
                case VkbHoldAction.CursorLeft: return () => { FlushPendingAccent(); OnKeyPressed?.Invoke("CURSOR_LEFT"); };
                case VkbHoldAction.CursorRight: return () => { FlushPendingAccent(); OnKeyPressed?.Invoke("CURSOR_RIGHT"); };
                case VkbHoldAction.ToggleLayer: return ToggleAlphaSpecialLayer;
                default: return null;
            }
        }

        public bool ConsumeCancelPress()
        {
            if (!IsVisible) return false;
            OnCloseRequested?.Invoke();
            return true;
        }

        public void MoveSelection(int dr, int dc)
        {
            int newRow = (_row + dr + CurrentKeys.Length) % CurrentKeys.Length;
            var row = CurrentKeys[newRow];
            // Ao atravessar uma tecla larga, preserve a coluna de origem até um movimento horizontal.
            int newCol = 0;
            int end = row[0].Columns;
            while (end <= _track) end += row[++newCol].Columns;

            if (dc != 0)
            {
                newCol = (newCol + dc + row.Length) % row.Length;
                _track = row[newCol].Columns / 2;
                for (int i = 0; i < newCol; i++) _track += row[i].Columns;
            }

            int previousRow = _row;
            int previousCol = _col;
            if (newRow == previousRow && newCol == previousCol)
                return;

            _row = newRow;
            _col = newCol;
            // Directional navigation only changes two keys. Repainting the entire
            // keyboard on every repeat caused avoidable WPF layout/render work.
            RefreshKeyVisual(previousRow, previousCol);
            RefreshKeyVisual(_row, _col);
        }

        public void ToggleShift() { _shifted = !_shifted; RefreshVisuals(); }

        public void ToggleAlphaSpecialLayer()
        {
            StopHold();
            SwitchLayer(_layer == VkbLayer.Alpha ? VkbLayer.Special : VkbLayer.Alpha);
        }

        private void SwitchLayer(VkbLayer layer)
        {
            _layer = layer;
            _shifted = false;
            _row = layer == VkbLayer.Alpha ? 1 : 0;
            _col = _track = 0;
            RefreshVisuals();
        }

        // ─────────────────────────────────────────────────────────────────────────
        // LÓGICA DE PROCESSAMENTO DO ACENTO (Dead Keys)
        // ─────────────────────────────────────────────────────────────────────────
        private static string? GetAccentedCharacter(string accent, string letter)
        {
            bool isUpper = char.IsUpper(letter[0]);
            letter = letter.ToLower();
            string result = letter;

            switch (accent)
            {
                case "´":
                    if (letter == "a") result = "á";
                    else if (letter == "e") result = "é";
                    else if (letter == "i") result = "í";
                    else if (letter == "o") result = "ó";
                    else if (letter == "u") result = "ú";
                    else if (letter == "c") result = "ç";
                    break;
                case "~":
                    if (letter == "a") result = "ã";
                    else if (letter == "o") result = "õ";
                    else if (letter == "n") result = "ñ";
                    break;
                case "^":
                    if (letter == "a") result = "â";
                    else if (letter == "e") result = "ê";
                    else if (letter == "i") result = "î";
                    else if (letter == "o") result = "ô";
                    else if (letter == "u") result = "û";
                    break;
                case "`":
                    if (letter == "a") result = "à";
                    else if (letter == "e") result = "è";
                    else if (letter == "i") result = "ì";
                    else if (letter == "o") result = "ò";
                    else if (letter == "u") result = "ù";
                    break;
                case "¨":
                    if (letter == "a") result = "ä";
                    else if (letter == "e") result = "ë";
                    else if (letter == "i") result = "ï";
                    else if (letter == "o") result = "ö";
                    else if (letter == "u") result = "ü";
                    else if (letter == "y") result = "ÿ";
                    break;
            }

            return (result != letter) ? (isUpper ? result.ToUpper() : result) : null;
        }

        private void FlushPendingAccent()
        {
            if (_pendingAccent != null)
            {
                OnKeyPressed?.Invoke(_pendingAccent);
                _pendingAccent = null;
                RefreshVisuals();
            }
        }

        public void PressCurrentKey()
        {
            var key = CurrentKeys[_row][_col].Value;

            switch (key)
            {
                case "SHIFT":
                    StopHold();
                    ToggleShift();
                    break;
                case "SYM":
                case "ABC":
                    ToggleAlphaSpecialLayer();
                    break;
                case "CANCEL":
                    StopHold();
                    _pendingAccent = null;
                    OnCloseRequested?.Invoke();
                    break;
                case "BKSP":
                    if (_pendingAccent != null)
                    {
                        // Se tinha um acento pendente, apenas cancela o acento.
                        _pendingAccent = null;
                        RefreshVisuals();
                    }
                    else
                    {
                        OnKeyPressed?.Invoke("BKSP");
                    }
                    break;
                case "ENTER":
                    FlushPendingAccent();
                    OnKeyPressed?.Invoke("ENTER");
                    break;
                case "SPACE":
                    if (_pendingAccent != null)
                    {
                        // Se apertar espaço depois do acento, digita o acento sozinho
                        OnKeyPressed?.Invoke(_pendingAccent);
                        _pendingAccent = null;
                        RefreshVisuals();
                    }
                    else
                    {
                        OnKeyPressed?.Invoke(" ");
                    }
                    break;
                case "CURSOR_LEFT":
                    FlushPendingAccent();
                    OnKeyPressed?.Invoke("CURSOR_LEFT");
                    break;
                case "CURSOR_RIGHT":
                    FlushPendingAccent();
                    OnKeyPressed?.Invoke("CURSOR_RIGHT");
                    break;

                // Se for um acento (Agudo, Til, Circunflexo, Crase, Trema)
                case "´":
                case "~":
                case "^":
                case "`":
                case "¨":
                    if (_pendingAccent == key)
                    {
                        // Apertou o mesmo acento 2x, digita o acento na tela.
                        OnKeyPressed?.Invoke(key);
                        _pendingAccent = null;
                    }
                    else
                    {
                        // Entra em modo de espera aguardando a vogal.
                        _pendingAccent = key;
                    }
                    RefreshVisuals();
                    break;

                default:
                    string toSend = key;

                    // Tratamento de maiúsculas e minúsculas
                    if (_layer == VkbLayer.Alpha && key.Length == 1 && char.IsLetter(key[0]))
                        toSend = _shifted ? key.ToUpper() : key.ToLower();

                    // Se temos um acento aguardando
                    if (_pendingAccent != null)
                    {
                        if (toSend.Length == 1 && char.IsLetter(toSend[0]))
                        {
                            string? accented = GetAccentedCharacter(_pendingAccent, toSend);
                            if (accented != null)
                            {
                                // Combinação funcionou (ex: ´ + A = Á)
                                OnKeyPressed?.Invoke(accented);
                            }
                            else
                            {
                                // Combinação inválida (ex: ´ + Z), digita os dois separados.
                                OnKeyPressed?.Invoke(_pendingAccent);
                                OnKeyPressed?.Invoke(toSend);
                            }
                        }
                        else
                        {
                            // Apertou um símbolo junto com o acento.
                            OnKeyPressed?.Invoke(_pendingAccent);
                            OnKeyPressed?.Invoke(toSend);
                        }

                        _pendingAccent = null; // Reseta após o uso
                        RefreshVisuals();
                    }
                    else
                    {
                        // Teclagem normal
                        OnKeyPressed?.Invoke(toSend);
                    }
                    break;
            }
        }

        // Grade de referência em 720p. A janela escala o conjunto, inclusive ícones e foco.
        private const double KeyboardWidth = 674;
        private const double KeyboardHeight = 320;
        private static SolidColorBrush Ink(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static readonly Brush Surface = Ink(16, 17, 26);
        private static readonly Brush Edge = Ink(59, 62, 80);
        private static readonly Brush Letter = Ink(243, 243, 250);
        private static readonly Brush Hint = Ink(187, 192, 208);
        private static readonly Brush ActionSurface = Ink(34, 36, 48);
        private static readonly Brush EnterSurface = Ink(52, 55, 74);
        private static readonly Brush FocusSurface = Ink(44, 48, 67);
        private static readonly Brush FocusRing = Ink(240, 239, 255);
        private static readonly Brush Accent = Ink(186, 179, 242);

        private sealed class KeyVisual : Grid
        {
            private readonly TextBlock? _label;
            private readonly System.Windows.Shapes.Path? _icon;
            private readonly Border _outline = new()
            {
                BorderThickness = new Thickness(2), BorderBrush = FocusRing,
                Margin = new Thickness(1), Visibility = Visibility.Hidden
            };
            private readonly Border _indicator = new()
            {
                Height = 4, Background = Accent, VerticalAlignment = VerticalAlignment.Bottom,
                Visibility = Visibility.Hidden
            };

            public KeyVisual(VkbKey key)
            {
                string? path = key.Value switch
                {
                    "SHIFT" => "M12 3 L2 14 H8 V21 H16 V14 H22 Z",
                    "BKSP" => "M8 5 H22 V19 H8 L2 12 Z M11 9 L17 15 M17 9 L11 15",
                    "SPACE" => "M2 10 V16 H22 V10",
                    "CURSOR_LEFT" => "M15 6 L9 12 L15 18",
                    "CURSOR_RIGHT" => "M9 6 L15 12 L9 18",
                    _ => null
                };
                if (key.IsAction) Margin = new Thickness(1);
                if (path != null)
                {
                    var canvas = new Canvas { Width = 24, Height = 24 };
                    _icon = new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse(path), Stroke = Letter, StrokeThickness = 2,
                        StrokeLineJoin = PenLineJoin.Round
                    };
                    canvas.Children.Add(_icon);
                    Children.Add(canvas);
                }
                else
                {
                    _label = new TextBlock
                    {
                        FontSize = key.IsAction ? 16 : 24.5,
                        HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Children.Add(_label);
                }
                if (key.ControllerIcon != null)
                {
                    Children.Add(new TextBlock
                    {
                        Text = key.ControllerIcon, Foreground = Hint, FontSize = 12,
                        FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 6, 0),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        VerticalAlignment = VerticalAlignment.Top
                    });
                }
                Children.Add(_indicator);
                Children.Add(_outline);
            }

            public void Update(VkbKey key, bool focused, bool shifted, bool pending)
            {
                string label = !key.IsAction && shifted ? key.Display.ToUpper() : key.Display;
                AutomationProperties.SetName(this, label);
                Background = focused ? FocusSurface : key.Value == "ENTER" ? EnterSurface
                    : key.IsAction ? ActionSurface : Brushes.Transparent;
                _outline.Visibility = focused ? Visibility.Visible : Visibility.Hidden;
                bool shiftOn = shifted && key.Value == "SHIFT";
                _indicator.Visibility = pending || shiftOn ? Visibility.Visible : Visibility.Hidden;
                if (_icon != null) _icon.Fill = shiftOn ? Letter : null;
                if (_label != null)
                {
                    _label.Text = label;
                    _label.Foreground = focused ? Brushes.White : Letter;
                    _label.FontWeight = focused ? FontWeights.Bold :
                        key.IsAction && key.Value != ".com" ? FontWeights.SemiBold : FontWeights.Normal;
                }
            }
        }

        private void BuildUI()
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < 12; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            var keys = CurrentKeys;
            _uiKeys = new KeyVisual[keys.Length][];
            for (int r = 0; r < keys.Length; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(keys[r][0].IsAction ? 49 : 54) });
                _uiKeys[r] = new KeyVisual[keys[r].Length];
                int column = 0;
                for (int c = 0; c < keys[r].Length; c++)
                {
                    var key = keys[r][c];
                    var visual = new KeyVisual(key);
                    Grid.SetRow(visual, r);
                    Grid.SetColumn(visual, column);
                    Grid.SetColumnSpan(visual, key.Columns);
                    column += key.Columns;
                    _uiKeys[r][c] = visual;
                    grid.Children.Add(visual);
                }
            }
            Content = new Viewbox
            {
                Child = new Border
                {
                    Width = KeyboardWidth, Height = KeyboardHeight, BorderThickness = new Thickness(1),
                    BorderBrush = Edge, Background = Surface, Child = grid
                }
            };
            RefreshVisuals();
        }

        private void RefreshKeyVisual(int r, int c)
        {
            var key = CurrentKeys[r][c];
            _uiKeys[r][c].Update(key, r == _row && c == _col, _shifted, key.Value == _pendingAccent);
        }

        private void RefreshVisuals()
        {
            var keys = CurrentKeys;
            for (int r = 0; r < keys.Length; r++)
            {
                for (int c = 0; c < keys[r].Length; c++)
                    RefreshKeyVisual(r, c);
            }
        }
    }
}
