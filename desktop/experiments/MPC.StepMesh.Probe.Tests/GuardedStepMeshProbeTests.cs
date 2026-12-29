using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using MPC.Topology.Primitives;
using MPC.Application.Step;

namespace MPC.StepMesh.Probe.Tests;

// Independent geometric checks of the isolated mesh preview producer.
// No test assembly dependency or production friendship.
public sealed class GuardedStepMeshProbeTests
{
    private static string GoldenPath => Path.Combine(AppContext.BaseDirectory,
        "TestData", "Step", "Golden", "T001_PRISM.step");
    private static readonly string[] ExpectedFaces = ["#8", "#30", "#62", "#76", "#143", "#174"];

    [Fact]
    public void T001_GuardedCanonicalSolidProducesMillimetreRenderMesh()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        StepMeshPreview preview = Produce(bytes);
        // Independent canonical extraction for source-face geometry checks.
        StepCanonicalGeometryPreview result = Extract(bytes);
        MeshSnapshot mesh = preview.Mesh;
        Assert.Equal(result.Fingerprint, preview.SourceSha256);
        Assert.Equal(result.Root, preview.SourceRoot);
        Assert.Equal(MeshLengthUnit.Millimetre, mesh.Unit);
        Assert.Equal(MeshCoordinateFrame.RightHandedZUp, mesh.Frame);
        Assert.Equal(24, mesh.Positions.Count);
        Assert.Equal(24, mesh.Normals.Count);
        Assert.Equal(12, mesh.TriangleCount);
        Assert.Equal(36, mesh.TriangleIndices.Count);
        Assert.Equal(12, mesh.FaceIndices.Count);
        Assert.Equal(6, preview.Faces.Count);
        Assert.Equal(-50d, mesh.Bounds.Minimum.X, 9);
        Assert.Equal(-40d, mesh.Bounds.Minimum.Y, 9);
        Assert.Equal(0d, mesh.Bounds.Minimum.Z, 9);
        Assert.Equal(50d, mesh.Bounds.Maximum.X, 9);
        Assert.Equal(40d, mesh.Bounds.Maximum.Y, 9);
        Assert.Equal(20d, mesh.Bounds.Maximum.Z, 9);

        var identities = preview.Faces;
        Assert.Equal(Enumerable.Range(0, 6), identities.Select(row => row.Ordinal));
        Assert.Equal(6, identities.Select(row => row.CanonicalFaceId).Distinct().Count());
        Assert.All(identities, row => Assert.NotEqual(Guid.Empty, row.CanonicalFaceId));
        Assert.Equal(ExpectedFaces.OrderBy(id => id, StringComparer.Ordinal),
            identities.Select(row => row.SourceFaceId).OrderBy(id => id, StringComparer.Ordinal));
        foreach (var row in identities)
            Assert.Equal(2, mesh.FaceIndices.Count(i => i == row.Ordinal));

        double area = 0, volume = 0;
        var anchor = mesh.Positions[0];
        for (int i = 0; i < mesh.TriangleCount; i++)
        {
            int ai = mesh.TriangleIndices[3*i], bi = mesh.TriangleIndices[3*i+1], ci = mesh.TriangleIndices[3*i+2];
            var a = mesh.Positions[ai]; var b = mesh.Positions[bi]; var c = mesh.Positions[ci];
            var associatedFace = result.SourceFaces[identities[mesh.FaceIndices[i]].SourceFaceId];
            var faceVertices = associatedFace.OuterLoop.EdgeUses.Select(use => use.StartVertex.Position)
                .Select(point => new MeshPoint(point.X, point.Y, point.Z)).ToHashSet();
            Assert.Contains(a, faceVertices);
            Assert.Contains(b, faceVertices);
            Assert.Contains(c, faceVertices);
            var cross = Cross(Subtract(b, a), Subtract(c, a));
            var plane = Assert.IsType<Plane3D>(associatedFace.Surface);
            double sign = associatedFace.Orientation == FaceOrientation.Forward ? 1 : -1;
            var expectedNormal = new MeshPoint(sign*plane.Normal.X, sign*plane.Normal.Y, sign*plane.Normal.Z);
            Assert.Equal(expectedNormal, mesh.Normals[ai]);
            Assert.Equal(expectedNormal, mesh.Normals[bi]);
            Assert.Equal(expectedNormal, mesh.Normals[ci]);
            Assert.True(Dot(cross, expectedNormal) > 0);
            Assert.True(Dot(expectedNormal, Subtract(a, new MeshPoint(0,0,10))) > 0);
            area += Math.Sqrt(Dot(cross, cross)) / 2;
            volume += Dot(Subtract(a,anchor), Cross(Subtract(b,anchor), Subtract(c,anchor))) / 6;
        }
        Assert.Equal(23200d, area, 7);
        Assert.Equal(160000d, volume, 7);

