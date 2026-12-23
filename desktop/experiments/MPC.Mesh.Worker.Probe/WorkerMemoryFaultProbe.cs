using System.Runtime.InteropServices;

// Controlled fault injection for the isolated executable only. No STEP-selectable mode,
// unbounded loop, GC tuning, or dependency on the parent supervisor.
internal static class WorkerMemoryFaultProbe
{
    internal const int ManagedDenied = 6;
    private const int UnexpectedSuccess = 7;
    private const int ProbeFailed = 4;
    private const int LimitBytes = 512 * 1024 * 1024;
    private const uint ReserveCommit = 0x3000;
    private const uint ReadWrite = 0x04;
    private const uint Release = 0x8000;

    internal static int Run(string mode, string directory) => mode switch
    {
        "--probe-managed-oom" => Managed(),
        "--probe-native-commit" => Native(directory),
        _ => ProbeFailed
    };

    private static int Managed()
    {
        // Prove ordinary allocations work first. One deliberately oversized request,
        // retained until return (or OOM); no repeated allocation or manual GC caps.
        var small = new byte[4096];
        GC.KeepAlive(small);
        try
        {
            var oversized = new byte[LimitBytes];
            GC.KeepAlive(oversized);
            return UnexpectedSuccess;
        }
        catch (OutOfMemoryException) { return ManagedDenied; }
    }

    private static bool Denied(int error) => error is 8 or 1455 or 1816;

    private static int Native(string directory)
    {
        // Commit without touching pages: test commit accounting, not working-set pressure.
        var small = VirtualAlloc(IntPtr.Zero, new UIntPtr(4096u), ReserveCommit, ReadWrite);
        if (small == IntPtr.Zero || !VirtualFree(small, UIntPtr.Zero, Release)) return ProbeFailed;
        var before = Memory();
        var oversized = VirtualAlloc(IntPtr.Zero, new UIntPtr((uint)LimitBytes), ReserveCommit, ReadWrite);
        int error = Marshal.GetLastWin32Error();
        if (oversized != IntPtr.Zero)
            return VirtualFree(oversized, UIntPtr.Zero, Release) ? UnexpectedSuccess : ProbeFailed;
        var after = Memory();
        if (!Denied(error)) return ProbeFailed;

        // Independently inspect the entire reserved address interval before and after
        // the same oversized commit request. Reservation alone commits no data pages.
        var size = new UIntPtr((uint)LimitBytes);
        var address = VirtualAlloc(IntPtr.Zero, size, 0x2000, ReadWrite);
        if (address == IntPtr.Zero) return ProbeFailed;
        ulong[] evidence;
        try
        {
            var regionBefore = Region(address);
            var commitBefore = Memory();
            var committed = VirtualAlloc(address, size, 0x1000, ReadWrite);
            int reserveError = Marshal.GetLastWin32Error();
            if (committed != IntPtr.Zero) return UnexpectedSuccess;
            var commitAfter = Memory();
            var regionAfter = Region(address);
            if (!Denied(reserveError) || regionBefore.State != 0x2000 || regionAfter.State != 0x2000 ||
                regionBefore.RegionSize.ToUInt64() < (ulong)LimitBytes ||
                regionAfter.RegionSize.ToUInt64() < (ulong)LimitBytes) return ProbeFailed;

            // Positive control: the very same reserved address can commit a small page.
            if (VirtualAlloc(address, new UIntPtr(4096u), 0x1000, ReadWrite) != address) return ProbeFailed;
            var control = Region(address);
            if (control.State != 0x1000 || control.RegionSize.ToUInt64() < 4096) return ProbeFailed;
            evidence = new ulong[] { (ulong)error, before.PrivateUsage.ToUInt64(), after.PrivateUsage.ToUInt64(),
                after.PeakPagefileUsage.ToUInt64(), (ulong)reserveError, commitBefore.PrivateUsage.ToUInt64(),
                commitAfter.PrivateUsage.ToUInt64(), commitAfter.PeakPagefileUsage.ToUInt64(),
                regionBefore.State, regionBefore.RegionSize.ToUInt64(), regionAfter.State,
                regionAfter.RegionSize.ToUInt64(), control.State, control.RegionSize.ToUInt64() };
        }
        finally
        {
            if (!VirtualFree(address, UIntPtr.Zero, Release)) throw new InvalidOperationException("FAULT_RESERVATION_RELEASE");
        }
        // Diagnostic-only, fixed bounded fields; never a mesh result.
        using var file = new FileStream(Path.Combine(directory, "native-commit-accounting.txt"), FileMode.CreateNew);
        using var writer = new StreamWriter(file);
        writer.Write(string.Join(",", evidence.Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        return error;
    }

    private static MemoryCounters Memory()
    {
        if (!GetProcessMemoryInfo(GetCurrentProcess(), out var counters, (uint)Marshal.SizeOf<MemoryCounters>()))
            throw new InvalidOperationException("FAULT_CURRENT_COMMIT_QUERY");
        return counters;
    }

    private static MemoryRegion Region(IntPtr address)
    {
        var size = (uint)Marshal.SizeOf<MemoryRegion>();
        if (VirtualQuery(address, out var region, new UIntPtr(size)).ToUInt64() != size ||
            region.BaseAddress != address || region.AllocationBase != address)
            throw new InvalidOperationException("FAULT_REGION_QUERY");
        return region;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryCounters
    {
        public uint cb, PageFaultCount;
        public UIntPtr PeakWorkingSetSize, WorkingSetSize, PeakPagedPool, PagedPool,
            PeakNonPagedPool, NonPagedPool, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryRegion
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public UIntPtr RegionSize;
        public uint State, Protect, Type;
    }

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();
    [DllImport("psapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessMemoryInfo(IntPtr process, out MemoryCounters counters, uint size);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern UIntPtr VirtualQuery(IntPtr address, out MemoryRegion region, UIntPtr size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);
}
