using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text.Json;
using System.Security.Principal;
using Doorpi.Storage;
using System.Threading.Tasks;

namespace Doorpi;

internal static class BootWelcomeScreen
{
    private const string Presentation = @"SOFTWARE\Microsoft\Windows Embedded\EmbeddedLogon";

    internal static bool CanHideWelcome()
    {
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var logon = machine.OpenSubKey(BootConfiguration.KeyPath);
        using var presentation = machine.OpenSubKey(Presentation);
        bool hidden = presentation?.GetValue("HideAutoLogonUI") is 1;
        bool forced = Convert.ToString(logon?.GetValue("ForceAutoLogon")) == "1";
        DoorpiBootDiagnostics.Log("boot-welcome-probe", $"forced={forced} hideRequested={hidden}");
        if (forced) return false;

        using var query = new ManagementObjectSearcher(
            "SELECT InstallState FROM Win32_OptionalFeature WHERE Name='Client-EmbeddedLogon'");
        using var results = query.Get();
        foreach (ManagementObject feature in results)
        {
            using (feature)
            {
                int state = Convert.ToInt32(feature["InstallState"]);
                DoorpiBootDiagnostics.Log("boot-welcome-feature", $"installState={state}");
                return state is 1 or 2;
            }
        }
        DoorpiBootDiagnostics.Log("boot-welcome-feature", "not-enumerated");
        return false;
    }

    internal static (bool Owned, bool External, bool Hide, string Account, string? ConfiguredAccount) ReadOptions()
    {
        using var identity = WindowsIdentity.GetCurrent();
        string sid = identity.User!.Value;
        var folder = Path.GetDirectoryName(BootWelcomeJournal.MachinePath)!;
        string? raw = new BootWelcomeJournal(Path.Combine(folder,"boot-autologon.db")).Read();
        using var auto = raw == null ? null : JsonDocument.Parse(raw);
        bool owned = auto?.RootElement.GetProperty("Owner").GetString() == sid;
        string? snapshot = new BootWelcomeJournal(BootWelcomeJournal.MachinePath).Read();
        using var welcome = snapshot == null ? null : JsonDocument.Parse(snapshot);
        bool hide = false;
        if (welcome != null)
            foreach (var owner in welcome.RootElement.GetProperty("Owners").EnumerateArray())
                if (owner.GetString() == sid) hide = true;
        using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = machine.OpenSubKey(BootConfiguration.KeyPath);
        bool external = !owned && (raw != null || Convert.ToString(key?.GetValue("AutoAdminLogon")) == "1");
        string? configuredAccount = null;
        if (external)
        {
            string user = key?.GetValue("DefaultUserName") as string ?? "";
            string domain = key?.GetValue("DefaultDomainName") as string ?? Environment.MachineName;
            configuredAccount = user.Contains('\\') || user.Contains('@') ? user : domain + "\\" + user;
        }
        return (owned, external, hide, identity.Name, configuredAccount);
    }

    internal static async Task<int> ApplyAsync(bool automatic, string welcome, Action<int>? onStarted)
    {
        using var helper = await Task.Run(() => Process.Start(new ProcessStartInfo
        {
            FileName = Path.Combine(AppContext.BaseDirectory, "DoorpiWindowsUpdateHelper.exe"),
            Arguments = $"--configure-boot {WindowsIdentity.GetCurrent().User!.Value} {(automatic ? "on" : "off")} {welcome}",
            UseShellExecute = true,
            Verb = "runas"
        })) ?? throw new InvalidOperationException("O auxiliar administrativo não iniciou.");
        onStarted?.Invoke(helper.Id);
        await helper.WaitForExitAsync();
        return helper.ExitCode;
    }
}
