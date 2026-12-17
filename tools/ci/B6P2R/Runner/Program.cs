using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess || args.Length != 4)
    throw new InvalidOperationException("Windows x64: worker.exe input.step hook.dll evidence-directory");
const ulong MiB = 1024 * 1024;
const string InputHash = "319DD894747CAF95AC1100C6283B55C014D40AEAC4ECCC00EF54648ADF9AEA12";
string worker = Path.GetFullPath(args[0]), input = Path.GetFullPath(args[1]), hook = Path.GetFullPath(args[2]);
string evidence = Path.GetFullPath(args[3]);
Directory.CreateDirectory(evidence);
string Hash(string path) { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
if (Hash(input) != InputHash || !File.Exists(worker) || !File.Exists(hook))
    throw new InvalidOperationException("Pinned input or executable missing");
var binaries = Directory.GetFiles(Path.GetDirectoryName(worker)!, "*.dll").OrderBy(x => x, StringComparer.Ordinal)
    .ToDictionary(x => Path.GetFileName(x), Hash);
string temp = Path.Combine(Path.GetTempPath(), "mpc-p2r-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(temp);
var trials = new List<object>();
var fingerprints = new List<string>();
bool observedAll = true, equivalentAll = true;
try
{
    foreach (int iteration in new[] { 1, 2 })
    foreach (string mode in new[] { "unlimited-plain", "unlimited-hook", "job-default", "job-explicit-320" })
    {
        string dir = Path.Combine(temp, iteration + "-" + mode);
        Directory.CreateDirectory(dir);
        string request = Path.Combine(dir, "request.json"), result = Path.Combine(dir, "result.json"), gc = Path.Combine(dir, "gc.json");
        string requestId = Guid.NewGuid().ToString("D");
        File.WriteAllText(request, JsonSerializer.Serialize(new {
            ContractVersion = "1.0", RequestId = requestId, Operation = 0, InputArtifactPath = input
        }));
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
            bool capped = mode.StartsWith("job-", StringComparison.Ordinal);
            if (capped) { limit.Basic.LimitFlags |= 0x200; limit.JobMemoryLimit = (UIntPtr)(512 * MiB); }
            Native.Check(Native.SetInformationJobObject(job, 9, ref limit, (uint)Marshal.SizeOf<Native.ExtendedLimit>()), "set job");
            foreach (DictionaryEntry pair in Environment.GetEnvironmentVariables())
            {
                string key = (string)pair.Key;
                if (key.StartsWith("DOTNET_GC", StringComparison.OrdinalIgnoreCase) ||
                    key.StartsWith("COMPlus_GC", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("DOTNET_STARTUP_HOOKS", StringComparison.OrdinalIgnoreCase) ||
                    key.Equals("MPC_P2R_GC_PATH", StringComparison.OrdinalIgnoreCase))
                    Environment.SetEnvironmentVariable(key, null);
            }
            bool instrumented = mode != "unlimited-plain";
            if (instrumented)
            {
                Environment.SetEnvironmentVariable("DOTNET_STARTUP_HOOKS", hook);
                Environment.SetEnvironmentVariable("MPC_P2R_GC_PATH", gc);
            }
            if (mode == "job-explicit-320")
                Environment.SetEnvironmentVariable("DOTNET_GCHeapHardLimit", (320 * MiB).ToString("X"));
            var si = new Native.StartupInfo { cb = (uint)Marshal.SizeOf<Native.StartupInfo>() };
            var command = new StringBuilder($"\"{worker}\" \"{request}\" \"{result}\"");
            Native.Check(Native.CreateProcess(worker, command, IntPtr.Zero, IntPtr.Zero, false, 4 | 0x08000000,
                IntPtr.Zero, dir, ref si, out pi), "create suspended");
            started = true;
            Native.Check(Native.AssignProcessToJobObject(job, pi.Process), "assign before CLR");
            assigned = true;
            Native.Check(Native.ResumeThread(pi.Thread) != uint.MaxValue, "resume");
            Native.Check(Native.WaitForSingleObject(pi.Process, 120000) == 0, "wait Worker");
            exited = true;
            timer.Stop();
            Native.Check(Native.GetExitCodeProcess(pi.Process, out uint exitCode), "exit code");
            bool residentOk = Native.GetProcessMemoryInfo(pi.Process, out var mem, (uint)Marshal.SizeOf<Native.MemoryCounters>());
            int residentError = residentOk ? 0 : Marshal.GetLastWin32Error();
            bool jobOk = Native.QueryInformationJobObject(job, 9, out var stats, (uint)Marshal.SizeOf<Native.ExtendedLimit>(), IntPtr.Zero);
            int jobError = jobOk ? 0 : Marshal.GetLastWin32Error();
            JsonElement? gcData = File.Exists(gc) ? JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(gc)) : null;
            int? status = null; bool correlation = false, expected = false;
            string? fingerprint = null;
            string? diagnosticCode = null;
            if (File.Exists(result))
            {
                var node = JsonNode.Parse(File.ReadAllText(result))?.AsObject();
                if (node is not null)
                {
                    correlation = node["RequestId"]?.GetValue<string>() == requestId &&
                        node["ContractVersion"]?.GetValue<string>() == "1.0";
                    status = node["Status"]?.GetValue<int>();
                    var diags = node["Diagnostics"] as JsonArray;
                    if (diags?.Count == 1) diagnosticCode = diags[0]?["Code"]?.GetValue<string>();
                    expected = correlation && exitCode == 3 && status == 2 && node["Summary"] is null &&
                        diagnosticCode == "APP-STEP-SEMANTIC-001" &&
                        diags![0]?["Message"]?.GetValue<string>() ==
                        "STEP unit/context precheck: TransformedRepresentationPath; root #39941; source #6306,#130526.";
                    node.Remove("RequestId");
                    fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(node.ToJsonString())));
                }
            }
            if (expected && fingerprint is not null) fingerprints.Add(fingerprint);
            bool gcOk = !instrumented || (gcData.HasValue &&
                gcData.Value.GetProperty("InitialAvailableBytes").GetInt64() > 0 &&
                gcData.Value.GetProperty("FinalAvailableBytes").GetInt64() > 0);
            bool limitReadback = jobOk && ((stats.Basic.LimitFlags & 0x200) != 0) == capped &&
                (stats.Basic.LimitFlags & 0x2000) != 0 &&
                (!capped || stats.JobMemoryLimit.ToUInt64() == 512 * MiB);
            bool observation = assigned && residentOk && mem.PeakWorkingSetSize.ToUInt64() > 0 &&
                jobOk && stats.PeakJobMemoryUsed.ToUInt64() > 0 && gcOk && limitReadback;
            observedAll &= observation;
            equivalentAll &= expected;
            trials.Add(new { Iteration = iteration, Mode = mode, Instrumented = instrumented, AssignedBeforeClr = assigned,
                ExitCode = unchecked((int)exitCode), ElapsedMs = timer.ElapsedMilliseconds, Status = status,
                Correlated = correlation, ExpectedSemanticRejection = expected, DiagnosticCode = diagnosticCode,
                ResultFingerprint = fingerprint, ResidentOk = residentOk, ResidentError = residentError,
                ResidentPeakBytes = residentOk ? (ulong?)mem.PeakWorkingSetSize.ToUInt64() : null,
                JobOk = jobOk, JobError = jobError, JobLimitReadback = limitReadback,
                JobCommitPeakBytes = jobOk ? (ulong?)stats.PeakJobMemoryUsed.ToUInt64() : null,
                ProcessCommitPeakBytes = jobOk ? (ulong?)stats.PeakProcessMemoryUsed.ToUInt64() : null,
                GC = gcData, ObservationComplete = observation });
        }
        catch (Exception e)
        {
            observedAll = false; equivalentAll = false;
            trials.Add(new { Iteration = iteration, Mode = mode, AssignedBeforeClr = assigned,
                ObservationComplete = false, ErrorType = e.GetType().Name });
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
    equivalentAll &= fingerprints.Count == 8 && fingerprints.Distinct(StringComparer.Ordinal).Count() == 1;
    bool inputUnchanged = Hash(input) == InputHash;
    var report = JsonSerializer.Serialize(new {
        Experiment = "P2R-CURRENT-WORKER-BASELINE", Sha = Environment.GetEnvironmentVariable("GITHUB_SHA"),
        ProductBase = "f7f6432c55fbac1ca933c470bcf2915c37d65c47",
        Runtime = Environment.Version.ToString(), OS = Environment.OSVersion.VersionString,
        Architecture = RuntimeInformation.ProcessArchitecture.ToString(),
        InputSha256 = InputHash, InputUnchanged = inputUnchanged, WorkerSha256 = Hash(worker),
        WorkerRuntimeConfigSha256 = Hash(Path.ChangeExtension(worker, ".runtimeconfig.json")),
        Assemblies = binaries, HookSha256 = Hash(hook), Trials = trials,
        ObservationsComplete = observedAll, ExpectedRejectionEquivalent = equivalentAll,
        Scope = "Existing AnalyzeModel R03 semantic rejection only; no TargetProducer capture, no T3, no product budget acceptance. Hook overhead measured against plain controls.",
        Outcome = observedAll && inputUnchanged ? "OBSERVED_BASELINE_ONLY" : "INCONCLUSIVE"
    }, new JsonSerializerOptions { WriteIndented = true });
    File.WriteAllText(Path.Combine(evidence, "P2R.json"), report);
    Console.WriteLine(report);
    return observedAll && inputUnchanged && equivalentAll ? 0 : 1;
}
finally
{
    Directory.Delete(temp, true);
}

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
