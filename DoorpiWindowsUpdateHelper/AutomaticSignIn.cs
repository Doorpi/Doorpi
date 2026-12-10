using System.ComponentModel;
using System.Security.Principal;
using System.Text.Json;
using Doorpi.Storage;
using Microsoft.Win32;

namespace DoorpiWindowsUpdateHelper;

internal static class AutomaticSignIn
{
    private sealed record Saved(string Owner, string Account, string Domain, string? PreviousAccount,
        string? PreviousDomain, string? PreviousEnabled, bool Applied);
    internal static readonly string JournalPath = Path.Combine(Path.GetDirectoryName(BootWelcomeJournal.MachinePath)!, "boot-autologon.db");

    internal static int Configure(string owner, bool enable, string welcome)
    {
        using var mutex = new Mutex(false, @"Global\Doorpi.AutomaticSignIn.Configuration");
        try { if (!mutex.WaitOne(TimeSpan.FromSeconds(30))) return 170; }
        catch (AbandonedMutexException) { }
        try
        {
            using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var key = machine.OpenSubKey(WelcomeScreen.Winlogon, true) ?? throw new IOException();
            var journal = new BootWelcomeJournal(JournalPath);
            return Apply(key, journal, owner, enable, welcome, LogonCredential.Create, LogonCredential.Remove, WelcomeScreen.Apply);
        }
        catch (Win32Exception ex) { return ex.NativeErrorCode; }
        finally { mutex.ReleaseMutex(); }
    }

    internal static int Apply(RegistryKey key, BootWelcomeJournal journal, string owner, bool enable, string welcome,
        Action<string,string,SecurityIdentifier,Action,Action> createSecret, Action removeSecret, Func<bool,string,int> changeWelcome)
    {
        string? raw = journal.Read();
        var saved = raw == null ? null : JsonSerializer.Deserialize<Saved>(raw) ?? throw new InvalidDataException();
        string? Read(string name)
        {
            object? v = key.GetValue(name);
            if (v == null) return null;
            if (v is string text && key.GetValueKind(name) == RegistryValueKind.String) return text;
            throw new Win32Exception(13);
        }
        void Write(string name, string? value)
        {
            if (value == null) key.DeleteValue(name,false);
            else key.SetValue(name,value,RegistryValueKind.String);
        }
        void CheckOwner(Saved original)
        {
            if (original.Applied && (!string.Equals(Read("DefaultUserName"),original.Account,StringComparison.OrdinalIgnoreCase)
                || !string.Equals(Read("DefaultDomainName"),original.Domain,StringComparison.OrdinalIgnoreCase)))
                throw new Win32Exception(183);
        }
        void Restore(Saved original)
        {
            CheckOwner(original);
            Write("AutoAdminLogon",original.PreviousEnabled);
            // Keep interrupted restoration retryable after changing the account fields.
            journal.Save(JsonSerializer.Serialize(original with { Applied=false }));
            removeSecret();
            Write("DefaultUserName",original.PreviousAccount);
            Write("DefaultDomainName",original.PreviousDomain);
            journal.Save(null);
        }
        if (saved != null && saved.Owner == owner && !saved.Applied) { Restore(saved); saved=null; }
        bool created=false;
        try
        {
            if (saved?.Owner == owner) CheckOwner(saved);
            if (enable && saved != null && saved.Owner != owner) return 183;
            if (enable && saved == null)
            {
                var sid = new SecurityIdentifier(owner);
                string account = sid.Translate(typeof(NTAccount)).Value;
                var parts = account.Split('\\',2);
                if (parts.Length != 2) return 1332;
                if (Read("AutoAdminLogon") == "1")
                {
                    string user = Read("DefaultUserName") ?? "";
                    string domain = Read("DefaultDomainName") ?? Environment.MachineName;
                    if (!string.Equals(user,account,StringComparison.OrdinalIgnoreCase) &&
                        !(string.Equals(user,parts[1],StringComparison.OrdinalIgnoreCase) &&
                          string.Equals(domain,parts[0],StringComparison.OrdinalIgnoreCase))) return 183;
                }
                else
                {
                    if (Read("ForceAutoLogon") == "1" || key.GetValueNames().Any(n =>
                        n.Equals("DefaultPassword",StringComparison.OrdinalIgnoreCase) ||
                        n.Equals("AutoLogonCount",StringComparison.OrdinalIgnoreCase))) return 183;
                    saved = new Saved(owner,parts[1],parts[0],Read("DefaultUserName"),Read("DefaultDomainName"),Read("AutoAdminLogon"),false);
                    createSecret(parts[0],parts[1],sid,() => journal.Save(JsonSerializer.Serialize(saved)),() => journal.Save(null));
                    created=true;
                    Write("DefaultDomainName",parts[0]);
                    Write("DefaultUserName",parts[1]);
                    Write("AutoAdminLogon","1");
                    saved=saved with { Applied=true };
                    journal.Save(JsonSerializer.Serialize(saved));
                }
            }
            int result = welcome == "keep" ? 0 : changeWelcome(welcome == "hide",owner);
            if (result != 0) throw new Win32Exception(result);
            if (!enable && saved?.Owner == owner) Restore(saved);
            return 0;
        }
        catch { if (created) Restore(saved! with { Applied=false }); throw; }
    }
}
