using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Runtime;
using System.ComponentModel;

if (args.Length > 0 && args[0] == "child")
{
    var watch = Stopwatch.StartNew();
    var initial = GC.GetGCMemoryInfo();
    var chunks = new List<byte[]>();
    string outcome = "COMPLETED";
    int count = 0;
    try
    {
        for (int i = 0; i < 64; i++)
        {
            byte[] b = new byte[8 * 1024 * 1024];
            for (int j = 0; j < b.Length; j += 4096) b[j] = 1;
            chunks.Add(b);
            count++;
        }
    }
    catch (OutOfMemoryException) { outcome = "MANAGED_OOM"; }
    // Diagnostic only, allocation pressure may itself prevent the report.
    var final = GC.GetGCMemoryInfo();
    File.WriteAllText(args[1], JsonSerializer.Serialize(new {
        Runtime = Environment.Version.ToString(), ServerGC = GCSettings.IsServerGC,
        InitialAvailableBytes = initial.TotalAvailableMemoryBytes,
        FinalAvailableBytes = final.TotalAvailableMemoryBytes,
        ExplicitGcHex = Environment.GetEnvironmentVariable("DOTNET_GCHeapHardLimit"),
        AllocatedChunks = count, AllocatedPayloadBytes = (long)count * 8 * 1024 * 1024,
        Outcome = outcome, Gen0 = GC.CollectionCount(0), Gen1 = GC.CollectionCount(1),
        Gen2 = GC.CollectionCount(2), ElapsedMs = watch.ElapsedMilliseconds
    }));
    GC.KeepAlive(chunks);
    return outcome == "MANAGED_OOM" ? 42 : 0;
}

