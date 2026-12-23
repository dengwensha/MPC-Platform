using System.Diagnostics;
using B6P3.Library;

internal static partial class Program
{
    private static void ManagedLifecycleSmoke()
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "fault-worker", "B6P3.Client.exe");
        Require(File.Exists(executable), "LIFECYCLE_FAULT_APPHOST_MISSING");
        using (var pre = new CancellationTokenSource())
        {
            pre.Cancel();
            var observed = WorkerLifecycle.Run(AdmissionKey, executable, "quick-worker",
                TimeSpan.FromSeconds(5), pre.Token);
            Require(observed.Outcome == WorkerOutcome.Cancelled && observed.Pid is null &&
                observed.ExitCode is null, "LIFECYCLE_PRE_CANCEL");
            ProveReadmission();
            Console.WriteLine("MESH_WORKER_LIFECYCLE_CASE_PASS case=pre-cancel terminal=not-started");
        }

        string missingDir = Directory.CreateTempSubdirectory("mpc-launch-failure-").FullName;
        bool canDelete = false;
        try
        {
            var missing = WorkerLifecycle.Run(AdmissionKey, Path.Combine(missingDir, "missing.exe"), "",
                TimeSpan.FromSeconds(5), CancellationToken.None);
            Require(missing.Outcome == WorkerOutcome.LaunchFailed && missing.Pid is null &&
                missing.ExitCode is null, "LIFECYCLE_LAUNCH_FAILURE");
            canDelete = true;
            ProveReadmission();
            Console.WriteLine("MESH_WORKER_LIFECYCLE_CASE_PASS case=launch-failed terminal=not-started");
        }
        finally { if (canDelete) Directory.Delete(missingDir); }

        TreeCase(cancel: false);
        TreeCase(cancel: true);
        Console.WriteLine("MESH_WORKER_LIFECYCLE_PASS cases=4 aborted_trees=2 readmission=4");
        TreeCase(cancel: false, crash: true);
        RecoveryPendingCase();
        Console.WriteLine("MESH_WORKER_LIFECYCLE_HARDEN_PASS root_crash=1 busy=1 recovery_pending=1 escape_denied=3");

        void RecoveryPendingCase()
        {
            // An old job handle is the existing qualified B6 recovery test,
            // not permission to reuse the old job or launch unconstrained.
            using (var first = Lease.TryAcquire(AdmissionKey, out var admitted)
                ?? throw new InvalidOperationException("LIFECYCLE_RECOVERY_ADMISSION"))
            {
                Require(admitted == "ADMITTED" && first.ActiveProcesses == 0, "LIFECYCLE_RECOVERY_ADMITTED");
                using var old = Lease.HoldOldJobForTest(AdmissionKey);
                first.Dispose();
                var blocked = WorkerLifecycle.Run(AdmissionKey, executable, "quick-worker",
                    TimeSpan.FromSeconds(5), CancellationToken.None);
                Require(blocked.Outcome == WorkerOutcome.RecoveryPending && blocked.Pid is null &&
                    blocked.ExitCode is null, "LIFECYCLE_RECOVERY_PENDING");
            }
            ProveReadmission();
            Console.WriteLine("MESH_WORKER_RECOVERY_PENDING_PASS launched=0 readmission=1");
        }

        void TreeCase(bool cancel, bool crash = false)
        {
            string dir = Directory.CreateTempSubdirectory("mpc-lifecycle-tree-").FullName;
            string marker = Path.Combine(dir, "tree");
            bool cleanupProved = false;
            using var cts = new CancellationTokenSource();
            // Test observer uses only the existing synthetic B6 executable and marker.
            // It never touches the owner lease or calls Dispose.
            Task? observer = cancel || crash ? Task.Run(() =>
            {
                var watch = Stopwatch.StartNew();
                while (!File.Exists(marker))
                {
                    if (watch.Elapsed >= TimeSpan.FromSeconds(15)) throw new TimeoutException("TREE_MARKER");
                    Thread.Sleep(20);
                }
                if (crash)
                {
                    string[] ids = File.ReadAllText(marker).Split('|');
                    Require(ids.Length == 3 && int.Parse(ids[2]) == 5, "LIFECYCLE_CRASH_MARKER");
                    // Simulate abrupt root death only. The already-contained child remains
                    // alive; the owner, not this observer, must terminate/drain the job.
                    using var target = Process.GetProcessById(int.Parse(ids[0]));
                    Require(!target.HasExited &&
                        string.Equals(Path.GetFullPath(target.MainModule?.FileName ?? ""), Path.GetFullPath(executable),
                            StringComparison.OrdinalIgnoreCase), "LIFECYCLE_CRASH_TARGET");
                    target.Kill(entireProcessTree: false);
                    // The observer proves exit only; the lease owner retains the process handle
                    // and must prove the nonzero exit code below (LIFECYCLE_ROOT_CRASH).
                    Require(target.WaitForExit(5000), "LIFECYCLE_CRASH_EXIT");
                }
                else
                {
                    var busy = WorkerLifecycle.Run(AdmissionKey, executable, "quick-worker",
                        TimeSpan.FromSeconds(5), CancellationToken.None);
                    Require(busy.Outcome == WorkerOutcome.Busy && busy.Pid is null &&
                        busy.ExitCode is null, "LIFECYCLE_BUSY");
                    Console.WriteLine("MESH_WORKER_BUSY_PASS launched=0 active_owner=1");
                    cts.Cancel();
                }
            }) : null;

            try
            {
                Require(!dir.Contains('"') && !dir.EndsWith('\\') && !executable.Contains('"'), "LIFECYCLE_ARGUMENT");
                var observed = WorkerLifecycle.Run(AdmissionKey, executable,
                    "worker \"" + dir + "\" \"" + executable + "\"",
                    TimeSpan.FromSeconds(cancel || crash ? 20 : 8), cts.Token);
                cleanupProved = true;
                observer?.GetAwaiter().GetResult();
                if (crash)
                    Require(observed.Outcome == WorkerOutcome.RootExitedWithDescendants && observed.Pid.HasValue &&
                        observed.ExitCode.HasValue && observed.ExitCode.Value != 0 && observed.ActiveBeforeStop >= 1 &&
                        observed.ElapsedMilliseconds < 20000, "LIFECYCLE_ROOT_CRASH");
                else
                    Require(observed.Outcome == (cancel ? WorkerOutcome.Cancelled : WorkerOutcome.TimedOut) &&
                        observed.Pid.HasValue && observed.ExitCode is null && observed.ActiveBeforeStop >= 2,
                        "LIFECYCLE_TREE_ABORT");
                string[] ids = File.ReadAllText(marker).Split('|');
                Require(ids.Length == 3 && int.Parse(ids[0]) == observed.Pid.GetValueOrDefault() &&
                    int.Parse(ids[1]) != int.Parse(ids[0]) && int.Parse(ids[2]) == 5 &&
                    !File.Exists(Path.Combine(dir, "worker-completed")) &&
                    !File.Exists(Path.Combine(dir, "grandchild-completed")), "LIFECYCLE_TREE_PROOF");
                ProveReadmission();
                Console.WriteLine($"MESH_WORKER_BREAKAWAY_PASS case={(crash ? "crash" : cancel ? "cancel" : "timeout")} error=5");
                if (crash)
                    Console.WriteLine($"MESH_WORKER_ROOT_CRASH_PASS exit={observed.ExitCode} active={observed.ActiveBeforeStop} " +
                        $"elapsed_ms={observed.ElapsedMilliseconds} terminal=1 readmission=1");
                else
                    Console.WriteLine($"MESH_WORKER_LIFECYCLE_CASE_PASS case={(cancel ? "cancel" : "timeout")} " +
                        $"active={observed.ActiveBeforeStop} elapsed_ms={observed.ElapsedMilliseconds} terminal=1");
            }
            finally
            {
                // Wait bounded observer even on failure, then clean only after terminal proof.
                try { observer?.GetAwaiter().GetResult(); }
                finally
                {
                    if (cleanupProved)
                    {
                        foreach (string name in new[] { "tree", "tree.tmp", "worker-completed", "worker-completed.tmp",
                            "grandchild-completed", "grandchild-completed.tmp" })
                            File.Delete(Path.Combine(dir, name));
                        Directory.Delete(dir);
                    }
                }
            }
        }
    }

    private static void ProveReadmission()
    {
        using var lease = Lease.TryAcquire(AdmissionKey, out string decision)
            ?? throw new InvalidOperationException("LIFECYCLE_READMISSION_" + decision);
        Require(decision == "ADMITTED" && lease.ActiveProcesses == 0, "LIFECYCLE_READMISSION");
    }
}
