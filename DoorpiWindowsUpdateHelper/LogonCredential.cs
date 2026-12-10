using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace DoorpiWindowsUpdateHelper;

internal static class LogonCredential
{
    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString { public ushort Length, MaximumLength; public IntPtr Buffer; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Attributes { public uint Length; public IntPtr Root, Name; public uint Flags; public IntPtr Descriptor, Quality; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Prompt { public int Size; public IntPtr Parent; public string Message, Caption; public IntPtr Banner; }
    [DllImport("credui.dll", CharSet = CharSet.Unicode)]
    private static extern int CredUIPromptForCredentialsW(ref Prompt info, string target, IntPtr reserved, int error,
        StringBuilder user, int userSize, IntPtr password, int passwordSize, ref int save, int flags);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool LogonUserW(string user, string domain, IntPtr password, int type, int provider, out SafeAccessTokenHandle token);
    [DllImport("advapi32.dll")] private static extern int LsaOpenPolicy(IntPtr system, ref Attributes attrs, int access, out IntPtr policy);
    [DllImport("advapi32.dll")] private static extern int LsaCreateSecret(IntPtr policy, ref UnicodeString name, int access, out IntPtr secret);
    [DllImport("advapi32.dll")] private static extern int LsaOpenSecret(IntPtr policy, ref UnicodeString name, int access, out IntPtr secret);
    [DllImport("advapi32.dll")] private static extern int LsaSetSecret(IntPtr secret, ref UnicodeString value, IntPtr previous);
    [DllImport("advapi32.dll")] private static extern int LsaDelete(IntPtr handle);
    [DllImport("advapi32.dll")] private static extern int LsaClose(IntPtr handle);
    [DllImport("advapi32.dll")] private static extern int LsaNtStatusToWinError(int status);

    private static void Check(int status)
    {
        if (status != 0) throw new Win32Exception(LsaNtStatusToWinError(status));
    }

    internal static void Remove() => WithPolicy((IntPtr policy, ref UnicodeString name) =>
    {
        int status = LsaOpenSecret(policy, ref name, 0x10000, out var secret);
        if (LsaNtStatusToWinError(status) == 2) return;
        Check(status);
        status = LsaDelete(secret);
        if (status != 0) { LsaClose(secret); Check(status); }
    });

    private delegate void PolicyAction(IntPtr policy, ref UnicodeString name);
    private static void WithPolicy(PolicyAction action)
    {
        var attrs = new Attributes { Length = (uint)Marshal.SizeOf<Attributes>() };
        Check(LsaOpenPolicy(IntPtr.Zero, ref attrs, 0x24, out var policy));
        const string key = "DefaultPassword";
        var name = new UnicodeString { Length = (ushort)(2*key.Length), MaximumLength = (ushort)(2*key.Length+2),
            Buffer = Marshal.StringToHGlobalUni(key) };
        try { action(policy, ref name); }
        finally { Marshal.FreeHGlobal(name.Buffer); LsaClose(policy); }
    }

    internal static void Create(string domain, string user, SecurityIdentifier owner, Action saveBaseline, Action clearBaseline)
    {
        // The password stays in native memory. Neither the web UI nor IPC receives it.
        var buffer = Marshal.AllocHGlobal(1024);
        var zeros = new byte[1024];
        Marshal.Copy(zeros, 0, buffer, zeros.Length);
        try
        {
            var info = new Prompt { Size = Marshal.SizeOf<Prompt>(), Caption = "Doorpi",
                Message = $"Entrada automática de {domain}\\{user}. Informe a senha da conta Windows (não o PIN). No controle, pressione Y para abrir o teclado Doorpi." };
            var account = new StringBuilder(domain + "\\" + user, 514);
            int save = 0;
            int result = CredUIPromptForCredentialsW(ref info, "Doorpi", IntPtr.Zero, 0, account, account.Capacity,
                buffer, 512, ref save, 0x40000 | 0x100000 | 0x80 | 2);
            if (result != 0) throw new Win32Exception(result);
            if (!LogonUserW(user, domain, buffer, 2, 0, out var token)) throw new Win32Exception(Marshal.GetLastWin32Error());
            using (token)
            using (var identity = new WindowsIdentity(token.DangerousGetHandle()))
                if (identity.User is not { } authenticated || !owner.Equals(authenticated)) throw new Win32Exception(1332);
            int size = 0;
            while (size < 1024 && Marshal.ReadInt16(buffer,size) != 0) size+=2;
            WithPolicy((IntPtr policy, ref UnicodeString name) =>
            {
                // Create-only: an existing LSA credential belongs to Windows or another tool.
                int status = LsaOpenSecret(policy, ref name, 1, out var existing);
                if (status == 0) { LsaClose(existing); throw new Win32Exception(183); }
                if (LsaNtStatusToWinError(status) != 2) Check(status);
                saveBaseline();
                status = LsaCreateSecret(policy, ref name, 0x10001, out var secret);
                if (status != 0)
                {
                    clearBaseline();
                    if (status == unchecked((int)0xC0000035)) throw new Win32Exception(183);
                    Check(status);
                }
                try
                {
                    var value = new UnicodeString { Length=(ushort)size, MaximumLength=1024, Buffer=buffer };
                    Check(LsaSetSecret(secret, ref value, IntPtr.Zero));
                }
                catch
                {
                    if (LsaDelete(secret) == 0) { secret=IntPtr.Zero; clearBaseline(); }
                    throw;
                }
                finally { if (secret != IntPtr.Zero) LsaClose(secret); }
            });
        }
        finally { Marshal.Copy(zeros,0,buffer,zeros.Length); Marshal.FreeHGlobal(buffer); }
    }
}
