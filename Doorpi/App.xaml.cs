using System;
using System.Linq;
using System.Diagnostics;
using System.Threading;
using System.Windows;
using System.IO;
using System.Threading.Tasks;

namespace Doorpi
{
    public partial class App : Application
    {
        private Mutex? _instance;
        protected override void OnStartup(StartupEventArgs e)
        {
            LocalTestMode.Configure();
            DoorpiBootDiagnostics.CleanupReleaseLogs();
            DoorpiBootDiagnostics.Log("app-onstartup");
            if (DoorpiBootDiagnostics.ShouldAbortCurrentSession(out string reason))
            {
                DoorpiBootDiagnostics.Log("app-abort", reason);
                Shutdown();
                return;
            }
            base.OnStartup(e);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _ = StartApplicationAsync(e.Args);
        }

        private async Task StartApplicationAsync(string[] args)
        {
            try { await StartApplicationCoreAsync(args); }
            catch (Exception ex)
            {
                DoorpiBootDiagnostics.Log("startup-orchestration-failed", ex.ToString());
                if (BootSessionClient.IsManaged && BootSessionClient.RequestRestart())
                {
                    Shutdown(1);
                    return; // The supervisor provides controller-accessible recovery.
                }
                try { if (BootConfiguration.IsConfigured) WindowsShellEnvironment.EnsureExplorerStarted(); } catch { }
                MessageBox.Show("O Doorpi não iniciou para preservar os dados.\n\n" + ex.Message,
                    "Doorpi — recuperação", MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
            }
        }

        private async Task StartApplicationCoreAsync(string[] args)
        {
            bool shellEntry = !LocalTestMode.Enabled && BootStartupSelection.IsShellEntry(args, BootConfiguration.IsConfigured, WindowsShellEnvironment.IsExplorerRunning());
            var selection = shellEntry
                ? BootStartupSelection.Read(args, Path.Combine(DoorpiPaths.DataFolder, BootStartupSelection.FileName))
                : new BootStartupSelection(BootStartupPath.Supervised, "ordinary");
            BootStartupTrace.Initialize(DoorpiPaths.LogsFolder, selection.Source is "argument" or "experiment" ||
                args.Any(arg => arg.Equals("--doorpi-boot-trace", StringComparison.OrdinalIgnoreCase)));
            DoorpiBootDiagnostics.Log("startup-route", $"shellEntry={shellEntry} path={selection.Path} source={selection.Source} issue={selection.Issue}");
            if (shellEntry) DoorpiBootDiagnostics.LogWelcomeScreenSettings();
            if (!await BootProcessHandoff.WaitAsync(args))
            {
                DoorpiBootDiagnostics.Log("startup-parent-handoff-failed");
                Shutdown(1);
                return;
            }
            bool bootstrap = shellEntry && (selection.Path is BootStartupPath.Supervised or BootStartupPath.Monitored);
            _instance = new Mutex(false, $@"Local\Doorpi.{(LocalTestMode.Enabled ? "LocalTest" : bootstrap ? "Supervisor" : "Main")}.{Process.GetCurrentProcess().SessionId}");
            bool acquired;
            try { acquired = _instance.WaitOne(0); }
            catch (AbandonedMutexException) { acquired = true; }
            if (!acquired) { _instance.Dispose(); _instance = null; Shutdown(); return; }
            if (shellEntry && selection.Path == BootStartupPath.Monitored)
            {
                DoorpiBootDiagnostics.Log("boot-monitor-start", "prelude=monitor storage=child");
                _ = RunShellBootstrapAsync(prepareInChild: true);
                return;
            }
            bool managedPreparation = BootSessionClient.IsManaged && args.Any(arg =>
                arg.Equals("--doorpi-prepare-session", StringComparison.OrdinalIgnoreCase));
            if ((shellEntry && selection.Path == BootStartupPath.Direct) || managedPreparation)
            {
                await RunCoordinatedShellStartupAsync(args);
                return;
            }
            if (bootstrap)
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown;
                _ = RunShellBootstrapAsync();
                return;
            }
            if (!await PrepareApplicationStateAsync()) return;
            try
            {
                CreateMainWindow();
            }
            catch (Exception ex)
            {
                DoorpiBootDiagnostics.Log("main-window-start-failed", ex.ToString());
                Shutdown(1);
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { BootStartupTrace.FlushAsync().Wait(TimeSpan.FromMilliseconds(500)); } catch { }
            if (_instance != null) { _instance.ReleaseMutex(); _instance.Dispose(); }
            base.OnExit(e);
        }

        private Doorpi.MainWindow CreateMainWindow(bool deferRuntime = false)
        {
            var window = new MainWindow(deferRuntime);
            MainWindow = window;
            if (LocalTestMode.Enabled) MainWindow.Title = "Doorpi — TESTE SQLITE ISOLADO";
            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();
            return window;
        }

        private async Task<bool> PrepareApplicationStateAsync(bool prepareShell = false)
        {
            if (await HandoffInterruptedUpdateAsync()) return false;
            // Import and integrity checks complete before any UI reports startup health.
            // The coordinated host can show its native prelude while this work runs.
            var storage = Task.Run(() =>
            {
                using (BootStartupTrace.Measure("application-storage"))
                    Doorpi.Storage.StateStorage.Initialize(DoorpiPaths.AppDataFolder);
            });
            if (prepareShell) await Task.WhenAll(storage, PrepareCompatibilityShellAsync());
            else await storage;
            return true;
        }

        private async Task<bool> HandoffInterruptedUpdateAsync()
        {
            var state = new Doorpi.UpdateCore.UpdateStateStore(
                Path.Combine(DoorpiPaths.AppDataFolder, "updates", "state.json")).Load();
            string signal = Environment.GetEnvironmentVariable("DOORPI_UPDATE_HEALTH_SIGNAL") ?? "";
            if (!Doorpi.UpdateCore.UpdateStartupPolicy.IsRecoveryRequired(state, signal)) return false;
            string folder = AppContext.BaseDirectory;
            string updater = Path.Combine(folder, "Updater", "Updater.exe");
            if (!System.IO.File.Exists(updater)) updater = Path.Combine(folder, "Updater.exe");
            if (!System.IO.File.Exists(updater))
                throw new InvalidDataException("Uma atualização foi interrompida. O atualizador compatível precisa restaurar os dados antes de iniciar.");
            // A headless monitor also owns the executable. Release it before the
            // updater restores files/data; otherwise it could relaunch this host.
            await BootSessionClient.DetachForUpdateAsync();
            var start = new ProcessStartInfo(updater)
            {
                WorkingDirectory = Path.GetDirectoryName(updater)!, UseShellExecute = false, CreateNoWindow = true
            };
            start.ArgumentList.Add("--mode"); start.ArgumentList.Add("update-doorpi");
            start.ArgumentList.Add("--parent-pid"); start.ArgumentList.Add(Environment.ProcessId.ToString());
            start.ArgumentList.Add("--install-folder"); start.ArgumentList.Add(folder);
            start.Environment.Remove("DOORPI_UPDATE_HEALTH_SIGNAL");
            Process.Start(start)?.Dispose();
            DoorpiBootDiagnostics.Log("storage-recovery-handoff", state?.OperationId ?? "");
            Shutdown();
            return true;
        }
    }
}
