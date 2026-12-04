using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Doorpi;

public partial class MainWindow
{
    private DispatcherTimer? _startupFocusTimer;
    private readonly Stopwatch _startupFocusTime = new();
    private bool _startupFocusOriginalTopmost;
    private IntPtr _startupLastForeground;

    private bool StartupExternalSessionActive => _gameSessionActive || _mediaExeModeActive ||
        _isStoreLauncherSession || _ytWebView != null || _webAppWindow != null ||
        _systemControllerActive || _dialogModeActive || _nativeTaskSwitcherActive != 0;

    [ComImport, Guid("602D4995-B13A-429B-A66E-1935E44F4317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ITaskbarList2
    {
        void HrInit();
        void AddTab(IntPtr hwnd);
        void DeleteTab(IntPtr hwnd);
        void ActivateTab(IntPtr hwnd);
        void SetActiveAlt(IntPtr hwnd);
        void MarkFullscreenWindow(IntPtr hwnd, [MarshalAs(UnmanagedType.Bool)] bool fullscreen);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    internal void ProtectImmersiveShellStartup()
    {
        BeginStartupFocusProtection();
        uint taskbarCreated = RegisterWindowMessage("TaskbarCreated");
        uint buttonCreated = RegisterWindowMessage("TaskbarButtonCreated");
        HwndSource.FromHwnd(_mainWindowHandle)?.AddHook(OnShellMessage);
        IntPtr OnShellMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != 0 && (message == taskbarCreated || message == buttonCreated))
                MarkImmersiveWindowFullscreen();
            return IntPtr.Zero;
        }
    }

    internal void MarkImmersiveWindowFullscreen()
    {
        if (_mainWindowHandle == IntPtr.Zero || WindowState != System.Windows.WindowState.Maximized) return;
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11D0-958A-006097C9A090"), true)!;
            shell = Activator.CreateInstance(type);
            var taskbar = (ITaskbarList2)shell!;
            taskbar.HrInit();
            taskbar.MarkFullscreenWindow(_mainWindowHandle, true);
            DoorpiBootDiagnostics.Log("boot-shell-fullscreen");
        }
        catch (COMException ex) { DoorpiBootDiagnostics.Log("boot-shell-fullscreen-pending", ex.ErrorCode.ToString("X")); }
        finally { if (shell != null) Marshal.ReleaseComObject(shell); }
    }

    private void BeginStartupFocusProtection()
    {
        if (_startupFocusTimer != null || (!BootSessionClient.IsPresentationManaged && !_useNativeBootIntro)) return;
        _startupFocusOriginalTopmost = Topmost;
        _startupFocusTime.Restart();
        _startupFocusTimer = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Background,
            (_, _) => MaintainStartupFocus(), Dispatcher);
        Closed += (_, _) => StopStartupFocusProtection("closed");
        DoorpiBootDiagnostics.Log("boot-focus-protection-start");
        MaintainStartupFocus();
    }

    private void MaintainStartupFocus()
    {
        if (StartupExternalSessionActive) { StopStartupFocusProtection("external-session"); return; }
        if (DoorpiBootDiagnostics.IsWorkstationLocked()) { _startupFocusTime.Stop(); return; }
        _startupFocusTime.Start();
        if (_startupFocusTime.Elapsed >= TimeSpan.FromSeconds(90)) { StopStartupFocusProtection("timeout"); return; }
        if (!IsVisible || _mainWindowHandle == IntPtr.Zero) return;
        if (!Topmost) Topmost = true;
        IntPtr foreground = GetForegroundWindow();
        if (foreground != _startupLastForeground)
        {
            _startupLastForeground = foreground;
            if (BootStartupTrace.Enabled)
            {
                GetWindowThreadProcessId(foreground, out uint pid);
                string name = "unknown";
                try { using var process = Process.GetProcessById((int)pid); name = process.ProcessName; } catch { }
                DoorpiBootDiagnostics.Log("boot-focus-observed", $"pid={pid} process={name} doorpi={foreground == _mainWindowHandle}");
            }
        }
        if (foreground == _mainWindowHandle) return;
        SetWindowPos(_mainWindowHandle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        bool foregroundAccepted = SetForegroundWindow(_mainWindowHandle);
        Activate();
        webView?.Focus();
        if (BootStartupTrace.Enabled) DoorpiBootDiagnostics.Log("boot-focus-reclaim", $"accepted={foregroundAccepted}");
    }

    private void StopStartupFocusProtection(string reason)
    {
        if (_startupFocusTimer == null) return;
        if (reason == "interactive" && !StartupExternalSessionActive) MaintainStartupFocus();
        if (_startupFocusTimer == null) return;
        _startupFocusTimer?.Stop();
        _startupFocusTimer = null;
        _startupFocusTime.Stop();
        if (!_startupFocusOriginalTopmost) ReleaseDoorpiTopmost();
        DoorpiBootDiagnostics.Log("boot-focus-protection-stop", "reason=" + reason);
    }
}
