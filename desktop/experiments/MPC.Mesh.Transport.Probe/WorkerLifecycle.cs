using System.ComponentModel;
using System.Diagnostics;
using B6P3.Library;

// Single-owner, synchronous experimental controller. Caller must run off the UI thread.
// Deadline starts after launch; cleanup has the qualified lease's separate bounded proof.
// No concurrent Dispose, no uncontained fallback, no process budget claim.
internal enum WorkerOutcome { Completed, Cancelled, TimedOut, LaunchFailed }
internal sealed record WorkerObservation(WorkerOutcome Outcome, uint? ExitCode, int? Pid,
    uint ActiveBeforeStop, long ElapsedMilliseconds, WorkerResourceObservation? Resources = null);

internal static class WorkerLifecycle
{
    public static WorkerObservation Run(string key, string executable, string arguments, TimeSpan executionLimit,
        CancellationToken cancellation, bool captureResources = false)
    {
        if (executionLimit <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(executionLimit));
        if (cancellation.IsCancellationRequested) return new(WorkerOutcome.Cancelled, null, null, 0, 0);
        WorkerOutcome outcome = WorkerOutcome.LaunchFailed;
        uint? exit = null;
        int? pid = null;
        uint active = 0;
        var watch = new Stopwatch();
        WorkerResourceObservation? resources = null;
        using (var lease = Lease.TryAcquire(key, out var decision)
            ?? throw new InvalidOperationException("WORKER_ADMISSION_" + decision))
        {
            if (cancellation.IsCancellationRequested)
                outcome = WorkerOutcome.Cancelled;
            else
            {
                using var observer = captureResources ? new WorkerResourceObserver(key) : null;
                if (observer is not null)
                {
                    if (lease.ActiveProcesses != 0) throw new InvalidOperationException("RESOURCE_JOB_NOT_EMPTY");
                    observer.ConfigurePrototypeLimit();
                }
                try { pid = lease.Start(executable, arguments, observer is null ? null : observer.BeforeResume); }
                catch (Win32Exception) when (!captureResources) { outcome = WorkerOutcome.LaunchFailed; }
                if (pid.HasValue)
                {
                    watch.Start();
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
                        Thread.Sleep(20);
                    }
                }
            }
        }
        // Do not return any observation if disposal/terminal proof failed.
        // Cancellation wins over any completion already observed; UI publication needs its own atomic gate.
        if (outcome == WorkerOutcome.Completed && cancellation.IsCancellationRequested)
        {
            outcome = WorkerOutcome.Cancelled;
            exit = null;
        }
        return new(outcome, exit, pid, active, watch.ElapsedMilliseconds, resources);
    }
}
