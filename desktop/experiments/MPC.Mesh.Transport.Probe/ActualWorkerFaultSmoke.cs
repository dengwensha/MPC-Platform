using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

internal static partial class Program
{
    private static void ActualWorkerFaultSmoke(string prismPath)
    {
        string normal = Path.Combine(AppContext.BaseDirectory, "worker", "MPC.Mesh.Worker.Probe.exe");
        string fault = Path.Combine(AppContext.BaseDirectory, "mesh-fault-worker", "MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(normal) && File.Exists(fault), "ACTUAL_FAULT_APPHOST");
        // Inspect actual staged assembly metadata; no execution or reflection load needed.
        Require(!HasFaultType(normal) && HasFaultType(fault), "ACTUAL_FAULT_BUILD_ISOLATION");
        byte[] source = File.ReadAllBytes(prismPath);

        Case("normal-mode-denied", normal, "--probe-lifecycle-timeout");
        Console.WriteLine("MESH_ACTUAL_FAULT_ISOLATION_PASS normal_type=0 test_type=1 normal_mode_denied=1");
        Case("crash", fault, "--probe-lifecycle-crash");
        Recover("crash");
        Case("timeout", fault, "--probe-lifecycle-timeout");
        Recover("timeout");
        Console.WriteLine("MESH_ACTUAL_WORKER_FAULT_MATRIX_PASS crash=1 timeout=1 escape_denied=2 busy=1 recovery=2");

        static bool HasFaultType(string exe)
        {
            using var file = File.OpenRead(Path.ChangeExtension(exe, ".dll"));
            using var pe = new PEReader(file);
            var md = pe.GetMetadataReader();
            return md.TypeDefinitions.Any(handle => md.GetString(md.GetTypeDefinition(handle).Name) == "WorkerLifecycleFaultProbe");
        }

        void Case(string label, string executable, string mode)
        {
            string dir = Directory.CreateTempSubdirectory("mpc-actual-worker-fault-").FullName;
            string? other = null;
            bool cleanup = true;
            Task? observer = null;
            try
            {
                Stage(dir);
                if (label == "timeout")
                {
                    other = Directory.CreateTempSubdirectory("mpc-actual-worker-busy-").FullName;
                    Stage(other);
                    string competitorDir = other;
                    observer = Task.Run(() =>
                    {
                        string marker = Path.Combine(dir, "worker.ready");
                        var watch = Stopwatch.StartNew();
                        while (!File.Exists(marker))
                        {
                            if (watch.Elapsed >= TimeSpan.FromSeconds(12)) throw new TimeoutException("ACTUAL_BUSY_READY");
                            Thread.Sleep(20);
                        }
                        var busy = WorkerLifecycle.Run(AdmissionKey, fault, Argument(competitorDir),
                            TimeSpan.FromSeconds(5), CancellationToken.None, captureResources: true);
                        Require(busy.Outcome == WorkerOutcome.Busy && busy.Pid is null && busy.ExitCode is null &&
                            Unpublished(competitorDir), "ACTUAL_BUSY");
                        Console.WriteLine("MESH_ACTUAL_WORKER_BUSY_PASS launched=0 unpublished=1");
                    });
                }
                cleanup = false;
                var observed = WorkerLifecycle.Run(AdmissionKey, executable, Argument(dir) + " " + mode,
                    TimeSpan.FromSeconds(label == "timeout" ? 15 : 25), CancellationToken.None, captureResources: true);
                cleanup = true; // only after qualified owner terminal/whole-tree proof
                observer?.GetAwaiter().GetResult();
                Require(observed.Pid.HasValue && observed.Pid.Value != Environment.ProcessId && Unpublished(dir),
                    "ACTUAL_UNPUBLISHED");
                Require(!File.Exists(Path.Combine(dir, "worker.completed")) &&
                    !File.Exists(Path.Combine(dir, "child.completed")), "ACTUAL_NO_COMPLETION");
                if (label == "normal-mode-denied")
                {
                    Require(observed.Outcome == WorkerOutcome.Completed && observed.ExitCode == 4 &&
                        !File.Exists(Path.Combine(dir, "worker.ready")) && !File.Exists(Path.Combine(dir, "child.ready")),
                        "ACTUAL_NORMAL_MODE_DENIED");
                    WorkerMemoryPolicy.RequireAccepted(observed.Resources);
                }
                else
                {
                    var marker = File.ReadAllText(Path.Combine(dir, "worker.ready")).Split('|');
                    Require(marker.Length == 3 && int.Parse(marker[0]) == observed.Pid.GetValueOrDefault() &&
                        int.Parse(marker[1]) != int.Parse(marker[0]) && int.Parse(marker[1]) > 0 &&
                        marker[2] == "5" && File.ReadAllText(Path.Combine(dir, "child.ready")) == marker[1],
                        "ACTUAL_WORKER_TREE");
                    if (label == "crash")
                        Require(observed.Outcome == WorkerOutcome.RootExitedWithDescendants && observed.ActiveBeforeStop >= 1 &&
                            observed.ExitCode is uint exit && exit is not (0 or 2 or 3 or 4 or 6 or 7) &&
                            observed.ElapsedMilliseconds < 25000, "ACTUAL_WORKER_CRASH");
                    else
                        Require(observed.Outcome == WorkerOutcome.TimedOut && observed.ActiveBeforeStop >= 2 &&
                            observed.ExitCode is null && observed.ElapsedMilliseconds >= 15000 &&
                            other is not null && Unpublished(other), "ACTUAL_WORKER_TIMEOUT");
                    Console.WriteLine($"MESH_ACTUAL_WORKER_BREAKAWAY_PASS case={label} error=5");
                }
                ProveReadmission();
                if (label == "crash")
                    Console.WriteLine($"MESH_ACTUAL_WORKER_CRASH_PASS exit={observed.ExitCode} active={observed.ActiveBeforeStop} terminal=1 unpublished=1 readmission=1");
                if (label == "timeout")
                    Console.WriteLine($"MESH_ACTUAL_WORKER_TIMEOUT_PASS elapsed_ms={observed.ElapsedMilliseconds} active={observed.ActiveBeforeStop} terminal=1 unpublished=1 readmission=1");
            }
            finally
            {
                try { observer?.GetAwaiter().GetResult(); }
                finally
                {
                    if (cleanup)
                    {
                        Clean(dir);
                        if (other is not null) Clean(other);
                    }
                }
            }
        }

        void Recover(string label)
        {
            string dir = Directory.CreateTempSubdirectory("mpc-actual-worker-recovery-").FullName;
            bool cleanup = true;
            try
            {
                var expected = Stage(dir);
                cleanup = false;
                // Same fault-enabled binary must still run the ordinary real T001 route.
                var observed = WorkerLifecycle.Run(AdmissionKey, fault, Argument(dir),
                    TimeSpan.FromSeconds(30), CancellationToken.None, captureResources: true);
                cleanup = true;
                Require(observed.Outcome == WorkerOutcome.Completed && observed.ExitCode == 0 &&
                    observed.Pid.HasValue && observed.Pid.Value != Environment.ProcessId, "ACTUAL_RECOVERY_TERMINAL");
                WorkerMemoryPolicy.RequireAccepted(observed.Resources);
                using var h = File.OpenRead(Path.Combine(dir, MeshResultEnvelope.ResultName));
                using var p = File.OpenRead(Path.Combine(dir, MeshResultEnvelope.PayloadName));
                var decoded = MeshResultEnvelope.Read(h, p, expected, 0, true, true, false);
                Require(decoded.Status == MeshResultStatus.Success && decoded.Payload is { } mesh &&
                    mesh.Mesh.TriangleCount == 12 &&
                    mesh.ContentSha256 == "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3",
                    "ACTUAL_RECOVERY_CONTENT");
                ProveReadmission();
                Console.WriteLine($"MESH_ACTUAL_WORKER_RECOVERY_PASS case={label} triangles=12 terminal=1 readmission=1");
            }
            finally { if (cleanup) Clean(dir); }
        }

        ExpectedMeshRequest Stage(string dir)
        {
            using var input = new MemoryStream(source, writable: false);
            return MeshRequestStaging.Stage(dir, input, Guid.NewGuid(), BoundedMeshPayload.MaxBytes);
        }
        static string Argument(string dir)
        {
            Require(!dir.Contains('"') && !dir.EndsWith('\\'), "ACTUAL_ARGUMENT");
            return "\"" + dir + "\"";
        }
        static bool Unpublished(string dir) => !File.Exists(Path.Combine(dir, MeshResultEnvelope.ResultName)) &&
            !File.Exists(Path.Combine(dir, MeshResultEnvelope.PayloadName)) &&
            !File.Exists(Path.Combine(dir, ParametricWorkerStaging.ResultName)) &&
            !File.Exists(Path.Combine(dir, ParametricWorkerStaging.PayloadName)) &&
            !File.Exists(Path.Combine(dir, ParametricFailureEnvelope.FileName));
        static void Clean(string dir)
        {
            foreach (string name in new[] { MeshRequestStaging.HeaderName, MeshRequestStaging.SourceName,
                MeshResultEnvelope.ResultName, MeshResultEnvelope.PayloadName,
                "worker.ready", "worker.ready.tmp", "worker.completed", "worker.completed.tmp",
                "child.ready", "child.ready.tmp", "child.completed", "child.completed.tmp" })
                File.Delete(Path.Combine(dir, name));
            Directory.Delete(dir);
            Require(!Directory.Exists(dir), "ACTUAL_STAGING_LEAK");
        }
    }
}
