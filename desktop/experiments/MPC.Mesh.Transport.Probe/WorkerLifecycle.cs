using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using B6P3.Library;

// Single-owner, synchronous experimental controller. Caller must run off the UI thread.
// Deadline starts after launch; cleanup has the qualified lease's separate bounded proof.
// No concurrent Dispose, no uncontained fallback, no process budget claim.
internal enum WorkerOutcome { Completed, Cancelled, TimedOut, LaunchFailed, Busy, RecoveryPending, RootExitedWithDescendants }
internal sealed record WorkerObservation(WorkerOutcome Outcome, uint? ExitCode, int? Pid,
    uint ActiveBeforeStop, long ElapsedMilliseconds, WorkerResourceObservation? Resources = null);

internal static class WorkerLifecycle
{
    public static WorkerObservation Run(string key, string executable, string arguments, TimeSpan executionLimit,
        CancellationToken cancellation, bool captureResources = false, Action<int>? beforeResumeForProbe = null)
    {
        if (executionLimit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(executionLimit));
        if (cancellation.IsCancellationRequested) return new(WorkerOutcome.Cancelled, null, null, 0, 0);
        WorkerOutcome outcome = WorkerOutcome.LaunchFailed;
        uint? exit = null;
        int? pid = null;
        uint active = 0;
        var watch = new Stopwatch();
        WorkerResourceObservation? resources = null;
        var admitted = Lease.TryAcquire(key, out var decision);
        if (admitted is null)
        {
            var refused = decision switch
            {
                "BUSY" => WorkerOutcome.Busy,
                "RECOVERY_PENDING" => WorkerOutcome.RecoveryPending,
                _ => throw new InvalidOperationException("WORKER_ADMISSION_" + decision)
            };
            return new(refused, null, null, 0, 0);
        }
        using (var lease = admitted)
        {
            if (cancellation.IsCancellationRequested)
                outcome = WorkerOutcome.Cancelled;
            else
            {
                using var observer = captureResources ? new WorkerResourceObserver(key) : null;
                using var root = new RootTerminalObserver();
                if (observer is not null)
                {
                    if (lease.ActiveProcesses != 0) throw new InvalidOperationException("RESOURCE_JOB_NOT_EMPTY");
                    observer.ConfigurePrototypeLimit();
                }
                try { pid = lease.Start(executable, arguments, id => { root.BeforeResume(id); observer?.BeforeResume(id); beforeResumeForProbe?.Invoke(id); }); }
                catch (Win32Exception) when (!captureResources) { outcome = WorkerOutcome.LaunchFailed; }
                if (pid.HasValue)
                {
                    watch.Start();
                    long? rootTerminalAt = null;
                    while (true)
                    {
                        active = lease.ActiveProcesses;
                        if (cancellation.IsCancellationRequested) { outcome = WorkerOutcome.Cancelled; break; }
                        if (watch.Elapsed >= executionLimit) { outcome = WorkerOutcome.TimedOut; break; }
                        if (active == 0)
                        {
                            exit = lease.WaitWorkerTerminal(1000);
                            resources = observer?.ReadTerminalPeaks();
                            outcome = WorkerOutcome.Completed;
                            break;
                        }
                        // Root is signalled but a descendant may still own the job.
                        // Allow a bounded accounting-settle window; never publish while
                        // any member remains. Cancellation/deadline still win.
                        if (root.IsTerminal())
                        {
                            rootTerminalAt ??= watch.ElapsedMilliseconds;
                            if (watch.ElapsedMilliseconds - rootTerminalAt.Value >= 250)
                            {
                                active = lease.ActiveProcesses;
                                if (active != 0)
                                {
                                    exit = lease.WaitWorkerTerminal(1000); // exact B6 retained handle
                                    outcome = WorkerOutcome.RootExitedWithDescendants;
                                    break; // lease owner proves whole-tree termination before return
                                }
                            }
                        }
                        Thread.Sleep(20);
                    }
                }
            }
        }
        // Do not return any observation if disposal/terminal proof failed.
        // Cancellation wins over any completion already observed; UI publication needs its own atomic gate.
        if ((outcome == WorkerOutcome.Completed || outcome == WorkerOutcome.RootExitedWithDescendants) && cancellation.IsCancellationRequested)
        {
            outcome = WorkerOutcome.Cancelled;
            exit = null;
        }
        return new(outcome, exit, pid, active, watch.ElapsedMilliseconds, resources);
    }
}

// Observe the precise process opened while Lease.Start still owns its
// suspended, contained root. No PID reopening after resume, no kill/assign,
// no extra job ownership. The B6 retained handle remains terminal authority.
internal sealed class RootTerminalObserver : IDisposable
{
    private SafeProcessHandle? process;
    internal void BeforeResume(int pid)
    {
        if (process is not null) throw new InvalidOperationException("WORKER_ROOT_DUPLICATE");
        process = OpenProcess(0x00100000, false, checked((uint)pid)); // SYNCHRONIZE only
        if (process.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error(), "WORKER_ROOT_OPEN");
        if (WaitForSingleObject(process, 0) != 258) throw new InvalidOperationException("WORKER_ROOT_NOT_LIVE");
    }
    internal bool IsTerminal()
    {
        if (process is null || process.IsInvalid) throw new InvalidOperationException("WORKER_ROOT_MISSING");
        return WaitForSingleObject(process, 0) switch
        {
            0 => true,
            258 => false,
            _ => throw new Win32Exception(Marshal.GetLastWin32Error(), "WORKER_ROOT_WAIT")
        };
    }
    public void Dispose() => process?.Dispose();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(SafeProcessHandle handle, uint milliseconds);
}
