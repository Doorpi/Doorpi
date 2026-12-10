using Doorpi.Storage;
using DoorpiWindowsUpdateHelper;
using Microsoft.Win32;

internal static class WelcomeScreenChecks
{
    internal static void Run(string folder)
    {
        string path = @"Software\Doorpi.Boot.Tests\" + Guid.NewGuid().ToString("N");
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(path);
            using var logon = root.CreateSubKey(WelcomeScreen.Winlogon);
            using var animation = root.CreateSubKey(WelcomeScreen.Animation);
            var journal = new BootWelcomeJournal(Path.Combine(folder, "welcome.db"));
            var enabled = new HashSet<string>();
            void Change(string feature, bool on)
            {
                if (on) { enabled.Add(feature); enabled.Add(WelcomeScreen.Lockdown); }
                else enabled.Remove(feature);
            }
            int Set(bool on, string who) => WelcomeScreen.Configure(on, who, root, journal, enabled.Contains, Change);
            void Check(bool valid) { if (!valid) throw new InvalidOperationException("Welcome screen rollback failed."); }

            logon.SetValue("ForceAutoLogon", "1");
            Check(Set(true, "A") == 2 && journal.Read() == null);
            logon.DeleteValue("ForceAutoLogon");
            using var version = root.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            version.SetValue("EditionID", "Professional");
            animation.SetValue("AnimationDisabled", 0);
            Check(Set(true, "A") == 0 && Set(true, "A") == 0 && Set(true, "B") == 0);
            Check(logon.GetValue("AutoAdminLogon") == null);
            Check(animation.GetValue("AnimationDisabled") is 1 && enabled.Count == 2);
            Check(Set(false, "A") == 0 && animation.GetValue("AnimationDisabled") is 1);
            Check(Set(false, "B") == 0 && enabled.Count == 0 && journal.Read() == null);
            using var visual = root.OpenSubKey(WelcomeScreen.Presentation, true)!;
            Check(visual.GetValue("HideAutoLogonUI") == null && animation.GetValue("AnimationDisabled") is 0);
            visual.SetValue("HideAutoLogonUI", 1);
            animation.DeleteValue("AnimationDisabled");
            Change(WelcomeScreen.Embedded, true);
            Check(Set(true, "A") == 0 && Set(false, "A") == 0);
            Check(visual.GetValue("HideAutoLogonUI") is 1 && animation.GetValue("AnimationDisabled") == null && enabled.Count == 2);
            Console.WriteLine("PASS reversible welcome settings, repeated activation, multiple owners and previous test baseline");
            var autoJournal = new BootWelcomeJournal(Path.Combine(folder, "autologon.db"));
            using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
            string sid = identity.User!.Value;
            bool secret = false;
            int Apply(bool on, int welcomeResult = 0) => AutomaticSignIn.Apply(logon,autoJournal,sid,on,"hide",
                (_,_,_,backup,_) => { Check(!secret); backup(); secret=true; }, () => secret=false, (_,_) => welcomeResult);
            logon.SetValue("DefaultUserName","original");
            try
            {
                AutomaticSignIn.Apply(logon,autoJournal,sid,true,"hide", (_,_,_,_,_) =>
                    throw new System.ComponentModel.Win32Exception(1223), () => throw new Exception("Unexpected cleanup"),
                    (_,_) => throw new Exception("Unexpected welcome change"));
                throw new Exception("Expected cancellation.");
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
            Check(autoJournal.Read() == null && logon.GetValue("AutoAdminLogon") == null);
            Check(Apply(true) == 0 && secret && logon.GetValue("AutoAdminLogon") is "1");
            Check(Apply(true) == 0 && Apply(false) == 0 && !secret && autoJournal.Read() == null);
            Check(logon.GetValue("DefaultUserName") is "original" && logon.GetValue("AutoAdminLogon") == null);
            try { Apply(true,5); throw new Exception("Expected a welcome configuration error."); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 5) { }
            Check(!secret && autoJournal.Read() == null && logon.GetValue("DefaultUserName") is "original");
            logon.SetValue("AutoAdminLogon","1");
            Check(Apply(true) == 183 && Apply(false) == 0 && logon.GetValue("AutoAdminLogon") is "1" && !secret);
            Console.WriteLine("PASS automatic sign-in activation, rollback, conflict and external setting preservation");
        }
        finally { Registry.CurrentUser.DeleteSubKeyTree(path, false); }
    }
}
