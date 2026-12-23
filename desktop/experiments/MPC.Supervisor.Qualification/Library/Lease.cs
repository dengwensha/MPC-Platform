using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace B6P3.Library
{
    // Experiment only: cooperative clients in one Windows session, dedicated mutex owner.
    public sealed class Lease : IDisposable
    {
        // Process-local non-reentrant reservation, keyed by the canonical
        // Job identity. The named mutex still arbitrates across processes.
        private static readonly object AdmissionLock = new object();
        private static readonly HashSet<string> Admissions = new HashSet<string>(StringComparer.Ordinal);
        private readonly string admissionName;
        private readonly MutexOwner mutex;
        private readonly object lifecycle = new object();
        private IntPtr job;
        private IntPtr worker;
        private bool launchPoisoned;
        private bool disposed;
        private bool cleanupStarted;
        private bool failCleanupOnceForTest;
        private Lease(MutexOwner mutex, IntPtr job, string admissionName) { this.mutex = mutex; this.job = job; this.admissionName = admissionName; }
        private static string Name(string key) => @"Local\MPC-P3-" + Guid.ParseExact(key, "N").ToString("N");

        public static Lease? TryAcquire(string key, out string result)
        {
            string name = Name(key);
            lock (AdmissionLock)
            {
                if (!Admissions.Add(name)) { result = "BUSY"; return null; }
            }
            MutexOwner? mutex = null;
            bool owned = false;
            IntPtr job = IntPtr.Zero;
            bool transferred = false;
            bool ownerCreated = false;
            try
            {
                mutex = new MutexOwner(name + "-mutex");
                ownerCreated = true;
                owned = mutex.Owned;
                if (!owned) { result = "BUSY"; return null; }
                IntPtr existing = Native.OpenJobObject(4, false, Name(key) + "-job");
                int openError = Marshal.GetLastWin32Error();
                if (existing != IntPtr.Zero)
                {
                    // Do not reuse an old job even if it happens to have no active process.
                    Native.Check(Native.CloseHandle(existing), "close previous job query");
                    result = "RECOVERY_PENDING";
                    return null;
                }
                if (openError != 2) throw new Win32Exception(openError, "open previous job");
                Native.SetLastError(0);
                job = Native.CreateJobObject(IntPtr.Zero, Name(key) + "-job");
                int createError = Marshal.GetLastWin32Error();
                Native.Check(job != IntPtr.Zero, "create job");
                if (createError == 183) { result = "RECOVERY_PENDING"; return null; }
                var limits = new Native.ExtendedLimit();
                limits.Basic.Flags = 0x2000; // KILL_ON_JOB_CLOSE; no breakaway flags
                Native.Check(Native.SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf(typeof(Native.ExtendedLimit))), "set job");
                Native.Check(Native.QueryLimits(job, 9, out var read, (uint)Marshal.SizeOf(typeof(Native.ExtendedLimit)), IntPtr.Zero), "query limits");
                if ((read.Basic.Flags & 0x2000) == 0 || (read.Basic.Flags & 0x1800) != 0)
                    throw new InvalidOperationException("unexpected job flags");
                var lease = new Lease(mutex, job, name);
                transferred = true;
                result = "ADMITTED";
                return lease;
            }
            finally
            {
                if (!transferred)
                {
                    // Failed cleanup must not release the local reservation.
                    if (job != IntPtr.Zero) Native.Check(Native.CloseHandle(job), "close rejected job");
                    mutex?.Release();
                    if (ownerCreated) lock (AdmissionLock) Admissions.Remove(name);
                }
            }
        }
        public static string InspectRecovery(string key, out uint? active)
        {
            active = null;
            string name = Name(key);
            lock (AdmissionLock)
            {
                if (!Admissions.Add(name)) return "BUSY";
            }
            MutexOwner? owner = null;
            IntPtr previous = IntPtr.Zero;
            try
            {
                owner = new MutexOwner(name + "-mutex");
                if (!owner.Owned) return "BUSY";
                previous = Native.OpenJobObject(4, false, name + "-job");
                int error = Marshal.GetLastWin32Error();
                if (previous == IntPtr.Zero)
                {
                    // Advisory only. TryAcquire must independently recheck under mutex.
                    if (error == 2) return "RECHECK_REQUIRED";
                    throw new Win32Exception(error, "recovery open");
                }
                Native.Check(Native.QueryAccounting(previous, 1, out var data,
                    (uint)Marshal.SizeOf(typeof(Native.Accounting)), IntPtr.Zero), "recovery accounting");
                active = data.Active;
                return data.Active == 0 ? "RECOVERY_PENDING_EMPTY" : "RECOVERY_PENDING_ACTIVE";
            }
            finally
            {
                if (previous != IntPtr.Zero) Native.Check(Native.CloseHandle(previous), "close recovery query handle");
                if (owner != null)
                {
                    owner.Release();
                    lock (AdmissionLock) Admissions.Remove(name);
                }
            }
        }

        // Single synthetic Worker per lease. Retain the exact process handle.
        // No AssignProcessToJobObject fallback on unsupported platforms.
        public int Start(string executable, string arguments, Action<int>? beforeResumeForTest = null,
            bool invalidJobAttributeForTest = false)
        {
            lock (lifecycle)
            {
                return StartCore(executable, arguments, beforeResumeForTest, invalidJobAttributeForTest);
            }
        }
        private int StartCore(string executable, string arguments, Action<int>? beforeResumeForTest, bool invalidJobAttributeForTest)
        {
            if (disposed || cleanupStarted || launchPoisoned || worker != IntPtr.Zero) throw new InvalidOperationException("lease cannot launch");
            IntPtr attributes = IntPtr.Zero, jobList = IntPtr.Zero;
            bool initialized = false, resumed = false;
            Native.ProcessInfo pi = default;
            try
            {
                IntPtr size = IntPtr.Zero;
                bool sizing = Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref size);
                int sizingError = Marshal.GetLastWin32Error();
                if (sizing || sizingError != 122 || size.ToInt64() <= 0)
                    throw new Win32Exception(sizingError, "attribute size");
                attributes = Marshal.AllocHGlobal(size);
                Native.Check(Native.InitializeProcThreadAttributeList(attributes, 1, 0, ref size), "initialize attributes");
                initialized = true;
                jobList = Marshal.AllocHGlobal(IntPtr.Size);
                Marshal.WriteIntPtr(jobList, invalidJobAttributeForTest ? new IntPtr(-1) : job);
                Native.Check(Native.UpdateProcThreadAttribute(attributes, 0, new UIntPtr(0x0002000D),
                    jobList, new UIntPtr((uint)IntPtr.Size), IntPtr.Zero, IntPtr.Zero), "job-list attribute");
                var si = new Native.StartupInfoEx();
                si.Startup.cb = (uint)Marshal.SizeOf(typeof(Native.StartupInfoEx));
                si.Attributes = attributes;
                var cmd = new StringBuilder("\"" + executable + "\" " + arguments);
                Native.Check(Native.CreateProcessExtended(executable, cmd, IntPtr.Zero, IntPtr.Zero, false,
                    0x00080004, IntPtr.Zero, null, ref si, out pi), "atomic create suspended");
                worker = pi.Process;
                Native.Check(Native.IsProcessInJob(worker, job, out bool member), "pre-resume membership");
                if (!member || ActiveProcesses != 1) throw new InvalidOperationException("atomic membership unconfirmed");
                if (Native.WaitForSingleObject(worker, 0) != 258) throw new InvalidOperationException("suspended worker not live");
                int pid = checked((int)pi.ProcessId);
                beforeResumeForTest?.Invoke(pid);
                Native.Check(Native.ResumeThread(pi.Thread) != uint.MaxValue, "resume");
                resumed = true;
                return pid;
            }
            finally
            {
                if (pi.Thread != IntPtr.Zero) Native.CloseHandle(pi.Thread);
                if (initialized) Native.DeleteProcThreadAttributeList(attributes);
                if (attributes != IntPtr.Zero) Marshal.FreeHGlobal(attributes);
                if (jobList != IntPtr.Zero) Marshal.FreeHGlobal(jobList);
                if (!resumed && worker != IntPtr.Zero)
                {
                    launchPoisoned = true;
                    // Retain the handle and admission if cleanup cannot be proven.
                    if (Native.WaitForSingleObject(worker, 0) != 0)
                        Native.Check(Native.TerminateProcess(worker, 99), "failed launch terminate");
                    Native.Check(Native.WaitForSingleObject(worker, 5000) == 0, "failed launch terminal proof");
                    WaitEmpty(5000);
                }
            }
        }
        public uint WaitWorkerTerminal(int milliseconds)
        {
            lock (lifecycle) return WaitWorkerTerminalCore(milliseconds);
        }
        private uint WaitWorkerTerminalCore(int milliseconds)
        {
            if (worker == IntPtr.Zero || milliseconds < 0) throw new InvalidOperationException("missing retained worker");
            uint wait = Native.WaitForSingleObject(worker, checked((uint)milliseconds));
            if (wait != 0) throw new InvalidOperationException("worker terminal proof absent: " + wait);
            Native.Check(Native.GetExitCodeProcess(worker, out uint exit), "terminal exit code");
            return exit;
        }
        public uint ActiveProcesses
        {
            get
            {
                lock (lifecycle)
                {
                    if (disposed || job == IntPtr.Zero) throw new ObjectDisposedException(nameof(Lease));
                    Native.Check(Native.QueryAccounting(job, 1, out var data, (uint)Marshal.SizeOf(typeof(Native.Accounting)), IntPtr.Zero), "query active");
                    return data.Active;
                }
            }
        }
        public bool Contains(int pid)
        {
            lock (lifecycle) return ContainsCore(pid);
        }
        private bool ContainsCore(int pid)
        {
            if (disposed || job == IntPtr.Zero) throw new ObjectDisposedException(nameof(Lease));
            IntPtr handle = Native.OpenProcess(0x1000, false, checked((uint)pid));
            Native.Check(handle != IntPtr.Zero, "open process for membership");
            try { Native.Check(Native.IsProcessInJob(handle, job, out bool member), "membership"); return member; }
            finally { Native.CloseHandle(handle); }
        }
        public void WaitEmpty(int milliseconds)
        {
            lock (lifecycle) WaitEmptyCore(milliseconds);
        }
        private void WaitEmptyCore(int milliseconds)
        {
            var watch = Stopwatch.StartNew();
            while (ActiveProcesses != 0)
            {
                if (watch.ElapsedMilliseconds >= milliseconds) throw new InvalidOperationException("job exit unconfirmed");
                Thread.Sleep(20);
            }
        }
        // Synthetic fault injection only; fail before any cleanup mutation.
        public void InjectCleanupFailureOnceForTest()
        {
            lock (lifecycle)
            {
                if (disposed || cleanupStarted) throw new InvalidOperationException("cleanup already started");
                failCleanupOnceForTest = true;
            }
        }
        public void Dispose()
        {
            lock (lifecycle) DisposeCore();
        }
        private void DisposeCore()
        {
            if (disposed) return;
            cleanupStarted = true;
            if (failCleanupOnceForTest)
            {
                failCleanupOnceForTest = false;
                throw new InvalidOperationException("INJECTED_CLEANUP_PROOF_FAILURE");
            }
            // A failed proof is not converted into admission release.
            if (ActiveProcesses != 0)
            {
                Native.Check(Native.TerminateJobObject(job, 98), "terminate job");
                WaitEmpty(5000);
            }
            if (worker != IntPtr.Zero)
            {
                WaitWorkerTerminal(5000);
                Native.Check(Native.CloseHandle(worker), "close terminal worker");
                worker = IntPtr.Zero;
            }
            Native.Check(Native.CloseHandle(job), "close job");
            job = IntPtr.Zero;
            mutex.Release();
            disposed = true;
            lock (AdmissionLock) Admissions.Remove(admissionName);
        }
        // Dedicated owner retains named mutex until terminal cleanup is proven.
        private sealed class MutexOwner
        {
            private readonly ManualResetEventSlim ready = new ManualResetEventSlim(false);
            private readonly ManualResetEventSlim release = new ManualResetEventSlim(false);
            private readonly Thread thread;
            private Exception? error;
            private bool owned;
            internal bool Owned => owned;
            internal MutexOwner(string name)
            {
                thread = new Thread(() =>
                {
                    try
                    {
                        using (var m = new Mutex(false, name))
                        {
                            try { owned = m.WaitOne(0); }
                            catch (AbandonedMutexException) { owned = true; }
                            ready.Set();
                            if (owned)
                            {
                                release.Wait();
                                m.ReleaseMutex();
                            }
                        }
                    }
                    catch (Exception e) { error = e; }
                    finally { ready.Set(); }
                }) { IsBackground = true, Name = "MPC-P3-MutexOwner" };
                thread.Start();
                if (!ready.Wait(5000))
                    throw new TimeoutException("mutex owner startup unconfirmed");
                if (error != null)
                {
                    thread.Join();
                    ready.Dispose(); release.Dispose();
                    throw new InvalidOperationException("mutex owner startup failed", error);
                }
            }
            internal void Release()
            {
                release.Set();
                if (!thread.Join(5000)) throw new TimeoutException("mutex release unconfirmed");
                if (error != null) throw new InvalidOperationException("mutex release failed", error);
                ready.Dispose(); release.Dispose();
            }
        }
        // Explicit fault injection: only the external experiment observer uses this handle.
        public static IDisposable HoldOldJobForTest(string key)
        {
            IntPtr handle = Native.OpenJobObject(4, false, Name(key) + "-job");
            Native.Check(handle != IntPtr.Zero, "open test observer");
            return new Observer(handle);
        }
        private sealed class Observer : IDisposable
        {
            private IntPtr handle;
            internal Observer(IntPtr handle) { this.handle = handle; }
            public void Dispose() { if (handle != IntPtr.Zero) { Native.Check(Native.CloseHandle(handle), "close observer"); handle = IntPtr.Zero; } }
        }
        public static int AttemptBreakawayForTest(string executable)
        {
            var si = new Native.StartupInfo { cb = (uint)Marshal.SizeOf(typeof(Native.StartupInfo)) };
            var cmd = new StringBuilder("\"" + executable + "\" never-run");
            if (!Native.CreateProcess(executable, cmd, IntPtr.Zero, IntPtr.Zero, false, 0x01000004, IntPtr.Zero, null, ref si, out var pi))
                return Marshal.GetLastWin32Error();
            // Unexpected success is a failing test, never execute that suspended process.
            Native.TerminateProcess(pi.Process, 97);
            Native.Check(Native.WaitForSingleObject(pi.Process, 5000) == 0, "unexpected breakaway cleanup");
            Native.CloseHandle(pi.Thread);
            Native.CloseHandle(pi.Process);
            return 0;
        }
    }
    internal static class Native
    {
        internal static void Check(bool ok, string operation) { if (!ok) throw new Win32Exception(Marshal.GetLastWin32Error(), operation); }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct StartupInfo
        {
            public uint cb;
            public string? Reserved, Desktop, Title;
            public uint X, Y, XSize, YSize, XChars, YChars, Fill, Flags;
            public ushort Show, Reserved2Size;
            public IntPtr Reserved2, StdIn, StdOut, StdErr;
        }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct StartupInfoEx { public StartupInfo Startup; public IntPtr Attributes; }
        [DllImport("kernel32.dll", SetLastError=true)]
        internal static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);
        [DllImport("kernel32.dll", SetLastError=true)]
        internal static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, UIntPtr attribute, IntPtr value, UIntPtr size, IntPtr previous, IntPtr returned);
        [DllImport("kernel32.dll")]
        internal static extern void DeleteProcThreadAttributeList(IntPtr list);
        [DllImport("kernel32.dll", EntryPoint="CreateProcessW", CharSet=CharSet.Unicode, SetLastError=true)]
        internal static extern bool CreateProcessExtended(string app, StringBuilder command, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr environment, string? cwd, ref StartupInfoEx si, out ProcessInfo pi);
        [DllImport("kernel32.dll", SetLastError=true)]
        internal static extern bool GetExitCodeProcess(IntPtr process, out uint exit);
        [StructLayout(LayoutKind.Sequential)] internal struct ProcessInfo { public IntPtr Process, Thread; public uint ProcessId, ThreadId; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct BasicLimit
        {
            public long ProcessTime, JobTime;
            public uint Flags;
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
        internal struct Accounting
        {
            public long User, Kernel, PeriodUser, PeriodKernel;
            public uint PageFaults, Total, Active, Terminated;
        }
        [DllImport("kernel32.dll")] internal static extern void SetLastError(uint error);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern IntPtr CreateJobObject(IntPtr attributes, string name);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern IntPtr OpenJobObject(uint access, bool inherit, string name);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool SetInformationJobObject(IntPtr job, int kind, ref ExtendedLimit info, uint size);
        [DllImport("kernel32.dll", EntryPoint="QueryInformationJobObject", SetLastError=true)] internal static extern bool QueryLimits(IntPtr job, int kind, out ExtendedLimit info, uint size, IntPtr returned);
        [DllImport("kernel32.dll", EntryPoint="QueryInformationJobObject", SetLastError=true)] internal static extern bool QueryAccounting(IntPtr job, int kind, out Accounting info, uint size, IntPtr returned);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        internal static extern bool CreateProcess(string app, StringBuilder command, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr environment, string? cwd, ref StartupInfo si, out ProcessInfo pi);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool IsProcessInJob(IntPtr process, IntPtr job, out bool member);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint ResumeThread(IntPtr thread);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr handle, uint timeout);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool TerminateProcess(IntPtr process, uint exitCode);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool TerminateJobObject(IntPtr job, uint exitCode);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern bool CloseHandle(IntPtr handle);
    }
}