        // Separate deterministic ordered-buffer identity from revision and transfer bytes.
        string contentHash = StepMeshContentFingerprint.Compute(mesh);
        var repeatedMesh = Produce(bytes).Mesh;
        Assert.NotEqual(mesh.Revision, repeatedMesh.Revision);
        Assert.Equal(contentHash, StepMeshContentFingerprint.Compute(repeatedMesh));
        var moved = new MeshSnapshot(Guid.NewGuid(), mesh.Unit, mesh.Frame,
            mesh.Positions.Select(p => new MeshPoint(p.X + 1d, p.Y, p.Z)).ToArray(),
            mesh.TriangleIndices.ToArray(), mesh.Normals.ToArray(), mesh.FaceIndices.ToArray());
        Assert.NotEqual(contentHash, StepMeshContentFingerprint.Compute(moved));
        var metre = new MeshSnapshot(mesh.Revision, MeshLengthUnit.Metre, mesh.Frame,
            mesh.Positions.ToArray(), mesh.TriangleIndices.ToArray(), mesh.Normals.ToArray(), mesh.FaceIndices.ToArray());
        Assert.NotEqual(contentHash, StepMeshContentFingerprint.Compute(metre));

        // Optional CI-owned output, never the production import result or
        // a trusted public transfer format. Write only after every assertion.
        string? directory = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            var provenance = Assert.IsType<MeshProvenance>(mesh.Provenance);
            var evidence = new
            {
                SchemaVersion = 3, mesh.Revision, SourceSha256 = preview.SourceSha256,
                MeshContentFingerprintVersion = StepMeshContentFingerprint.Version, MeshContentSha256 = contentHash,
                SourceRoot = preview.SourceRoot, LengthUnit = mesh.Unit.ToString(), Frame = mesh.Frame.ToString(),
                Provenance = new
                {
                    SchemaVersion = MeshProvenance.SchemaVersion, ProducerId = provenance.ProducerId,
                    provenance.ProducerVersion, NormalPolicy = provenance.NormalPolicy.ToString(),
                    SurfaceDeviationPolicy = provenance.SurfaceDeviationPolicy.ToString(),
                    provenance.MaximumChordalDeviationMillimetres
                },
                mesh.Positions, mesh.TriangleIndices, mesh.Normals, mesh.FaceIndices,
                Faces = identities, mesh.Bounds, Area = area, SignedVolume = volume
            };
            string json = JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(directory, "t001-step-mesh.json"), json);
        }
    }

    [Fact]
    public void SuccessfulViewerAndHeadlessRoutesCarryTheirActualProducerDeclarations()
    {
        static byte[] Fixture(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "TestData", "Step", "Golden", name + ".step"));

        static void Check(StepMeshPreviewResult result, string id, MeshNormalPolicy normal, double? chord)
        {
            Assert.True(result.Succeeded, result.DiagnosticCode);
            var preview = Assert.IsType<StepMeshPreview>(result.Preview);
            var p = Assert.IsType<MeshProvenance>(preview.Mesh.Provenance);
            Assert.Equal(id, p.ProducerId);
            Assert.Equal("1", p.ProducerVersion);
            Assert.Equal(normal, p.NormalPolicy);
            Assert.Equal(chord is null ? MeshSurfaceDeviationPolicy.PlanarNotApplicable :
                MeshSurfaceDeviationPolicy.BoundedChordal, p.SurfaceDeviationPolicy);
            Assert.Equal(chord, p.MaximumChordalDeviationMillimetres);
        }

        foreach (var (name, id, normal, chord) in new (string, string, MeshNormalPolicy, double?)[]
        {
            ("T001_PRISM", "mpc.planar.legacy", MeshNormalPolicy.Flat, null),
            ("T101_BASIC_POCKET", "mpc.planar.orthogonal", MeshNormalPolicy.Flat, null),
            ("T103_MULTIPLE_ISLANDS", "mpc.planar.orthogonal", MeshNormalPolicy.Flat, null),
            ("T003_CYLINDER", "mpc.cylinder", MeshNormalPolicy.Smooth, 0.01),
            ("T002_SPHERE", "mpc.sphere", MeshNormalPolicy.Smooth, 0.01)
        })
        {
            using var source = new MemoryStream(Fixture(name), writable: false);
            Check(StepMeshPreviewService.CreateViewerFromStream(source), id, normal, chord);
        }

        var prism = Fixture("T001_PRISM");
        var legacy = StepMeshPreviewService.Create(prism);
        Check(legacy, "mpc.planar.legacy", MeshNormalPolicy.Flat, null);
        Check(StepMeshPreviewService.CreateGeneralPlanarForProbe(prism), "mpc.planar.contour", MeshNormalPolicy.Flat, null);
        Check(StepMeshPreviewService.CreateOrthogonalForProbe(prism), "mpc.planar.orthogonal", MeshNormalPolicy.Flat, null);
        Check(StepMeshPreviewService.CreateCylinderForProbe(Fixture("T003_CYLINDER")), "mpc.cylinder", MeshNormalPolicy.Smooth, 0.01);
        Check(StepMeshPreviewService.CreateSphereForProbe(Fixture("T002_SPHERE")), "mpc.sphere", MeshNormalPolicy.Smooth, 0.01);

        // Adding a declaration does not change the v1 ordered-buffer identity.
        var mesh = Assert.IsType<StepMeshPreview>(legacy.Preview).Mesh;
        var untagged = new MeshSnapshot(mesh.Revision, mesh.Unit, mesh.Frame,
            mesh.Positions.ToArray(), mesh.TriangleIndices.ToArray(), mesh.Normals.ToArray(), mesh.FaceIndices.ToArray());
        Assert.Null(untagged.Provenance);
        Assert.Equal(StepMeshContentFingerprint.Compute(untagged), StepMeshContentFingerprint.Compute(mesh));
    }

    [Fact]
    public void T001_LineEndingsPreserveGuardedGeometry()
    {
        // Latin-1 is a byte-preserving view, not a STEP encoding assumption.
        // Change only line-ending bytes, never normalize the admitted source hash.
        string lf = Encoding.Latin1.GetString(File.ReadAllBytes(GoldenPath))
            .Replace("\r\n", "\n", StringComparison.Ordinal);
        Assert.DoesNotContain('\r', lf);
        byte[] lfBytes = Encoding.Latin1.GetBytes(lf);
        byte[] crlfBytes = Encoding.Latin1.GetBytes(lf.Replace("\n", "\r\n", StringComparison.Ordinal));
        StepCanonicalGeometryPreview a = Extract(lfBytes);
        StepCanonicalGeometryPreview b = Extract(crlfBytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(lfBytes)), a.Fingerprint);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(crlfBytes)), b.Fingerprint);
        Assert.NotEqual(a.Fingerprint, b.Fingerprint);
        Assert.Equal("#63", a.Root);
        Assert.Equal(a.Root, b.Root);
        Assert.Equal(6, a.Assembly.Topology.Faces.Count);
        Assert.Equal(a.Assembly.Topology.Faces.Count, b.Assembly.Topology.Faces.Count);
        Assert.Equal(12, a.Assembly.Topology.Edges.Count);
        Assert.Equal(a.Assembly.Topology.Edges.Count, b.Assembly.Topology.Edges.Count);
        Assert.Equal(8, a.Assembly.Topology.Vertices.Count);
        Assert.Equal(a.Assembly.Topology.Vertices.Count, b.Assembly.Topology.Vertices.Count);
        Assert.Equal(a.Assembly.Topology.Loops.Count, b.Assembly.Topology.Loops.Count);

        var ma = Produce(lfBytes);
        var mb = Produce(crlfBytes);
        Assert.Equal(a.Fingerprint, ma.SourceSha256);
        Assert.Equal(b.Fingerprint, mb.SourceSha256);
        Assert.Equal(a.Root, ma.SourceRoot);
        Assert.Equal(b.Root, mb.SourceRoot);
        Assert.Equal(12, ma.Mesh.TriangleCount);
        Assert.Equal(ma.Mesh.TriangleCount, mb.Mesh.TriangleCount);
        Assert.Equal(ma.Mesh.Positions.ToArray(), mb.Mesh.Positions.ToArray());
        Assert.Equal(ma.Mesh.TriangleIndices.ToArray(), mb.Mesh.TriangleIndices.ToArray());
        Assert.Equal(ma.Mesh.Normals.ToArray(), mb.Mesh.Normals.ToArray());
        Assert.Equal(ma.Mesh.FaceIndices.ToArray(), mb.Mesh.FaceIndices.ToArray());
        string[] ids = ma.Faces.Select(row => row.SourceFaceId).ToArray();
        Assert.Equal(ExpectedFaces.OrderBy(id => id, StringComparer.Ordinal), ids.OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(ids, mb.Faces.Select(row => row.SourceFaceId).ToArray());
        Assert.NotEqual(ma.Mesh.Revision, mb.Mesh.Revision);
        Assert.Equal(StepMeshContentFingerprint.Compute(ma.Mesh), StepMeshContentFingerprint.Compute(mb.Mesh));
    }

    [Fact]
    public void EmptyCaptureReturnsNoMesh()
    {
        var result = StepMeshPreviewService.Create(Array.Empty<byte>());
        Assert.False(result.Succeeded);
        Assert.Null(result.Preview);
        Assert.Equal("GEOMETRY_CAPTURE_SIZE", result.DiagnosticCode);
    }

    [Fact]
    public void CancelledCaptureThrowsWithoutReturningMesh()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        Assert.Throws<OperationCanceledException>(() =>
            StepMeshPreviewService.Create(bytes, cancellation.Token));
    }

    [Fact]
    public void StreamWithShortReadsProducesSameMeshAsCapturedBytes()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        using var stream = new FragmentedReadStream(bytes);
        var result = StepMeshPreviewService.CreateFromStream(stream);
        Assert.True(result.Succeeded, result.DiagnosticCode);
        Assert.Null(result.DiagnosticCode);
        var actual = Assert.IsType<StepMeshPreview>(result.Preview);
        var expected = Produce(bytes);
        Assert.Equal(expected.SourceSha256, actual.SourceSha256);
        Assert.Equal(expected.SourceRoot, actual.SourceRoot);
        Assert.Equal(expected.Faces.Select(face => face.SourceFaceId),
            actual.Faces.Select(face => face.SourceFaceId));
        Assert.Equal(StepMeshContentFingerprint.Compute(expected.Mesh),
            StepMeshContentFingerprint.Compute(actual.Mesh));
        Assert.True(stream.CanRead); // caller retains ownership
        Assert.Equal(bytes.Length, stream.BytesRead);
    }

    [Fact]
    public void OversizedStreamStopsAtFirstOverflowByte()
    {
        int limit = StepCanonicalGeometryPreviewService.MaxCaptureBytes;
        using var stream = new MemoryStream(new byte[limit + 64], writable: false);
        var result = StepMeshPreviewService.CreateFromStream(stream);
        Assert.False(result.Succeeded);
        Assert.Null(result.Preview);
        Assert.Equal("GEOMETRY_CAPTURE_SIZE", result.DiagnosticCode);
        Assert.Equal((long)limit + 1, stream.Position);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void EmptyStreamReturnsNoMesh()
    {
        using var stream = new MemoryStream();
        var result = StepMeshPreviewService.CreateFromStream(stream);
        Assert.False(result.Succeeded);
        Assert.Null(result.Preview);
        Assert.Equal("GEOMETRY_CAPTURE_SIZE", result.DiagnosticCode);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void StreamCancellationDuringCaptureStopsBeforeImport()
    {
        using var cancellation = new CancellationTokenSource();
        using var stream = new FragmentedReadStream(File.ReadAllBytes(GoldenPath),
            cancellation.Cancel);
        Assert.Throws<OperationCanceledException>(() =>
            StepMeshPreviewService.CreateFromStream(stream, cancellation.Token));
        Assert.Equal(7, stream.BytesRead);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void StreamIoFailurePropagatesInsteadOfReturningInputRejection()
    {
        using var stream = new FailingReadStream();
        Assert.Throws<IOException>(() => StepMeshPreviewService.CreateFromStream(stream));
        Assert.True(stream.CanRead);
    }

    private sealed class FragmentedReadStream(byte[] bytes, Action? afterRead = null)
        : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public int BytesRead { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, Math.Min(7, count));
            BytesRead += read;
            afterRead?.Invoke();
            return read;
        }
    }

    private sealed class FailingReadStream : MemoryStream
    {
        public override int Read(byte[] buffer, int offset, int count) =>
            throw new IOException("Injected read failure");
    }

    [Fact]
    public void T003CylinderReturnsControlledUnsupportedGeometryWithoutMesh() =>
        AssertUnsupportedGolden("T003_CYLINDER.step");

    [Fact]
    public void T101PocketReturnsControlledUnsupportedGeometryWithoutMesh() =>
        AssertUnsupportedGolden("T101_BASIC_POCKET.step");

    private static void AssertUnsupportedGolden(string fileName)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", "Step", "Golden", fileName);
        byte[] bytes = File.ReadAllBytes(path);
        // Prove this fixture reaches the tessellator, rather than treating
        // an unrelated early rejection as coverage of the unsupported path.
        var canonical = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(canonical.Succeeded, $"{fileName}: {canonical.DiagnosticCode}");
        Assert.NotNull(canonical.Geometry);
        using var source = File.OpenRead(path);
        var result = StepMeshPreviewService.CreateFromStream(source);
        Assert.False(result.Succeeded);
        Assert.Null(result.Preview);
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID", result.DiagnosticCode);
    }

    [Fact]
    public void TessellationRejectionPolicyCoversDeclaredInputRejectionsButNotInvariantFailures()
    {
        string directory = Path.Combine(AppContext.BaseDirectory, "SourceAudit");
        static string[] Codes(string source) => Regex.Matches(source, "\"((?:PLANAR|SOLID)_[A-Z_]+)\"")
            .Cast<Match>().Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal)
            .OrderBy(code => code, StringComparer.Ordinal).ToArray();
        string[] declared = Codes(File.ReadAllText(Path.Combine(directory, "PlanarFaceTessellator.cs.txt")) +
            File.ReadAllText(Path.Combine(directory, "PlanarSolidTessellator.cs.txt")));
        string service = File.ReadAllText(Path.Combine(directory, "StepMeshPreviewService.cs.txt"));
        // These two guard internal IDs supplied by the producer, not input
        // geometry; do not silently relabel invariant failures as user rejections.
        string[] invariants = ["PLANAR_ID", "SOLID_REVISION"];
        Assert.All(invariants, code => Assert.Contains(code, declared));
        var expected = declared.Except(invariants, StringComparer.Ordinal).OrderBy(code => code, StringComparer.Ordinal).ToArray();
        int start = service.IndexOf("private static bool IsKnownTessellationRejection", StringComparison.Ordinal);
        Assert.True(start >= 0);
        Assert.Equal(expected, Codes(service[start..]));

        var classifier = typeof(StepMeshPreviewService).GetMethod("IsKnownTessellationRejection",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(classifier);
        bool Classifies(ArgumentException error) =>
            Assert.IsType<bool>(classifier!.Invoke(null, [error]));
        Assert.All(expected, code => Assert.True(Classifies(new ArgumentException(code)), code));
        Assert.All(invariants, code => Assert.False(Classifies(new ArgumentException(code)), code));
        Assert.False(Classifies(new ArgumentException("UNEXPECTED_INTERNAL_FAILURE")));
        Assert.False(Classifies(new ArgumentNullException("source", "PLANAR_SURFACE")));
    }

    private static StepMeshPreview Produce(byte[] bytes)
    {
        var result = StepMeshPreviewService.Create(bytes);
        Assert.True(result.Succeeded, result.DiagnosticCode);
        Assert.Null(result.DiagnosticCode);
        return Assert.IsType<StepMeshPreview>(result.Preview);
    }

    private static StepCanonicalGeometryPreview Extract(byte[] bytes)
    {
        var result = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded, result.DiagnosticCode);
        Assert.Null(result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }

    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;

}
