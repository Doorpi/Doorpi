using System.ComponentModel;
using System.Diagnostics;
using System.Management;
using System.Text.Json;
using Doorpi.Storage;
using Microsoft.Win32;

namespace DoorpiWindowsUpdateHelper;

internal static class WelcomeScreen
{
    internal const string Embedded = "Client-EmbeddedLogon";
    internal const string Lockdown = "Client-DeviceLockdown";
    internal const string Presentation = @"SOFTWARE\Microsoft\Windows Embedded\EmbeddedLogon";
    internal const string Animation = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Authentication\LogonUI";
    internal const string Winlogon = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Winlogon";
    private sealed record Snapshot(bool EmbeddedEnabled, bool ParentEnabled, int? Hide, int? Animation,
        HashSet<string> Owners);

    internal static int Apply(bool hide, string owner)
    {
        using var mutex = new Mutex(false, @"Global\Doorpi.BootWelcome.Configuration");
        try { if (!mutex.WaitOne(TimeSpan.FromMinutes(3))) return 170; }
        catch (AbandonedMutexException) { /* Retry from the committed baseline. */ }
        try
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            return Configure(hide, owner, machine, new BootWelcomeJournal(BootWelcomeJournal.MachinePath),
                FeatureEnabled, ChangeFeature);
        }
        catch (Win32Exception ex) { return ex.NativeErrorCode; }
        finally { mutex.ReleaseMutex(); }
    }

    internal static int Configure(bool hide, string owner, RegistryKey machine, BootWelcomeJournal journal,
        Func<string, bool> enabled, Action<string, bool> change)
    {
        string? saved = journal.Read();
        var baseline = saved == null ? null : JsonSerializer.Deserialize<Snapshot>(saved)
            ?? throw new InvalidDataException("Missing welcome-screen snapshot.");
        if (!hide)
        {
            if (baseline == null || !baseline.Owners.Remove(owner)) return 0;
            if (baseline.Owners.Count > 0) journal.Save(JsonSerializer.Serialize(baseline));
            else Restore();
            return 0;
        }

        using var logon = machine.OpenSubKey(Winlogon);
        if (Convert.ToString(logon?.GetValue("ForceAutoLogon")) == "1") return 2;
        bool featureOn = enabled(Embedded);
        baseline ??= new Snapshot(featureOn, enabled(Lockdown), Read(Presentation, "HideAutoLogonUI"),
            Read(Animation, "AnimationDisabled"), new());
        baseline.Owners.Add(owner);
        journal.Save(JsonSerializer.Serialize(baseline));
        try
        {
            if (!featureOn) change(Embedded, true);
            Write(Presentation, "HideAutoLogonUI", 1);
            Write(Animation, "AnimationDisabled", 1);
            return 0;
        }
        catch
        {
            if (saved == null) Restore();
            else journal.Save(saved);
            throw;
        }

        void Restore()
        {
            // Keep the baseline committed until every step succeeds, so Off can be retried.
            if (!baseline!.EmbeddedEnabled && enabled(Embedded)) change(Embedded, false);
            if (!baseline.ParentEnabled && enabled(Lockdown)) change(Lockdown, false);
            Write(Presentation, "HideAutoLogonUI", baseline.Hide);
            Write(Animation, "AnimationDisabled", baseline.Animation);
            journal.Save(null);
        }
        int? Read(string path, string name)
        {
            using var key = machine.OpenSubKey(path);
            return key?.GetValue(name) switch {
                null => null, int value => value,
                _ => throw new InvalidDataException($"Unexpected registry type for {name}.")
            };
        }
        void Write(string path, string name, int? value)
        {
            if (value.HasValue)
            {
                using var key = machine.CreateSubKey(path);
                key.SetValue(name, value.Value, RegistryValueKind.DWord);
            }
            else
            {
                using var key = machine.OpenSubKey(path, writable: true);
                key?.DeleteValue(name, false);
            }
        }
    }

    private static bool FeatureEnabled(string feature)
    {
        using var query = new ManagementObjectSearcher(
            $"SELECT InstallState FROM Win32_OptionalFeature WHERE Name='{feature}'");
        using var results = query.Get();
        foreach (ManagementObject item in results)
        {
            using (item)
                return Convert.ToInt32(item["InstallState"]) switch {
                    1 => true, 2 => false, _ => throw new InvalidOperationException(feature)
                };
        }
        throw new InvalidOperationException(feature);
    }

    private static void ChangeFeature(string feature, bool enable)
    {
        string operation = enable ? "/Enable-Feature /All" : "/Disable-Feature";
        using var process = Process.Start(new ProcessStartInfo {
            FileName = Path.Combine(Environment.SystemDirectory, "dism.exe"),
            WorkingDirectory = Environment.SystemDirectory,
            Arguments = $"/Online {operation} /FeatureName:{feature} /NoRestart",
            UseShellExecute = false, CreateNoWindow = true
        }) ?? throw new InvalidOperationException("DISM unavailable.");
        process.WaitForExit();
        if (process.ExitCode is not (0 or 3010)) throw new Win32Exception(process.ExitCode);
    }
}
