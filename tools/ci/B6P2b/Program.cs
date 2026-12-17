using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

const ulong MiB = 1024 * 1024;
const int Chunk = 8 * 1024 * 1024;
const int MaxChunks = 80; // bounded 640 MiB payload; one child at a time
const int DenialExit = 42;
if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
    throw new PlatformNotSupportedException();

if (args.Length == 2 && args[0] == "child")
{
    var pointers = new IntPtr[MaxChunks];
    long initialGc = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    int start0 = GC.CollectionCount(0), start1 = GC.CollectionCount(1), start2 = GC.CollectionCount(2);
    int count = 0, error = 0;
    bool denied = false, freed = true;
    var timer = Stopwatch.StartNew();
    // Struct-only observations, preallocated storage. Sample immediately before
    // and after VirtualAlloc, then after page touches, before freeing anything.
    var before = new Native.Sample[MaxChunks];
    var after = new Native.Sample[MaxChunks];
    var touched = new Native.Sample[MaxChunks];
    Native.Sample initial = Native.ReadSample();
    Native.Sample terminal = default;
    Native.Sample released = default;
    int attempts = 0;
    try
    {
        for (int i = 0; i < pointers.Length; i++)
        {
            before[i] = Native.ReadSample();
            IntPtr ptr = Native.VirtualAlloc(IntPtr.Zero, (UIntPtr)Chunk, 0x3000, 0x04);
            int allocationError = ptr == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
            after[i] = Native.ReadSample();
            attempts++;
            if (ptr == IntPtr.Zero)
            {
                error = allocationError;
                denied = true;
                break;
            }
            pointers[count++] = ptr;
            for (int offset = 0; offset < Chunk; offset += 4096)
                Marshal.WriteByte(ptr, offset, 1);
            touched[i] = Native.ReadSample();
        }
        terminal = Native.ReadSample();
    }
    finally
    {
        for (int i = count - 1; i >= 0; i--)
            freed &= Native.VirtualFree(pointers[i], UIntPtr.Zero, 0x8000);
    }
    released = Native.ReadSample();
    long finalGc = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    var lastAttemptBefore = attempts > 0 ? before[attempts - 1] : default;
    var lastAttemptAfter = attempts > 0 ? after[attempts - 1] : default;
    var lastSuccessful = count > 0 ? touched[count - 1] : default;
    bool samplesOk = initial.Valid && terminal.Valid && released.Valid;
    for (int i = 0; i < attempts; i++)
        samplesOk &= before[i].Valid && after[i].Valid && (i >= count || touched[i].Valid);
    File.WriteAllText(args[1], JsonSerializer.Serialize(new {
        Api = "VirtualAlloc MEM_RESERVE|MEM_COMMIT PAGE_READWRITE",
        Runtime = Environment.Version.ToString(), ServerGC = GCSettings.IsServerGC,
        InitialAvailableBytes = initialGc, FinalAvailableBytes = finalGc,
        ChunkBytes = Chunk, MaxChunks, SuccessfulChunks = count,
        SuccessfulPayloadBytes = (long)count * Chunk,
        Denied = denied, Win32Error = error, AllAllocationsFreed = freed,
        SamplesOk = samplesOk, Attempts = attempts, Initial = initial,
        LastSuccessful = lastSuccessful, LastAttemptBefore = lastAttemptBefore,
        LastAttemptAfter = lastAttemptAfter, BeforeFree = terminal, AfterFree = released,
        BeforeAttempts = before.Take(attempts), AfterAttempts = after.Take(attempts),
        AfterPageTouches = touched.Take(count),
        Gen0 = GC.CollectionCount(0) - start0, Gen1 = GC.CollectionCount(1) - start1,
        Gen2 = GC.CollectionCount(2) - start2, ElapsedMs = timer.ElapsedMilliseconds
    }));
    return !freed ? 43 : denied ? DenialExit : 0;
}

