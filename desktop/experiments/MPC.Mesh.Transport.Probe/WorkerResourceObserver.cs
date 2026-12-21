using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Query-only experimental observer using the existing B6 job naming and metric layout.
// No launch, assignment, termination or limit mutation. Open the process before resume,
// read OS peaks after terminal proof while the underlying lease still holds the job.
internal sealed record WorkerResourceObservation(ulong ResidentPeakBytes, ulong JobCommitPeakBytes,
    ulong ProcessCommitPeakBytes);

internal sealed class WorkerResourceObserver : IDisposable
{
    private readonly SafeFileHandle _job;
    private SafeProcessHandle? _process;

    public WorkerResourceObserver(string key)
    {
        _job = OpenJobObject(4, false, @"Local\MPC-P3-" + Guid.ParseExact(key, "N").ToString("N") + "-job");
        if (_job.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            _job.Dispose();
            throw new Win32Exception(error, "RESOURCE_JOB_QUERY_OPEN");
        }
    }

    public void BeforeResume(int pid)
    {
        if (_process is not null) throw new InvalidOperationException("RESOURCE_DUPLICATE_PROCESS");
        _process = OpenProcess(0x410, false, checked((uint)pid)); // query information + VM read only
        if (_process.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_PROCESS_QUERY_OPEN");
    }

    public WorkerResourceObservation ReadTerminalPeaks()
    {
        if (_process is null || _process.IsInvalid) throw new InvalidOperationException("RESOURCE_PROCESS_MISSING");
        if (!GetProcessMemoryInfo(_process, out var mem, (uint)Marshal.SizeOf<MemoryCounters>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_RESIDENT_QUERY");
        if (!QueryInformationJobObject(_job, 9, out var stats, (uint)Marshal.SizeOf<ExtendedLimit>(), IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_COMMIT_QUERY");
        ulong resident = mem.PeakWorkingSetSize.ToUInt64();
        ulong job = stats.PeakJobMemoryUsed.ToUInt64();
        ulong process = stats.PeakProcessMemoryUsed.ToUInt64();
        if (resident == 0 || job == 0 || process == 0 || process > job)
            throw new InvalidOperationException("RESOURCE_PEAK_INVALID");
        return new(resident, job, process);
    }

    public void Dispose()
    {
        _process?.Dispose();
        _job.Dispose();
    }

    // Layout matches the B6 P2-R measurement runner; x64 controlled Windows experiment.
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, PeakPagedPool, PagedPool,
            PeakNonPagedPool, NonPagedPool, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimit
    {
        public long ProcessTime, JobTime;
        public uint LimitFlags;
        public UIntPtr MinWorkingSet, MaxWorkingSet;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint Priority, Scheduling;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimit
    {
        public BasicLimit Basic;
        public ulong ReadCount, WriteCount, OtherCount, ReadBytes, WriteBytes, OtherBytes;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle OpenJobObject(uint access, bool inherit, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool GetProcessMemoryInfo(SafeProcessHandle process, out MemoryCounters counters, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryInformationJobObject(SafeFileHandle job, int kind, out ExtendedLimit info,
        uint size, IntPtr returned);
}
