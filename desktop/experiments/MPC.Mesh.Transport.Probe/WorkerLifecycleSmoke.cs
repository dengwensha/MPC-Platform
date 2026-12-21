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

        void TreeCase(bool cancel)
        {
            string dir = Directory.CreateTempSubdirectory("mpc-lifecycle-tree-").FullName;
            string marker = Path.Combine(dir, "tree");
            bool cleanupProved = false;
            using var cts = new CancellationTokenSource();
            // Observer signals cancellation only after the existing synthetic two-member tree is alive.
            // It never touches the lease or calls Dispose.
            Task? observer = cancel ? Task.Run(() =>
            {
                var watch = Stopwatch.StartNew();
                while (!File.Exists(marker))
                {
                    if (watch.Elapsed >= TimeSpan.FromSeconds(15)) throw new TimeoutException("TREE_MARKER");
                    Thread.Sleep(20);
                }
                cts.Cancel();
            }) : null;

            try
            {
                Require(!dir.Contains('"') && !dir.EndsWith('\\') && !executable.Contains('"'), "LIFECYCLE_ARGUMENT");
                var observed = WorkerLifecycle.Run(AdmissionKey, executable,
                    "worker \"" + dir + "\" \"" + executable + "\"",
                    TimeSpan.FromSeconds(cancel ? 20 : 8), cts.Token);
                cleanupProved = true;
                observer?.GetAwaiter().GetResult();
                Require(observed.Outcome == (cancel ? WorkerOutcome.Cancelled : WorkerOutcome.TimedOut) &&
                    observed.Pid.HasValue && observed.ExitCode is null && observed.ActiveBeforeStop >= 2,
                    "LIFECYCLE_TREE_ABORT");
                string[] ids = File.ReadAllText(marker).Split('|');
                Require(ids.Length == 3 && int.Parse(ids[0]) == observed.Pid.GetValueOrDefault() &&
                    int.Parse(ids[1]) != int.Parse(ids[0]) &&
                    !File.Exists(Path.Combine(dir, "worker-completed")) &&
                    !File.Exists(Path.Combine(dir, "grandchild-completed")), "LIFECYCLE_TREE_PROOF");
                ProveReadmission();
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