if (args.Length != 1) throw new ArgumentException("evidence directory required");
string output = Path.GetFullPath(args[0]);
Directory.CreateDirectory(output);
string temp = Path.Combine(Path.GetTempPath(), "mpc-p2b-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var trials = new List<object>();
bool all = true, denialAll = true, sampleAll = true;
try
{
    foreach (int iteration in new[] { 1, 2 })
    foreach (bool capped in new[] { false, true })
    {
        string mode = capped ? "job-512-default-gc" : "unlimited-control";
        string result = Path.Combine(temp, iteration + "-" + mode + ".json");
        IntPtr job = IntPtr.Zero;
        Native.ProcessInfo pi = default;
        bool started = false, assigned = false, exited = false;
        var timer = Stopwatch.StartNew();
        try
        {
            job = Native.CreateJobObject(IntPtr.Zero, null);
            Native.Check(job != IntPtr.Zero, "create job");
            var limit = new Native.ExtendedLimit();
            limit.Basic.LimitFlags = 0x2000;
            if (capped) { limit.Basic.LimitFlags |= 0x200; limit.JobMemoryLimit = (UIntPtr)(512 * MiB); }
            Native.Check(Native.SetInformationJobObject(job, 9, ref limit, (uint)Marshal.SizeOf<Native.ExtendedLimit>()), "set job");
            foreach (DictionaryEntry pair in Environment.GetEnvironmentVariables())
            {
                string key = (string)pair.Key;
                if (key.StartsWith("DOTNET_GC", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("COMPlus_GC", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("DOTNET_STARTUP_HOOKS", StringComparison.OrdinalIgnoreCase))
                    Environment.SetEnvironmentVariable(key, null);
            }
            var si = new Native.StartupInfo { cb = (uint)Marshal.SizeOf<Native.StartupInfo>() };
            string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Missing apphost");
            var cmd = new StringBuilder($"\"{exe}\" child \"{result}\"");
            Native.Check(Native.CreateProcess(exe, cmd, IntPtr.Zero, IntPtr.Zero, false, 4, IntPtr.Zero, temp, ref si, out pi), "create suspended");
            started = true;
            Native.Check(Native.AssignProcessToJobObject(job, pi.Process), "assign before CLR");
            assigned = true;
            Native.Check(Native.ResumeThread(pi.Thread) != uint.MaxValue, "resume");
            Native.Check(Native.WaitForSingleObject(pi.Process, 90000) == 0, "wait child");
            exited = true;
            timer.Stop();
            Native.Check(Native.GetExitCodeProcess(pi.Process, out uint exitCode), "exit code");
            bool memOk = Native.GetProcessMemoryInfo(pi.Process, out var mem, (uint)Marshal.SizeOf<Native.MemoryCounters>());
            int memError = memOk ? 0 : Marshal.GetLastWin32Error();
            bool jobOk = Native.QueryInformationJobObject(job, 9, out var stats, (uint)Marshal.SizeOf<Native.ExtendedLimit>(), IntPtr.Zero);
            int jobError = jobOk ? 0 : Marshal.GetLastWin32Error();
            JsonElement? child = File.Exists(result) ? JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(result)) : null;
            bool limitOk = jobOk && ((stats.Basic.LimitFlags & 0x200) != 0) == capped &&
                (stats.Basic.LimitFlags & 0x2000) != 0 && (!capped || stats.JobMemoryLimit.ToUInt64() == 512 * MiB);
            ulong peak = jobOk ? stats.PeakJobMemoryUsed.ToUInt64() : 0;
            bool observed = memOk && mem.PeakWorkingSetSize.ToUInt64() > 0 && jobOk && peak > 0 && limitOk;
            bool expected = false, denialExpected = false, samplesOk = false;
            if (child is JsonElement c)
            {
                int count = c.GetProperty("SuccessfulChunks").GetInt32();
                int error = c.GetProperty("Win32Error").GetInt32();
                bool denied = c.GetProperty("Denied").GetBoolean();
                bool freed = c.GetProperty("AllAllocationsFreed").GetBoolean();
                bool coherent = c.GetProperty("SuccessfulPayloadBytes").GetInt64() == (long)count * Chunk &&
                    c.GetProperty("InitialAvailableBytes").GetInt64() > 0 && freed;
                // A nearby peak supports the controlled denial; it is not itself the oracle.
                // Leave a two-chunk observation tolerance, not a new product threshold.
                bool nearCap = peak >= 512 * MiB - 2 * (ulong)Chunk && peak <= 512 * MiB;
                samplesOk = c.GetProperty("SamplesOk").GetBoolean();
                denialExpected = coherent && (capped ?
                    exitCode == DenialExit && denied && (error == 8 || error == 14 || error == 1455 || error == 1816) &&
                    count > 0 && count < MaxChunks &&
                    c.GetProperty("InitialAvailableBytes").GetInt64() == 384L * 1024 * 1024 :
                    exitCode == 0 && !denied && error == 0 && count == MaxChunks);
                // Original strict oracle remains intact; never accept a peak above cap.
                expected = coherent && (capped ?
                    exitCode == DenialExit && denied && (error == 8 || error == 14 || error == 1455 || error == 1816) &&
                    count > 0 && count < MaxChunks && nearCap &&
                    c.GetProperty("InitialAvailableBytes").GetInt64() == 384L * 1024 * 1024 :
                    exitCode == 0 && !denied && error == 0 && count == MaxChunks && peak >= MaxChunks * (ulong)Chunk);
            }
            all &= observed && expected && samplesOk;
            denialAll &= observed && denialExpected;
            sampleAll &= samplesOk;
            trials.Add(new { Iteration = iteration, Mode = mode, AssignedBeforeClr = assigned,
                ExitCode = unchecked((int)exitCode), ElapsedMs = timer.ElapsedMilliseconds,
                ResidentOk = memOk, ResidentError = memError,
                ResidentPeakBytes = memOk ? (ulong?)mem.PeakWorkingSetSize.ToUInt64() : null,
                JobOk = jobOk, JobError = jobError, JobLimitReadback = limitOk,
                JobCommitPeakBytes = jobOk ? (ulong?)peak : null,
                ProcessCommitPeakBytes = jobOk ? (ulong?)stats.PeakProcessMemoryUsed.ToUInt64() : null,
                Child = child, DenialOrControlObserved = denialExpected, SamplesComplete = samplesOk,
                StrictPeakCriterion = expected, ObservationComplete = observed });
        }
        catch (Exception e)
        {
            all = false; denialAll = false; sampleAll = false;
            trials.Add(new { Iteration = iteration, Mode = mode, AssignedBeforeClr = assigned,
                ObservationComplete = false, ErrorType = e.GetType().Name, Error = e.Message });
        }
        finally
        {
            if (started && !exited)
            {
                Native.TerminateProcess(pi.Process, 99);
                if (Native.WaitForSingleObject(pi.Process, 5000) != 0)
                    throw new InvalidOperationException("Cleanup unconfirmed");
            }
            if (pi.Thread != IntPtr.Zero) Native.CloseHandle(pi.Thread);
            if (pi.Process != IntPtr.Zero) Native.CloseHandle(pi.Process);
            if (job != IntPtr.Zero) Native.CloseHandle(job);
        }
    }
    string report = JsonSerializer.Serialize(new {
        Experiment = "P2B-NATIVE-DENIAL", Sha = Environment.GetEnvironmentVariable("GITHUB_SHA"),
        Base = "f7f6432c55fbac1ca933c470bcf2915c37d65c47", Runtime = Environment.Version.ToString(), OS = Environment.OSVersion.VersionString,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        Scope = "Synthetic VirtualAlloc native denial only. No product or real Worker acceptance. Suspended launch is experimental, not P3-R atomic launch.",
        DenialControlsPassed = denialAll, PhaseSamplesComplete = sampleAll, StrictPeakCriterionPassed = all,
        Outcome = all ? "CONTROLLED_NATIVE_DENIAL_OBSERVED" : "INCONCLUSIVE", Trials = trials
    }, new JsonSerializerOptions { WriteIndented = true });
    File.WriteAllText(Path.Combine(output, "P2b.json"), report);
    Console.WriteLine(report);
    return all ? 0 : 1;
}
finally { Directory.Delete(temp, true); }

internal static class Native
{
    // Null job handle queries the calling process's associated job.
    // Parent retains its own job handle; child snapshots are compared to that
    // independent readback rather than assumed to refer to the same job.
    internal readonly record struct Sample(bool Valid, int ProcessError, int JobError,
        ulong PrivateBytes, ulong WorkingSetBytes, ulong PeakWorkingSetBytes,
        ulong PeakPagefileBytes, ulong JobPeakBytes, ulong JobLimitBytes, uint JobFlags);
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    internal static Sample ReadSample()
    {
        bool p = GetProcessMemoryInfo(GetCurrentProcess(), out var m, (uint)Marshal.SizeOf<MemoryCounters>());
        int pe = p ? 0 : Marshal.GetLastWin32Error();
        bool j = QueryInformationJobObject(IntPtr.Zero, 9, out var info,
            (uint)Marshal.SizeOf<ExtendedLimit>(), IntPtr.Zero);
        int je = j ? 0 : Marshal.GetLastWin32Error();
        return new Sample(p && j, pe, je, m.PrivateUsage.ToUInt64(), m.WorkingSetSize.ToUInt64(),
            m.PeakWorkingSetSize.ToUInt64(), m.PeakPagefileUsage.ToUInt64(),
            info.PeakJobMemoryUsed.ToUInt64(), info.JobMemoryLimit.ToUInt64(), info.Basic.LimitFlags);
    }
    [DllImport("kernel32.dll", SetLastError=true)]
    internal static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);
    [DllImport("kernel32.dll", SetLastError=true)]
    internal static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);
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
