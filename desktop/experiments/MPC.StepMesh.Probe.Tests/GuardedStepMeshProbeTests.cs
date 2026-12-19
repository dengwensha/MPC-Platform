using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using MPC.Topology.Primitives;
using MPC.Application.Step;

namespace MPC.StepMesh.Probe.Tests;

// Experiment-only .NET 10 consumer of the bounded Application preview boundary.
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
        StepCanonicalGeometryPreview result = Extract(bytes); // actual same-capture guard and assembly
        var produced = PlanarSolidTessellator.Create(result.Assembly.Solid, Guid.NewGuid());
        MeshSnapshot raw = produced.Mesh;
        Assert.Equal(MeshLengthUnit.UnitlessSynthetic, raw.Unit);
        // The synthetic algorithm did not change coordinates. Only this
        // fixture test, after the actual mm/rad admission guard, binds mm
        // metadata to the validated source. No general unit converter.
        var mesh = new MeshSnapshot(raw.Revision, MeshLengthUnit.Millimetre, raw.Frame,
            raw.Positions.ToArray(), raw.TriangleIndices.ToArray(),
            raw.Normals.ToArray(), raw.FaceIndices.ToArray());
        Assert.Equal(MeshCoordinateFrame.RightHandedZUp, mesh.Frame);
        Assert.Equal(24, mesh.Positions.Count);
        Assert.Equal(24, mesh.Normals.Count);
        Assert.Equal(12, mesh.TriangleCount);
        Assert.Equal(36, mesh.TriangleIndices.Count);
        Assert.Equal(12, mesh.FaceIndices.Count);
        Assert.Equal(6, produced.CanonicalFaceIds.Count);
        Assert.Equal(-50d, mesh.Bounds.Minimum.X, 9);
        Assert.Equal(-40d, mesh.Bounds.Minimum.Y, 9);
        Assert.Equal(0d, mesh.Bounds.Minimum.Z, 9);
        Assert.Equal(50d, mesh.Bounds.Maximum.X, 9);
        Assert.Equal(40d, mesh.Bounds.Maximum.Y, 9);
        Assert.Equal(20d, mesh.Bounds.Maximum.Z, 9);

        var identities = produced.CanonicalFaceIds.Select((id, ordinal) =>
        {
            var link = Assert.Single(result.SourceFaces, pair => pair.Value.Id == id);
            return new { Ordinal = ordinal, CanonicalFaceId = id, SourceFaceId = link.Key };
        }).ToArray();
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
        StepCanonicalGeometryPreview repeated = Extract(bytes);
        var repeatedRaw = PlanarSolidTessellator.Create(repeated.Assembly.Solid, Guid.NewGuid()).Mesh;
        var repeatedMesh = new MeshSnapshot(repeatedRaw.Revision, mesh.Unit, repeatedRaw.Frame,
            repeatedRaw.Positions.ToArray(), repeatedRaw.TriangleIndices.ToArray(),
            repeatedRaw.Normals.ToArray(), repeatedRaw.FaceIndices.ToArray());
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
            var evidence = new
            {
                SchemaVersion = 2, mesh.Revision, SourceSha256 = result.Fingerprint,
                MeshContentFingerprintVersion = StepMeshContentFingerprint.Version, MeshContentSha256 = contentHash,
                SourceRoot = result.Root, LengthUnit = mesh.Unit.ToString(), Frame = mesh.Frame.ToString(),
                mesh.Positions, mesh.TriangleIndices, mesh.Normals, mesh.FaceIndices,
                Faces = identities, mesh.Bounds, Area = area, SignedVolume = volume
            };
            string json = JsonSerializer.Serialize(evidence, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(Path.Combine(directory, "t001-step-mesh.json"), json);
        }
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

        var ma = PlanarSolidTessellator.Create(a.Assembly.Solid, Guid.NewGuid());
        var mb = PlanarSolidTessellator.Create(b.Assembly.Solid, Guid.NewGuid());
        Assert.Equal(12, ma.Mesh.TriangleCount);
        Assert.Equal(ma.Mesh.TriangleCount, mb.Mesh.TriangleCount);
        Assert.Equal(ma.Mesh.Positions.ToArray(), mb.Mesh.Positions.ToArray());
        Assert.Equal(ma.Mesh.TriangleIndices.ToArray(), mb.Mesh.TriangleIndices.ToArray());
        Assert.Equal(ma.Mesh.Normals.ToArray(), mb.Mesh.Normals.ToArray());
        Assert.Equal(ma.Mesh.FaceIndices.ToArray(), mb.Mesh.FaceIndices.ToArray());
        string[] SourceIds(StepCanonicalGeometryPreview result, SolidMeshResult mesh) =>
            mesh.CanonicalFaceIds.Select(id =>
                Assert.Single(result.SourceFaces, pair => pair.Value.Id == id).Key).ToArray();
        string[] ids = SourceIds(a, ma);
        Assert.Equal(ExpectedFaces.OrderBy(id => id, StringComparer.Ordinal), ids.OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(ids, SourceIds(b, mb));
        Assert.NotEqual(ma.Mesh.Revision, mb.Mesh.Revision);
        Assert.Equal(StepMeshContentFingerprint.Compute(ma.Mesh), StepMeshContentFingerprint.Compute(mb.Mesh));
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