if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess) throw new PlatformNotSupportedException();
const ulong MiB = 1024 * 1024;
var evidence = Path.GetFullPath("p2-evidence");
Directory.CreateDirectory(evidence);
var runs = new List<object>();
bool complete = true;
foreach (var mode in new[] { "unlimited", "job-default", "job-explicit-320", "unlimited", "job-default", "job-explicit-320" })
{
    string file = Path.Combine(evidence, Guid.NewGuid().ToString("N") + ".json");
    IntPtr job = IntPtr.Zero;
    Native.ProcessInfo pi = default;
    bool started = false;
    bool assigned = false;
    bool exited = false;
    var timer = Stopwatch.StartNew();
    try
    {
        job = Native.CreateJobObject(IntPtr.Zero, null);
        Native.Check(job != IntPtr.Zero, "create job");
        var limit = new Native.ExtendedLimit();
        limit.Basic.LimitFlags = 0x2000; // KILL_ON_JOB_CLOSE
        if (mode != "unlimited")
        {
            limit.Basic.LimitFlags |= 0x200; // JOB_OBJECT_LIMIT_JOB_MEMORY
            limit.JobMemoryLimit = (UIntPtr)(512 * MiB);
        }
        Native.Check(Native.SetInformationJobObject(job, 9, ref limit, (uint)Marshal.SizeOf<Native.ExtendedLimit>()), "set job");
        // Environment is inherited at CreateProcess; explicitly remove overrides for default trials.
        foreach (var key in new[] { "DOTNET_GCHeapHardLimit", "COMPlus_GCHeapHardLimit",
            "DOTNET_GCHeapHardLimitPercent", "COMPlus_GCHeapHardLimitPercent",
            "DOTNET_GCHeapHardLimitSOH", "DOTNET_GCHeapHardLimitLOH", "DOTNET_GCHeapHardLimitPOH",
            "COMPlus_GCHeapHardLimitSOH", "COMPlus_GCHeapHardLimitLOH", "COMPlus_GCHeapHardLimitPOH",
            "DOTNET_GCHeapHardLimitSOHPercent", "DOTNET_GCHeapHardLimitLOHPercent", "DOTNET_GCHeapHardLimitPOHPercent",
            "COMPlus_GCHeapHardLimitSOHPercent", "COMPlus_GCHeapHardLimitLOHPercent", "COMPlus_GCHeapHardLimitPOHPercent" })
            Environment.SetEnvironmentVariable(key, null);
        if (mode == "job-explicit-320")
            Environment.SetEnvironmentVariable("DOTNET_GCHeapHardLimit", (320 * MiB).ToString("X"));
        var si = new Native.StartupInfo { cb = (uint)Marshal.SizeOf<Native.StartupInfo>() };
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing apphost");
        var cmd = new StringBuilder($"\"{exe}\" child \"{file}\"");
        Native.Check(Native.CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, null, ref si, out pi), "create suspended");
        started = true;
        Native.Check(Native.AssignProcessToJobObject(job, pi.Process), "assign before CLR");
        assigned = true;
        Native.Check(Native.ResumeThread(pi.Thread) != uint.MaxValue, "resume");
        Native.Check(Native.WaitForSingleObject(pi.Process, 60000) == 0, "wait for child");
        exited = true;
        Native.Check(Native.GetExitCodeProcess(pi.Process, out uint exitCode), "exit code");
        var memOk = Native.GetProcessMemoryInfo(pi.Process, out var mem, (uint)Marshal.SizeOf<Native.MemoryCounters>());
        int memError = memOk ? 0 : Marshal.GetLastWin32Error();
        var jobOk = Native.QueryInformationJobObject(job, 9, out var stats, (uint)Marshal.SizeOf<Native.ExtendedLimit>(), IntPtr.Zero);
        int jobError = jobOk ? 0 : Marshal.GetLastWin32Error();
        JsonElement? child = File.Exists(file) ? JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(file)) : null;
        bool coherent = child.HasValue && ((exitCode == 0 && child.Value.GetProperty("Outcome").GetString() == "COMPLETED") ||
            (exitCode == 42 && child.Value.GetProperty("Outcome").GetString() == "MANAGED_OOM"));
        bool observed = memOk && jobOk && mem.PeakWorkingSetSize.ToUInt64() > 0 && stats.PeakJobMemoryUsed.ToUInt64() > 0 && coherent;
        complete &= observed;
        runs.Add(new { Mode = mode, AssignedBeforeClr = assigned, ExitCode = exitCode, ElapsedMs = timer.ElapsedMilliseconds,
            ResidentOk = memOk, ResidentError = memError, ResidentPeakBytes = memOk ? (ulong?)mem.PeakWorkingSetSize.ToUInt64() : null,
            JobOk = jobOk, JobError = jobError, JobCommitPeakBytes = jobOk ? (ulong?)stats.PeakJobMemoryUsed.ToUInt64() : null,
            ProcessCommitPeakBytes = jobOk ? (ulong?)stats.PeakProcessMemoryUsed.ToUInt64() : null,
            Child = child, Outcome = observed ? "OBSERVED" : "INCONCLUSIVE" });
    }
    catch (Exception e)
    {
        complete = false;
        runs.Add(new { Mode = mode, AssignedBeforeClr = assigned, Outcome = "INCONCLUSIVE", Error = e.Message });
    }
    finally
    {
        if (started && !exited)
        {
            // Unassigned suspended process is not protected by the job.
            Native.TerminateProcess(pi.Process, 99);
            if (Native.WaitForSingleObject(pi.Process, 5000) != 0)
                throw new InvalidOperationException("Cleanup unconfirmed");
        }
        if (pi.Thread != IntPtr.Zero) Native.CloseHandle(pi.Thread);
        if (pi.Process != IntPtr.Zero) Native.CloseHandle(pi.Process);
        if (job != IntPtr.Zero) Native.CloseHandle(job);
    }
}
var result = JsonSerializer.Serialize(new {
    Experiment = "P2-SYNTHETIC", Sha = Environment.GetEnvironmentVariable("GITHUB_SHA"),
    OS = Environment.OSVersion.VersionString, Runtime = Environment.Version.ToString(),
    Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
    Scope = "Synthetic retained byte arrays; no R03 or real Worker; 320 MiB explicit candidate only",
    Outcome = complete ? "ALL_TRIALS_OBSERVED" : "INCONCLUSIVE", Trials = runs
}, new JsonSerializerOptions { WriteIndented = true });
File.WriteAllText(Path.Combine(evidence, "P2.json"), result);
Console.WriteLine(result);
return complete ? 0 : 1;

internal static class Native
{
    internal static void Check(bool ok, string operation)
    {
        if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), operation);
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    internal struct StartupInfo
    {
        public uint cb;
        public string? Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public ushort Show, Reserved2Size;
        public IntPtr Reserved2, StdIn, StdOut, StdErr;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessInfo { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
    [StructLayout(LayoutKind.Sequential)]
    internal struct BasicLimit
    {
        public long ProcessTime, JobTime;
        public uint LimitFlags;
        public UIntPtr MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct ExtendedLimit
    {
        public BasicLimit Basic;
        public ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct MemoryCounters
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, PeakPagedPool, PagedPool, PeakNonPagedPool, NonPagedPool,
            PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    internal static extern IntPtr CreateJobObject(IntPtr attributes, string? name);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimit info, uint size);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool QueryInformationJobObject(IntPtr job, int kind, out ExtendedLimit info, uint size, IntPtr returned);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    internal static extern bool CreateProcess(string app, StringBuilder command, IntPtr processAttributes, IntPtr threadAttributes,
        bool inherit, uint flags, IntPtr environment, string? currentDirectory, ref StartupInfo startup, out ProcessInfo process);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint ResumeThread(IntPtr thread);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool TerminateProcess(IntPtr process, uint exitCode);
    [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool CloseHandle(IntPtr handle);
    [DllImport("psapi.dll", SetLastError=true)] internal static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, uint size);
}
