using System.Text;
using B6P3.Library;

// Test-only executable mode: no native backend, no UI or production Worker.
// The exact same qualified B6 lease is used by the parent, never a Process.Start fallback.
internal static partial class Program
{
    private const string ResultName = MeshResultEnvelope.ResultName;
    private const string PayloadName = MeshResultEnvelope.PayloadName;
    // Construct a fixed typed GUID and let .NET format the canonical 32-digit key.
    private static readonly string AdmissionKey =
        new Guid(0x5e289348, unchecked((short)0xfbd3), 0x4d61, 0x89, 0xba, 0x3d, 0x75, 0x6f, 0xc3, 0xef, 0xcd).ToString("N");
    private static void ManagedWorkerSmoke(string prismPath, string spherePath)
    {
        Require(OperatingSystem.IsWindows() && Environment.Is64BitProcess, "WORKER_TEST_PLATFORM");
        string executable = Path.Combine(AppContext.BaseDirectory, "worker", "MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable), "WORKER_APPHOST_MISSING");
        byte[] prism = File.ReadAllBytes(prismPath), sphere = File.ReadAllBytes(spherePath);
        Case("prism", prism, 12, "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3", 0);
        Case("sphere", sphere, 99224, "2A9A9133135CF698C4665D171217F35B12626F94D9C10D02459E39CC8C6580B3", 0);
        byte[] unpinned = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(sphere)
            .Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal));
        Require(!sphere.AsSpan().SequenceEqual(unpinned), "WORKER_REJECTION_FIXTURE");
        Case("unsupported", unpinned, 0, null, 0);
        Case("corrupt-source", prism, 0, null, 2, corrupt: true);
        Case("payload-budget", prism, 0, null, 3, budget: 1);
        Console.WriteLine("MESH_MANAGED_WORKER_SMOKE_PASS success=2 rejected=1 failed=2 terminal=5 cleanup=5");

        void Case(string label, byte[] data, int triangles, string? content, uint expectedExit,
            bool corrupt = false, int budget = BoundedMeshPayload.MaxBytes)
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
                uint exit;
                int pid;
                using (var lease = Lease.TryAcquire(AdmissionKey, out var decision)
                    ?? throw new InvalidOperationException("WORKER_ADMISSION_" + decision))
                {
                    pid = lease.Start(executable, "\"" + dir + "\"");
                    Require(pid != Environment.ProcessId, "WORKER_NOT_SEPARATE");
                    exit = lease.WaitWorkerTerminal(30000);
                    lease.WaitEmpty(5000);
                    Require(lease.ActiveProcesses == 0, "WORKER_TREE_NOT_EMPTY");
                }
                // Lease disposal confirms retained process and job handles are closed, admission released.
                cleanupAllowed = true;
                Equal(exit, expectedExit);
                string header = Path.Combine(dir, ResultName), body = Path.Combine(dir, PayloadName);
                if (exit != 0)
                {
                    Require(!File.Exists(header) && !File.Exists(body), "WORKER_FAILED_PUBLICATION");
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
                Console.WriteLine($"MESH_MANAGED_WORKER_CASE_PASS case={label} triangles={triangles} exit={exit} terminal=1 pid={pid}");
            }
            finally
            {
                // If terminal cleanup cannot be proven, retain staging for recovery rather than delete live files.
                if (cleanupAllowed)
                {
                    foreach (string name in new[] { MeshRequestStaging.HeaderName, MeshRequestStaging.SourceName,
                        ResultName, PayloadName }) File.Delete(Path.Combine(dir, name));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir), "WORKER_STAGING_LEAK");
                }
            }
        }
    }
}
