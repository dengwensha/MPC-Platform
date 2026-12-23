using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using static MeshPayloadWriter;

// Trusted golden-fixture format sizing only. This is not an untrusted wire decoder.
internal static partial class Program
{
    private const int Repeats = 3;
    private sealed record Measurement(byte[] Bytes, double MedianMs, long MedianAllocatedBytes);

    private static int Main(string[] args)
    {
        if (args.Length is not (2 or 3)) throw new ArgumentException("Expected T001 and T002 fixture paths, optionally T003.");
        Run(args[0], "T001", 12, "31F929F53E53A321399BDF0E6691A0DA34B8DF12F55BC73AB6EFBA458555751B",
            "mpc.planar.legacy", "02AC48F5A3DC7F36CDF84B308FE84DDBD97A7F3500B02C158504ABEC56A603D3");
        Run(args[1], "T002", 99224, "AB1155D291C0C0284B76F80077471C44DB33DD3A593034DD036041A0525C0193",
            "mpc.sphere", null);
        BoundedPayloadAssertions.Complete();
        MeshEnvelopeAssertions.Complete();
        MeshRequestAssertions.Complete();
        ParametricEnvelopeAssertions.Verify();
        ParametricDiagnosticAssertions.Verify();
        ParametricSpherePayloadAssertions.Verify(args[1]);
        if (args.Length == 3) ParametricCylinderPayloadAssertions.Verify(args[2]);
        ManagedLifecycleSmoke();
        ActualWorkerFaultSmoke(args[0]);
        ManagedWorkerSmoke(args[0], args[1]);
        ParametricSphereWorkerSmoke(args[1],args[0]);
        if (args.Length == 3) ParametricManagedWorkerSmoke(args[2], args[0]);
        ConicalWorkerAdmissionSmoke();
        ConicalWorkerTransportSmoke();
        Console.WriteLine("MESH_TRANSPORT_FORMAT_PROBE_PASS fixtures=2 encodings=2 comparisons=4");
        return 0;
    }

