using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

// Experimental limit configuration and measurement, under the existing B6 lease admission.
// No launch, assignment or termination. Install before Start, query the process before resume,
// then read OS peaks after terminal proof while the owning lease still holds the job.
internal sealed record WorkerResourceObservation(ulong ResidentPeakBytes, ulong JobCommitPeakBytes,
    ulong ProcessCommitPeakBytes, ulong JobCommitLimitBytes);

internal sealed class WorkerResourceObserver : IDisposable
{
    private readonly SafeFileHandle _job;
    private SafeProcessHandle? _process;
    private const uint KillOnClose = 0x2000;
    private const uint JobMemoryLimitFlag = 0x200;
    private bool _configured;

    public WorkerResourceObserver(string key)
    {
        _job = OpenJobObject(6, false, @"Local\MPC-P3-" + Guid.ParseExact(key, "N").ToString("N") + "-job");
        if (_job.IsInvalid)
        {
            int error = Marshal.GetLastWin32Error();
            _job.Dispose();
            throw new Win32Exception(error, "RESOURCE_JOB_OPEN");
        }
    }

    public void ConfigurePrototypeLimit()
    {
        if (_configured || _process is not null) throw new InvalidOperationException("RESOURCE_LIMIT_ALREADY_CONFIGURED");
        var existing = QueryLimits();
        // Only the exact known fresh B6 job configuration is eligible. Never remove an unknown limit.
        if (existing.Basic.LimitFlags != KillOnClose)
            throw new InvalidOperationException("RESOURCE_UNEXPECTED_BASE_FLAGS");
        var limits = new ExtendedLimit();
        limits.Basic.LimitFlags = KillOnClose | JobMemoryLimitFlag;
        limits.JobMemoryLimit = new UIntPtr(WorkerMemoryPolicy.JobCommitLimitBytes);
        if (!SetInformationJobObject(_job, 9, ref limits, (uint)Marshal.SizeOf<ExtendedLimit>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_LIMIT_INSTALL");
        VerifyLimit(QueryLimits());
        _configured = true;
    }

    private ExtendedLimit QueryLimits()
    {
        if (!QueryInformationJobObject(_job, 9, out var stats, (uint)Marshal.SizeOf<ExtendedLimit>(), IntPtr.Zero))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_COMMIT_QUERY");
        return stats;
    }

    private static void VerifyLimit(ExtendedLimit stats)
    {
        if (stats.Basic.LimitFlags != (KillOnClose | JobMemoryLimitFlag) ||
            stats.JobMemoryLimit.ToUInt64() != WorkerMemoryPolicy.JobCommitLimitBytes)
            throw new InvalidOperationException("RESOURCE_LIMIT_READBACK");
    }

    public void BeforeResume(int pid)
    {
        if (!_configured) throw new InvalidOperationException("RESOURCE_LIMIT_NOT_CONFIGURED");
        VerifyLimit(QueryLimits());
        if (_process is not null) throw new InvalidOperationException("RESOURCE_DUPLICATE_PROCESS");
        _process = OpenProcess(0x410, false, checked((uint)pid)); // query information + VM read only
        if (_process.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_PROCESS_QUERY_OPEN");
    }

    public WorkerResourceObservation ReadTerminalPeaks()
    {
        if (_process is null || _process.IsInvalid) throw new InvalidOperationException("RESOURCE_PROCESS_MISSING");
        if (!GetProcessMemoryInfo(_process, out var mem, (uint)Marshal.SizeOf<MemoryCounters>()))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "RESOURCE_RESIDENT_QUERY");
        var stats = QueryLimits();
        VerifyLimit(stats);
        ulong resident = mem.PeakWorkingSetSize.ToUInt64();
        ulong job = stats.PeakJobMemoryUsed.ToUInt64();
        ulong process = stats.PeakProcessMemoryUsed.ToUInt64();
        if (resident == 0 || job == 0 || process == 0 || process > job)
            throw new InvalidOperationException("RESOURCE_PEAK_INVALID");
        return new(resident, job, process, stats.JobMemoryLimit.ToUInt64());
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
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimit info, uint size);
}
