using System.Text;
using System.Security.Cryptography;
using System.Text.Json;
using B6P3.Library;

// Test-only executable mode: no native backend, no UI or production Worker.
// The exact same qualified B6 lease is used by the parent, never a Process.Start fallback.
internal static partial class Program
{
    private const string ResultName = MeshResultEnvelope.ResultName;
    private const string PayloadName = MeshResultEnvelope.PayloadName;
    // Construct a fixed typed GUID and let .NET format the canonical 32-digit key.
    internal static readonly string AdmissionKey =
        new Guid(0x5e289348, unchecked((short)0xfbd3), 0x4d61, 0x89, 0xba, 0x3d, 0x75, 0x6f, 0xc3, 0xef, 0xcd).ToString("N");
    private static void ManagedWorkerSmoke(string prismPath, string spherePath)
    {
        Require(OperatingSystem.IsWindows() && Environment.Is64BitProcess, "WORKER_TEST_PLATFORM");
        WorkerMemoryPolicy.VerifyBoundaries();
        string executable = Path.Combine(AppContext.BaseDirectory, "worker", "MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable), "WORKER_APPHOST_MISSING");
        byte[] prism = File.ReadAllBytes(prismPath), sphere = File.ReadAllBytes(spherePath);
        string workerHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable)));
        string dllHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.ChangeExtension(executable, ".dll"))));
        string runtimeConfigHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.ChangeExtension(executable, ".runtimeconfig.json"))));
        Console.WriteLine($"MESH_WORKER_RESOURCE_ENV parent_runtime={Environment.Version} os={Environment.OSVersion.Version} " +
            $"process64={Environment.Is64BitProcess} worker_sha256={workerHash} dll_sha256={dllHash} runtimeconfig_sha256={runtimeConfigHash}");
        Case("prism", prism, 12, "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3", 0);
        Case("sphere", sphere, 99224, "2A9A9133135CF698C4665D171217F35B12626F94D9C10D02459E39CC8C6580B3", 0);
        byte[] unpinned = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sphere)
            .Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal));
        Require(!sphere.AsSpan().SequenceEqual(unpinned), "WORKER_REJECTION_FIXTURE");
        Case("unsupported", unpinned, 0, null, 0);
        Case("corrupt-source", prism, 0, null, 2, corrupt: true);
        Case("payload-budget", prism, 0, null, 3, budget: 1);
        Console.WriteLine("MESH_MANAGED_WORKER_SMOKE_PASS success=2 rejected=1 failed=2 terminal=5 cleanup=5");
        for (int trial = 2; trial <= 3; trial++)
        {
            Case("prism", prism, 12, "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3", 0, trial: trial);
            Case("sphere", sphere, 99224, "2A9A9133135CF698C4665D171217F35B12626F94D9C10D02459E39CC8C6580B3", 0, trial: trial);
        }
        Console.WriteLine("MESH_WORKER_RESOURCE_CAPPED_PASS samples=9 prism=3 sphere=3 other=3 capped=1");
        Exhaustion("managed", "--probe-managed-oom", 6);
        Exhaustion("native", "--probe-native-commit", 0);
        Console.WriteLine("MESH_WORKER_MEMORY_EXHAUSTION_PASS denied=2 unpublished=2 readmission=2 recovery=2");

        void Exhaustion(string label, string mode, uint expectedExit)
        {
            Case(label, prism, 0, null, expectedExit, mode: mode, logResource: false);
            ProveReadmission();
            Case(label + "-recovery", prism, 12, "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3", 0, logResource: false);
            Console.WriteLine($"MESH_WORKER_MEMORY_RECOVERY_PASS case={label} triangles=12 terminal=1 readmission=1");
        }

        void Case(string label, byte[] data, int triangles, string? content, uint expectedExit,
            bool corrupt = false, int budget = BoundedMeshPayload.MaxBytes, int trial = 1,
            string? mode = null, bool logResource = true)
        {
            string dir = Directory.CreateTempSubdirectory("mpc-managed-worker-").FullName;
            bool cleanupAllowed = true;
            try
            {
                using var input = new MemoryStream(data, writable: false);
                var expected = MeshRequestStaging.Stage(dir, input, Guid.NewGuid(), budget);
                if (corrupt)
                {
                    var changed = (byte[])data.Clone(); changed[0] ^= 1;
                    File.WriteAllBytes(Path.Combine(dir, MeshRequestStaging.SourceName), changed);
                }
                Require(!dir.Contains('"') && !dir.EndsWith('\\'), "WORKER_ARGUMENT");
                cleanupAllowed = false;
                var observed = WorkerLifecycle.Run(AdmissionKey, executable, "\"" + dir + "\"" + (mode is null ? "" : " " + mode),
                    TimeSpan.FromSeconds(30), CancellationToken.None, captureResources: true);
                // The owner returns only after lease disposal proves terminal cleanup.
                cleanupAllowed = true;
                Require(observed.Outcome == WorkerOutcome.Completed && observed.Pid.HasValue &&
                    observed.Pid.GetValueOrDefault() != Environment.ProcessId && observed.ExitCode.HasValue,
                    "WORKER_LIFECYCLE_COMPLETION");
                uint exit = observed.ExitCode.GetValueOrDefault();
                int pid = observed.Pid.GetValueOrDefault();
                // Native Win32 codes are preserved instead of collapsing denial into generic failure.
                if (mode == "--probe-native-commit")
                    Require(exit is 8 or 1455 or 1816, "WORKER_NATIVE_COMMIT_NOT_DENIED");
                else Equal(exit, expectedExit);
                var resources = observed.Resources ?? throw new InvalidOperationException("RESOURCE_OBSERVATION_MISSING");
                string? resourceRejection = WorkerMemoryPolicy.Rejection(resources);
                if (mode is not null)
                    Console.WriteLine($"MESH_WORKER_MEMORY_DENIAL_OBSERVED case={label} exit={exit} " +
                        $"resident_peak={resources.ResidentPeakBytes} process_commit_peak={resources.ProcessCommitPeakBytes} " +
                        $"job_commit_peak={resources.JobCommitPeakBytes} commit_limit={resources.JobCommitLimitBytes} " +
                        $"policy={resourceRejection ?? "WITHIN_LIMITS"}");
                // A native denied request can also be rejected by the peak policy. This is
                // a negative-only observation, never authorization to decode or publish a result.
                // All other cases retain the exact normal result acceptance guard.
                if (!(mode == "--probe-native-commit" && exit != 0 && resourceRejection == "RESOURCE_JOB_COMMIT_LIMIT"))
                    WorkerMemoryPolicy.RequireAccepted(resources);
                string header = Path.Combine(dir, ResultName), body = Path.Combine(dir, PayloadName);
                if (exit != 0)
                {
                    Require(!File.Exists(header) && !File.Exists(body), "WORKER_FAILED_PUBLICATION");
                    if (mode == "--probe-native-commit") VerifyNativeAccounting(dir, exit);
                }
                else
                {
                    using var headerStream = File.OpenRead(header);
                    using var bodyStream = File.Exists(body) ? File.OpenRead(body) : null;
                    var decoded = MeshResultEnvelope.Read(headerStream, bodyStream, expected, checked((int)exit),
                        terminalConfirmed: true, current: true, cancelled: false);
                    if (triangles == 0)
                        Require(decoded.Status == MeshResultStatus.UnsupportedGeometry && decoded.Payload is null,
                            "WORKER_REJECTION_STATUS");
                    else
                        Require(decoded.Status == MeshResultStatus.Success && decoded.Payload is { } payload &&
                            payload.Mesh.TriangleCount == triangles && payload.ContentSha256 == content,
                            "WORKER_MESH_CONTENT");
                }
                if (logResource) Console.WriteLine("MESH_WORKER_RESOURCE_SAMPLE " + JsonSerializer.Serialize(new
                {
                    fixture = label, trial, pid, exit, triangles, source = expected.SourceSha256,
                    sourceBytes = expected.SourceBytes, elapsedMs = observed.ElapsedMilliseconds,
                    residentPeakBytes = resources.ResidentPeakBytes, jobCommitPeakBytes = resources.JobCommitPeakBytes,
                    processCommitPeakBytes = resources.ProcessCommitPeakBytes, jobCommitLimitBytes = resources.JobCommitLimitBytes,
                    residentLimitBytes = WorkerMemoryPolicy.ResidentLimitBytes
                }));
                if (mode is not null)
                    Console.WriteLine($"MESH_WORKER_MEMORY_DENIAL_PASS case={label} exit={exit} terminal=1 unpublished=1 " +
                        $"resident_peak={resources.ResidentPeakBytes} commit_peak={resources.JobCommitPeakBytes} commit_limit={resources.JobCommitLimitBytes} policy={resourceRejection ?? "WITHIN_LIMITS"}");
                if (logResource && trial == 1)
                    Console.WriteLine($"MESH_MANAGED_WORKER_CASE_PASS case={label} triangles={triangles} exit={exit} terminal=1 pid={pid}");
            }
            finally
            {
                // If terminal cleanup cannot be proven, retain staging for recovery rather than delete live files.
                if (cleanupAllowed)
                {
                    foreach (string name in new[] { MeshRequestStaging.HeaderName, MeshRequestStaging.SourceName,
                        ResultName, PayloadName, "native-commit-accounting.txt" }) File.Delete(Path.Combine(dir, name));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir), "WORKER_STAGING_LEAK");
                }
            }
        }
    }

    // Only the trusted fault harness reads this separate diagnostic, after terminal proof.
    private static void VerifyNativeAccounting(string directory, uint exit)
    {
        var path = Path.Combine(directory, "native-commit-accounting.txt");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(stream.Length is > 0 and <= 512, "NATIVE_ACCOUNTING_SIZE");
        using var reader = new StreamReader(stream);
        string[] fields = reader.ReadToEnd().Split(',');
        Require(fields.Length == 14, "NATIVE_ACCOUNTING_FIELDS");
        var v = new ulong[fields.Length];
        for (int i = 0; i < fields.Length; i++)
            Require(ulong.TryParse(fields[i], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out v[i]), "NATIVE_ACCOUNTING_NUMBER");
        ulong limit = WorkerMemoryPolicy.JobCommitLimitBytes;
        Require(v[0] == exit && v[4] is 8 or 1455 or 1816, "NATIVE_ACCOUNTING_DENIAL");
        Require(v[1] > 0 && v[2] > 0 && v[5] > 0 && v[6] > 0 &&
            v[3] >= Math.Max(v[1], v[2]) && v[7] >= Math.Max(v[5], v[6]), "NATIVE_ACCOUNTING_INVALID");
        Console.WriteLine($"MESH_NATIVE_ACCOUNTING_SAMPLE direct_exit={v[0]} direct_before={v[1]} direct_after={v[2]} " +
            $"direct_peak={v[3]} reserve_exit={v[4]} reserve_before={v[5]} reserve_after={v[6]} reserve_peak={v[7]} " +
            $"before_state={v[8]} before_region={v[9]} after_state={v[10]} after_region={v[11]} " +
            $"control_state={v[12]} control_region={v[13]} limit={limit}");
        Require(v[1] < limit && v[2] < limit && v[5] < limit && v[6] < limit, "NATIVE_CURRENT_COMMIT_LIMIT");
        Require(v[8] == 0x2000 && v[9] >= limit && v[10] == 0x2000 && v[11] >= limit &&
            v[12] == 0x1000 && v[13] >= 4096 && v[13] < limit, "NATIVE_REGION_STATE");
        Console.WriteLine("MESH_NATIVE_ACCOUNTING_PASS denied=2 current_below_limit=4 reserved_full=2 small_commit=1");
    }

}
