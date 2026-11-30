using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Doorpi;

// The first thread is resumed only after the executable belongs to the job.
// Descendants inherit membership; closing the last handle also stops them on a Doorpi crash.
internal sealed class SaveSessionJob : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Limits
    {
        public long ProcessTime, JobTime;
        public uint Flags;
        public UIntPtr Min, Max;
        public uint Active;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Extended
    {
        public Limits Basic;
        public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemory, JobMemory, PeakProcess, PeakJob;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Startup
    {
        public int Size;
        public IntPtr Reserved, Desktop, Title;
        public uint X,Y,XSize,YSize,XChars,YChars,Fill,Flags;
        public ushort Show, ReservedSize;
        public IntPtr ReservedData, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Info { public IntPtr Process, Thread; public int Pid, Tid; }
    [StructLayout(LayoutKind.Sequential)]
    private struct Accounting
    {
        public long User, Kernel, PeriodUser, PeriodKernel;
        public uint Faults, Processes, Active, Terminated;
    }
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)] private static extern SafeFileHandle CreateJobObject(IntPtr attr,string name);
    [DllImport("kernel32", SetLastError=true)] private static extern bool SetInformationJobObject(SafeFileHandle job,int type,ref Extended limits,int size);
    [DllImport("kernel32", SetLastError=true)] private static extern bool QueryInformationJobObject(SafeFileHandle job,int type,out Accounting info,int size,IntPtr length);
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)] private static extern bool CreateProcess(string exe,StringBuilder command,IntPtr p,IntPtr t,bool inherit,uint flags,IntPtr env,string cwd,ref Startup startup,out Info info);
    [DllImport("kernel32", SetLastError=true)] private static extern bool AssignProcessToJobObject(SafeFileHandle job,IntPtr process);
    [DllImport("kernel32", SetLastError=true)] private static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32")] private static extern bool TerminateProcess(IntPtr process,uint code);
    [DllImport("kernel32", SetLastError=true)] private static extern bool TerminateJobObject(SafeFileHandle job,uint code);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);
    private readonly SafeFileHandle handle;
    public SaveSessionJob(string key)
    {
        handle = CreateJobObject(IntPtr.Zero,@"Local\Doorpi-Saves-" + key);
        int error = Marshal.GetLastWin32Error();
        if (handle.IsInvalid) throw new Win32Exception(error);
        if (error == 183) { handle.Dispose(); throw new IOException("Outra sessão deste jogo ainda está encerrando."); }
        var limits = new Extended { Basic = new Limits { Flags = 0x2000 } };
        if (!SetInformationJobObject(handle,9,ref limits,Marshal.SizeOf<Extended>()))
        { var ex = new Win32Exception(); handle.Dispose(); throw ex; }
    }
    private readonly Dictionary<int,Process> observed = new();
    private bool stopping;
    public void Observe(int pid, Process? parent = null)
    {
        lock (observed)
        {
            if (stopping || handle.IsClosed || pid == Environment.ProcessId || observed.ContainsKey(pid)) return;
            Process? process = null;
            try
            {
                process = Process.GetProcessById(pid);
                _ = process.Handle; // Pin this process identity even after Windows recycles the PID.
                if (process.HasExited) return;
                if (parent != null && (process.StartTime < parent.StartTime ||
                    (parent.HasExited && process.StartTime > parent.ExitTime))) return;
                observed.Add(pid,process);
                process = null;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { }
            finally { process?.Dispose(); }
        }
    }
    public void ObserveChildren(Dictionary<int,int> parents)
    {
        lock (observed)
        {
            if (gameplayConfirmed || stopping || handle.IsClosed) return;
            int before;
            do
            {
                before = observed.Count;
                foreach (var (child, parentId) in parents)
                    if (observed.TryGetValue(parentId,out var parent)) Observe(child,parent);
            } while (before != observed.Count);
        }
    }
    private static readonly int desktopSession = System.Diagnostics.Process.GetCurrentProcess().SessionId;
    private bool gameplayConfirmed;
    private Process? gameplay;
    private HashSet<int>? startupBaseline;
    private Dictionary<int,int>? startupParents;
    public void ObserveLauncherWindow(int pid)
    {
        lock (observed)
        {
            if (!gameplayConfirmed && startupBaseline?.Contains(pid) == false) Observe(pid);
        }
    }
    public bool GameplayExited { get { lock (observed) return gameplay != null && gameplay.HasExited; } }
    public bool GameplayAlive
    {
        get { lock (observed) return gameplay != null && !gameplay.HasExited; }
    }
    public void ConfirmGameplay(int pid)
    {
        lock (observed)
        {
            if (gameplay?.Id == pid) return;
            Observe(pid);
            if (!observed.TryGetValue(pid,out var candidate)) return;
            try
            {
                string name = candidate.ProcessName;
                if (name.Contains("launcher",StringComparison.OrdinalIgnoreCase)) return;
                if (!gameplayConfirmed && startupParents != null && startupBaseline != null)
                {
                    var seen = new HashSet<int>();
                    var childStart = candidate.StartTime;
                    int parentId = pid;
                    while (startupParents.TryGetValue(parentId,out parentId) && seen.Add(parentId) &&
                        !startupBaseline.Contains(parentId) && parentId != Environment.ProcessId)
                    {
                        try
                        {
                            using var parent = Process.GetProcessById(parentId);
                            if (parent.SessionId != desktopSession || parent.StartTime > childStart) break;
                            childStart = parent.StartTime;
                            Observe(parentId);
                        }
                        catch (Exception ex) when (ex is Win32Exception or ArgumentException or InvalidOperationException) { break; }
                    }
                    ObserveChildren(startupParents);
                }
                gameplay = candidate;
                gameplayConfirmed = true;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { }
        }
    }
    public void ObserveStartup(HashSet<int> baseline, string executable, Dictionary<int,int> parents)
    {
        lock (observed)
        {
            if (gameplayConfirmed || stopping || handle.IsClosed) return;
            var directory = Path.IsPathFullyQualified(executable) ? Path.GetDirectoryName(executable) : null;
            startupBaseline = baseline;
            startupParents = parents;
            foreach (var pid in parents.Keys)
            {
                if (baseline.Contains(pid) || pid == Environment.ProcessId) continue;
                try
                {
                    using var candidate = Process.GetProcessById(pid);
                    var path = candidate.MainModule?.FileName;
                    if (path == null || candidate.SessionId != desktopSession) continue;
                    bool sameFolder = directory != null && directory.Equals(Path.GetDirectoryName(path),StringComparison.OrdinalIgnoreCase) &&
                        !directory.Equals(Path.GetPathRoot(path),StringComparison.OrdinalIgnoreCase) &&
                        !directory.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows),StringComparison.OrdinalIgnoreCase);
                    if (sameFolder) Observe(pid);
                }
                catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception or IOException) { }
            }
            ObserveChildren(parents);
        }
    }
    public string DescribeSession()
    {
        lock (observed)
            return "game=" + gameplay?.Id + " tracked=" +
                string.Join(",", observed.Values.Select(p => p.Id + (p.HasExited ? "(exited)" : "(alive)")));
    }
    public string RemainingProcesses()
    {
        lock (observed)
            return string.Join(", ", observed.Values.Where(p => !p.HasExited).Select(p => p.Id.ToString()));
    }
    public void RequestWindowClose()
    {
        lock (observed)
            foreach (var process in observed.Values)
                try { if (!process.HasExited) process.CloseMainWindow(); }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
    }
    public void Seal(bool terminate)
    {
        lock (observed)
        {
            stopping = !terminate;
            if (!terminate) return;
            foreach (var process in observed.Values)
                try { if (!process.HasExited) process.Kill(); }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception) { }
        }
    }
    public Process Start(string exe,string args)
    {
        var startup = new Startup { Size=Marshal.SizeOf<Startup>() };
        var command = new StringBuilder($"\"{exe}\" {args}");
        if (!CreateProcess(exe,command,IntPtr.Zero,IntPtr.Zero,false,4,IntPtr.Zero,Path.GetDirectoryName(exe)!,ref startup,out var info))
            throw new Win32Exception();
        try
        {
            if (!AssignProcessToJobObject(handle,info.Process)) throw new Win32Exception();
            var process = Process.GetProcessById(info.Pid);
            if (ResumeThread(info.Thread) == uint.MaxValue) throw new Win32Exception();
            return process;
        }
        catch { TerminateProcess(info.Process,1); throw; }
        finally { CloseHandle(info.Thread); CloseHandle(info.Process); }
    }
    public bool Empty
    {
        get
        {
            if (!QueryInformationJobObject(handle,1,out var info,Marshal.SizeOf<Accounting>(),IntPtr.Zero)) throw new Win32Exception();
            lock (observed) return info.Active == 0 && observed.Values.All(p => p.HasExited);
        }
    }
    public void Stop()
    {
        if (!Empty && !TerminateJobObject(handle,0)) throw new Win32Exception();
    }
    public void Dispose() { lock (observed) { handle.Dispose(); foreach (var p in observed.Values) p.Dispose(); observed.Clear(); } }
}
