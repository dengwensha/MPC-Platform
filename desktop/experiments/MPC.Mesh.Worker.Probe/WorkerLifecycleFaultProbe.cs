#if MPC_LIFECYCLE_FAULT_PROBE
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

// Opt-in CI-only build of the actual mesh Worker; reached only after validated
// request staging. No producer/transport fallback and no B6 dependency.
internal static class WorkerLifecycleFaultProbe
{
    internal static bool IsMode(string mode) => mode is
        "--probe-lifecycle-crash" or "--probe-lifecycle-timeout" or "--probe-lifecycle-child";

    internal static int Run(string mode, string directory)
    {
        if (mode == "--probe-lifecycle-child")
        {
            WriteMarker(directory, "child.ready", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Thread.Sleep(TimeSpan.FromSeconds(60));
            WriteMarker(directory, "child.completed", "unexpected");
            return 7;
        }
        string executable = Environment.ProcessPath ?? throw new InvalidOperationException("FAULT_APPHOST");
        if (executable.Contains('"') || directory.Contains('"') || directory.EndsWith('\\'))
            throw new InvalidOperationException("FAULT_ARGUMENT");
        int breakaway = AttemptBreakaway(executable);
        if (breakaway != 5) return 7; // only ERROR_ACCESS_DENIED is accepted
        var start = new ProcessStartInfo(executable) { UseShellExecute = false };
        start.ArgumentList.Add(directory);
        start.ArgumentList.Add("--probe-lifecycle-child");
        using var child = Process.Start(start) ?? throw new InvalidOperationException("FAULT_CHILD_START");
        string childMarker = Path.Combine(directory, "child.ready");
        var watch = Stopwatch.StartNew();
        while (!File.Exists(childMarker))
        {
            if (child.HasExited || watch.Elapsed >= TimeSpan.FromSeconds(10)) return 7;
            Thread.Sleep(20);
        }
        if (child.HasExited || File.ReadAllText(childMarker) != child.Id.ToString(System.Globalization.CultureInfo.InvariantCulture))
            return 7;
        WriteMarker(directory, "worker.ready", FormattableString.Invariant($"{Environment.ProcessId}|{child.Id}|{breakaway}"));
        if (mode == "--probe-lifecycle-crash")
        {
            // Runtime abort, not a returned error code, with a contained live child.
            Environment.FailFast("MPC isolated CI lifecycle fault");
        }
        Thread.Sleep(TimeSpan.FromSeconds(60)); // bounded even if containment regresses
        WriteMarker(directory, "worker.completed", "unexpected");
        return 7;
    }

    private static void WriteMarker(string dir, string name, string content)
    {
        string path = Path.Combine(dir, name);
        File.WriteAllText(path + ".tmp", content);
        File.Move(path + ".tmp", path);
    }

    // Same Win32 breakaway flags as the qualified B6 experiment, but executed
    // by the actual contained mesh Worker. Unexpected success is never resumed.
    private static int AttemptBreakaway(string executable)
    {
        var si = new StartupInfo { cb = (uint)Marshal.SizeOf<StartupInfo>() };
        var cmd = new StringBuilder("\"" + executable + "\" never-run");
        if (!CreateProcess(executable, cmd, IntPtr.Zero, IntPtr.Zero, false,
            0x01000004, IntPtr.Zero, null, ref si, out var pi))
            return Marshal.GetLastWin32Error();
        try
        {
            if (!TerminateProcess(pi.Process, 97) || WaitForSingleObject(pi.Process, 5000) != 0)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "FAULT_BREAKAWAY_CLEANUP");
            return 0;
        }
        finally
        {
            CloseHandle(pi.Thread);
            CloseHandle(pi.Process);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public uint cb;
        public string? Reserved, Desktop, Title;
        public uint X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
        public ushort Show, Reserved2Size;
        public IntPtr Reserved2, StdIn, StdOut, StdErr;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }

    [DllImport("kernel32.dll", EntryPoint = "CreateProcessW", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcess(string app, StringBuilder command, IntPtr pa, IntPtr ta,
        [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, IntPtr environment, string? cwd,
        ref StartupInfo si, out ProcessInfo pi);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool TerminateProcess(IntPtr process, uint code);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);
}
#endif
