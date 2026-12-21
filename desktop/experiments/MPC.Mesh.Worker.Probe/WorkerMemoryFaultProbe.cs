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

    internal static int Run(string mode) => mode switch
    {
        "--probe-managed-oom" => Managed(),
        "--probe-native-commit" => Native(),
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

    private static int Native()
    {
        // Commit without touching pages: test the commit cap, not working-set pressure.
        var small = VirtualAlloc(IntPtr.Zero, new UIntPtr(4096u), ReserveCommit, ReadWrite);
        if (small == IntPtr.Zero || !VirtualFree(small, UIntPtr.Zero, Release)) return ProbeFailed;
        var oversized = VirtualAlloc(IntPtr.Zero, new UIntPtr((uint)LimitBytes), ReserveCommit, ReadWrite);
        if (oversized == IntPtr.Zero) return Marshal.GetLastWin32Error();
        return VirtualFree(oversized, UIntPtr.Zero, Release) ? UnexpectedSuccess : ProbeFailed;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualAlloc(IntPtr address, UIntPtr size, uint allocationType, uint protection);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFree(IntPtr address, UIntPtr size, uint freeType);
}