    private static void Run(string path, string name, int triangles, string source, string producer, string? content)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(file.Length is > 0 and <= 1048576, "FIXTURE_SIZE");
        Equal(Convert.ToHexString(SHA256.HashData(file)), source);
        file.Position = 0;
        var result = StepMeshPreviewService.CreateViewerFromStream(file);
        var preview = result.Preview ?? throw new InvalidOperationException(result.DiagnosticCode ?? "PREVIEW_FAILED");
        var mesh = preview.Mesh;
        var p = mesh.Provenance ?? throw new InvalidOperationException("PROVENANCE_REQUIRED");
        Equal(preview.SourceSha256, source);
        Equal(mesh.TriangleCount, triangles);
        Equal(p.ProducerId, producer);
        var fingerprint = StepMeshContentFingerprint.Compute(mesh);
        if (content is not null) Equal(fingerprint, content);
        var sample = CreateSample(preview, new Guid("b0677d94-1edf-4da2-b5b8-a8b3e05754f1"), fingerprint);
        Require(sample.Positions.Length <= MeshSnapshot.DensePrototypeMaxPositions &&
            sample.Normals.Length == sample.Positions.Length &&
            sample.Indices.Length == triangles * 3 && triangles <= MeshSnapshot.DensePrototypeMaxTriangles &&
            sample.FaceOrdinals.Length == triangles && sample.Faces.Length > 0 &&
            sample.Faces.Length <= triangles, "SAMPLE_COUNT");
        Require(sample.FaceOrdinals.All(i => i >= 0 && i < sample.Faces.Length) &&
            sample.FaceOrdinals.Distinct().Count() == sample.Faces.Length &&
            sample.Faces.Select(x => x.Ordinal).SequenceEqual(Enumerable.Range(0, sample.Faces.Length)),
            "SAMPLE_FACE_COVERAGE");
        Require(sample.Faces.All(f => f.CanonicalFaceId != Guid.Empty) &&
            sample.Faces.Select(f => f.CanonicalFaceId).Distinct().Count() == sample.Faces.Length &&
            sample.Faces.Select(f => f.SourceFaceId).Distinct(StringComparer.Ordinal).Count() == sample.Faces.Length,
            "SAMPLE_FACE_IDENTITY");
        var json = Measure(() => JsonSerializer.SerializeToUtf8Bytes(sample));
        var binary = Measure(() => WriteBinary(sample));
        // Round trip the trusted JSON generated here; no general JSON intake API.
        var jsonCopy = JsonSerializer.Deserialize<Sample>(json.Bytes) ?? throw new InvalidOperationException("JSON_ROUNDTRIP");
        Require(JsonSerializer.SerializeToUtf8Bytes(jsonCopy).AsSpan().SequenceEqual(json.Bytes), "JSON_ROUNDTRIP");
        // Read the generated binary against known expected values; no attacker-driven allocation.
        VerifyBinary(binary.Bytes, sample);
        BoundedPayloadAssertions.Verify(binary.Bytes, sample.Request, preview, fingerprint, name == "T001");
        MeshEnvelopeAssertions.Verify(binary.Bytes, sample.Request, preview, fingerprint, checked((int)file.Length), name == "T001");
        file.Position = 0;
        MeshRequestAssertions.Verify(file, sample.Request, source, name == "T001");
        long raw = 48L * sample.Positions.Length + 16L * triangles;
        long expected = 4L * 3 + 16L * 2 + 32L * 2 + StringBytes(sample.Root) + 4L * 2
            + 4L * 3 + StringBytes(sample.Provenance.Producer) + StringBytes(sample.Provenance.Version)
            + 1 + (sample.Provenance.Chord.HasValue ? 8 : 0) + 4L * 5 + raw
            + sample.Faces.Sum(f => 20L + StringBytes(f.SourceFaceId));
        Equal((long)binary.Bytes.Length, expected);
        Require(raw <= 5L * 1024 * 1024 && json.Bytes.Length > 0 && binary.Bytes.Length > 0, "SAMPLE_BUDGET");
        Equal(StepMeshContentFingerprint.Compute(mesh), fingerprint);
        Console.WriteLine(JsonSerializer.Serialize(new {
            result = "MESH_TRANSPORT_FORMAT_SAMPLE_PASS", fixture = name, source, content = fingerprint,
            positions = sample.Positions.Length, triangles, faces = sample.Faces.Length, rawArrayBytes = raw,
            binaryBytes = binary.Bytes.Length, jsonBytes = json.Bytes.Length,
            binaryEncodeMedianMs = binary.MedianMs, jsonEncodeMedianMs = json.MedianMs,
            binaryAllocatedMedianBytes = binary.MedianAllocatedBytes, jsonAllocatedMedianBytes = json.MedianAllocatedBytes,
            binarySha256 = Convert.ToHexString(SHA256.HashData(binary.Bytes)),
            jsonSha256 = Convert.ToHexString(SHA256.HashData(json.Bytes)), equivalentFields = true
        }));
    }

    private static Measurement Measure(Func<byte[]> encode)
    {
        var first = encode(); // warmup
        var ms = new double[Repeats];
        var allocated = new long[Repeats];
        for (int i = 0; i < Repeats; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            var bytes = encode();
            ms[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            allocated[i] = GC.GetAllocatedBytesForCurrentThread() - before;
            Require(bytes.AsSpan().SequenceEqual(first), "ENCODING_NONDETERMINISTIC");
        }
        Array.Sort(ms); Array.Sort(allocated);
        return new(first, ms[Repeats / 2], allocated[Repeats / 2]);
    }

    private static void VerifyBinary(byte[] bytes, Sample s)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        using var r = new BinaryReader(stream, Encoding.UTF8);
        Equal(r.ReadInt32(), s.Schema); Equal(r.ReadInt32(), s.MeshFormat); Equal(r.ReadInt32(), s.ContentVersion);
        Equal(new Guid(r.ReadBytes(16)), s.Request); Equal(new Guid(r.ReadBytes(16)), s.Revision);
        Equal(Convert.ToHexString(r.ReadBytes(32)), s.SourceSha256); Equal(Convert.ToHexString(r.ReadBytes(32)), s.ContentSha256);
        CheckText(r, s.Root); Equal(r.ReadInt32(), s.Unit); Equal(r.ReadInt32(), s.Frame);
        Equal(r.ReadInt32(), s.Provenance.Schema); CheckText(r, s.Provenance.Producer); CheckText(r, s.Provenance.Version);
        Equal(r.ReadInt32(), s.Provenance.Normal); Equal(r.ReadInt32(), s.Provenance.Deviation);
        Equal(r.ReadByte(), s.Provenance.Chord.HasValue ? (byte)1 : (byte)0);
        if (s.Provenance.Chord is double chord) CheckDouble(r, chord);
        CheckPoints(r, s.Positions); CheckPoints(r, s.Normals); CheckInts(r, s.Indices); CheckInts(r, s.FaceOrdinals);
        Equal(r.ReadInt32(), s.Faces.Length);
        foreach (var f in s.Faces) { Equal(r.ReadInt32(), f.Ordinal); Equal(new Guid(r.ReadBytes(16)), f.CanonicalFaceId); CheckText(r, f.SourceFaceId); }
        Equal(stream.Position, stream.Length);
    }
    private static void CheckText(BinaryReader r, string expected)
    {
        byte[] utf8 = Encoding.UTF8.GetBytes(expected);
        Equal(r.ReadInt32(), utf8.Length);
        Require(r.ReadBytes(utf8.Length).AsSpan().SequenceEqual(utf8), "BINARY_TEXT");
    }
    private static void CheckDouble(BinaryReader r, double expected) =>
        Equal(BitConverter.DoubleToInt64Bits(r.ReadDouble()), BitConverter.DoubleToInt64Bits(expected));
    private static void CheckPoints(BinaryReader r, MeshPoint[] expected)
    {
        Equal(r.ReadInt32(), expected.Length);
        foreach (var p in expected) { CheckDouble(r, p.X); CheckDouble(r, p.Y); CheckDouble(r, p.Z); }
    }
    private static void CheckInts(BinaryReader r, int[] expected)
    {
        Equal(r.ReadInt32(), expected.Length);
        foreach (int i in expected) Equal(r.ReadInt32(), i);
    }
    private static void Require(bool condition, string code)
    {
        if (!condition) throw new InvalidOperationException(code);
    }
    private static void Equal<T>(T actual, T expected)
    {
        if (!EqualityComparer<T>.Default.Equals(actual, expected))
            throw new InvalidOperationException("TRANSPORT_FORMAT_MISMATCH");
    }
}
