using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MPC.Application.Step;
using MPC.Connectors.Results;
using MPC.Connectors.Step.Parsing;
using MPC.Connectors.Step.Readers;
using MPC.Connectors.Step.Semantics;
using MPC.Connectors.Step.Validation;
using MPC.Geometry.Primitives;
using MPC.Mapping;
using MPC.Mapping.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.Application.Tests.Step;

// TEST ONLY: exercise the existing guarded mapping components on one private
// capture. This is not a second public import service or a production handoff.
public sealed class GuardedCanonicalGeometryProbeTests
{
    private static string GoldenPath => Path.Combine(AppContext.BaseDirectory,
        "TestData", "Step", "Golden", "T001_PRISM.step");

    private static readonly string[] ExpectedFaces = ["#8", "#30", "#62", "#76", "#143", "#174"];

    [Fact]
    public void T001_ProducesCanonicalGeometryAndExactSourceFaceCoverage()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        ProbeResult result = Extract(bytes);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), result.Fingerprint);
        Assert.Equal("#63", result.Root);
        Assert.Equal(6, result.Assembly.Topology.Faces.Count);
        Assert.Equal(6, result.Assembly.Topology.Loops.Count);
        Assert.Equal(12, result.Assembly.Topology.Edges.Count);
        Assert.Equal(8, result.Assembly.Topology.Vertices.Count);
        Assert.True(result.Assembly.Solid.OuterShell.IsClosed);
        Assert.Empty(result.Assembly.Solid.InnerShells);
        Assert.Equal(ExpectedFaces.OrderBy(id => id, StringComparer.Ordinal),
            result.SourceFaces.Keys.OrderBy(id => id, StringComparer.Ordinal));
        foreach (Face face in result.Assembly.Solid.OuterShell.Faces)
        {
            Assert.Single(result.SourceFaces.Values, mapped => ReferenceEquals(mapped, face));
            Assert.IsType<Plane3D>(face.Surface);
            Assert.Empty(face.InnerLoopUses);
            Assert.Equal(4, face.OuterLoop.EdgeUses.Count);
            Assert.All(face.OuterLoop.EdgeUses, use => Assert.IsType<Line3D>(use.Edge.Curve));
        }
        var vertices = result.Assembly.Topology.Vertices.Select(v => v.Position).ToArray();
        Assert.Equal(-50d, vertices.Min(p => p.X), 9);
        Assert.Equal(50d, vertices.Max(p => p.X), 9);
        Assert.Equal(-40d, vertices.Min(p => p.Y), 9);
        Assert.Equal(40d, vertices.Max(p => p.Y), 9);
        Assert.Equal(0d, vertices.Min(p => p.Z), 9);
        Assert.Equal(20d, vertices.Max(p => p.Z), 9);
        Assert.Throws<NotSupportedException>(() =>
        {
            _ = ((IDictionary<string, Face>)result.SourceFaces).Remove("#8");
        });

        // Public production import still exposes only the existing summary.
        StepImportResult legacy = new StepImportApplicationService().Execute(new StepImportRequest(GoldenPath));
        Assert.Equal(StepImportStatus.Succeeded, legacy.Status);
        Assert.Empty(legacy.Diagnostics);
        var summary = Assert.IsType<StepImportSummary>(legacy.Summary);
        Assert.Equal(result.Root, summary.SourceSolidEntityId);
        Assert.Equal(result.Assembly.Topology.Faces.Count, summary.FaceCount);
        Assert.Equal(result.Assembly.Topology.Edges.Count, summary.EdgeCount);
        Assert.Equal(result.Assembly.Topology.Vertices.Count, summary.VertexCount);
    }

    [Fact]
    public void RepeatedImportsKeepStepIdentityButNotCanonicalObjectIdentity()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        ProbeResult a = Extract(bytes);
        ProbeResult b = Extract(bytes);
        Assert.Equal(a.Fingerprint, b.Fingerprint);
        Assert.Equal(a.Root, b.Root);
        Assert.NotSame(a.Assembly.Solid, b.Assembly.Solid);
        foreach (string id in ExpectedFaces)
        {
            Assert.NotSame(a.SourceFaces[id], b.SourceFaces[id]);
            Assert.NotEqual(a.SourceFaces[id].Id, b.SourceFaces[id].Id);
        }
    }

    [Fact]
    public void CapturedBytesRemainAuthoritativeAfterOriginalChanges()
    {
        string directory = Directory.CreateTempSubdirectory("mpc-a07-test-").FullName;
        try
        {
            string path = Path.Combine(directory, "input.step");
            File.Copy(GoldenPath, path);
            byte[] captured = File.ReadAllBytes(path);
            string fingerprint = Convert.ToHexString(SHA256.HashData(captured));
            File.WriteAllText(path, ImportUnitPrecheckTests.Variant("metre"));
            var result = Extract(captured);
            Assert.Equal(fingerprint, result.Fingerprint);
            Assert.Equal("#63", result.Root);
            byte[] replaced = File.ReadAllBytes(path);
            Assert.NotEqual(fingerprint, Convert.ToHexString(SHA256.HashData(replaced)));
            Assert.Throws<InvalidDataException>(() => Extract(replaced));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Theory]
    [InlineData("metre")]
    [InlineData("inch")]
    [InlineData("degree")]
    [InlineData("missing-angle")]
    [InlineData("transformed")]
    [InlineData("two-reps")]
    public void UnsupportedBindingCannotReturnGeometry(string kind)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(ImportUnitPrecheckTests.Variant(kind));
        var failure = Assert.Throws<InvalidDataException>(() => Extract(bytes));
        Assert.StartsWith("STEP unit/context precheck: ", failure.Message);
        Assert.Contains("#63", failure.Message);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrMultipleSolidRootsCannotReturnGeometry(bool multiple)
    {
        string source = File.ReadAllText(GoldenPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        const string root = "#63 = MANIFOLD_SOLID_BREP";
        // Retain the original #63 references in the no-root control, changing
        // only its semantic entity type. The reader may reject earlier too.
        string changed = multiple
            ? source.Replace("ENDSEC;\nEND-ISO-10303-21;", "#900=MANIFOLD_SOLID_BREP('',#79);\nENDSEC;\nEND-ISO-10303-21;", StringComparison.Ordinal)
            : source.Replace(root, "#63 = UNREVIEWED_ROOT", StringComparison.Ordinal);
        Assert.NotEqual(source, changed);
        Assert.Throws<InvalidDataException>(() => Extract(Encoding.UTF8.GetBytes(changed)));
    }

    [Fact]
    public void MalformedSourceCannotReturnGeometry()
    {
        Assert.Throws<InvalidDataException>(() => Extract(Encoding.UTF8.GetBytes("not a STEP document")));
    }

    [Fact]
    public void T001_GuardedCanonicalSolidProducesMillimetreRenderMesh()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        ProbeResult result = Extract(bytes); // actual same-capture guard and assembly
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

        // Optional CI-owned output, never the production import result or
        // a trusted public transfer format. Write only after every assertion.
        string? directory = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            var evidence = new
            {
                SchemaVersion = 1, mesh.Revision, SourceSha256 = result.Fingerprint,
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
        ProbeResult a = Extract(lfBytes);
        ProbeResult b = Extract(crlfBytes);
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
        string[] SourceIds(ProbeResult result, SolidMeshResult mesh) =>
            mesh.CanonicalFaceIds.Select(id =>
                Assert.Single(result.SourceFaces, pair => pair.Value.Id == id).Key).ToArray();
        string[] ids = SourceIds(a, ma);
        Assert.Equal(ExpectedFaces.OrderBy(id => id, StringComparer.Ordinal), ids.OrderBy(id => id, StringComparer.Ordinal));
        Assert.Equal(ids, SourceIds(b, mb));
    }

    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;

    private sealed record ProbeResult(string Fingerprint, string Root,
        CanonicalTopologyAssemblyResult Assembly, IReadOnlyDictionary<string, Face> SourceFaces);

    private static ProbeResult Extract(byte[] captured)
    {
        // Fixture-only byte bound, not a product memory policy. Both header
        // and inventory use this same private capture, not a mutable path.
        if (captured.Length is 0 or > 1_048_576)
            throw new InvalidDataException("PROBE_CAPTURE_SIZE");
        byte[] owned = (byte[])captured.Clone();
        string fingerprint = Convert.ToHexString(SHA256.HashData(owned));
        string directory = Directory.CreateTempSubdirectory("mpc-a07-capture-").FullName;
        try
        {
            string path = Path.Combine(directory, "capture.step");
            File.WriteAllBytes(path, owned);
            using var stream = new MemoryStream(owned, writable: false);
            var data = new StepDataEntityReader(new StepDataInventoryValidator()).ReadCaptured(stream);
            if (data.Status == CadConnectorResultStatus.Failed || data.Value is not { } inventory)
                throw new InvalidDataException("PROBE_INVENTORY");
            var header = new StepHeaderReader().Read(path);
            if (header.Status == CadConnectorResultStatus.Failed || header.Value is not { } headerValue)
                throw new InvalidDataException("PROBE_HEADER");

            var reader = new StepSemanticEntityReader(new StepParameterParser(),
                StepSemanticHandlerCatalog.Create(new SwStepSignedToroidalCompatibilityPolicy(headerValue)));
            var entities = inventory.Entities.Select(record => reader.Read(record)).OfType<StepSemanticEntity>().ToArray();
            var roots = entities.OfType<StepManifoldSolidBrepEntity>().ToArray();
            if (roots.Length != 1 || roots[0].SourceEntityId is not { } rootId)
                throw new InvalidDataException("PROBE_ROOT");

            // The actual internal guard, on the same inventory and root.
            // No mapping occurs before admission.
            ImportUnitPrecheck.EnsureCompatible(inventory, rootId);
            var operation = StepCanonicalMappingOperation.Create(new StepSemanticEntityResolver(entities));
            var mapped = operation.Map(roots[0]);
            if (!mapped.IsSuccessful || mapped.Value is not { } solid)
                throw new InvalidDataException("PROBE_MAPPING");
            var assembled = new CanonicalTopologyAssembler().Assemble(solid);

            var sourceFaces = new Dictionary<string, Face>(StringComparer.Ordinal);
            var mappedFaces = new HashSet<Face>(ReferenceEqualityComparer.Instance);
            foreach (var entity in entities.OfType<StepAdvancedFaceEntity>())
            {
                if (entity.SourceEntityId is not { } id ||
                    !operation.FaceIdentities.TryGetFace(id, out Face? face) || face is null)
                    throw new InvalidDataException("PROBE_FACE_LINK");
                if (!sourceFaces.TryAdd(id, face) || !mappedFaces.Add(face))
                    throw new InvalidDataException("PROBE_FACE_DUPLICATE");
            }
            if (!mappedFaces.SetEquals(assembled.Topology.Faces) ||
                !mappedFaces.SetEquals(solid.OuterShell.Faces) || solid.InnerShells.Count != 0)
                throw new InvalidDataException("PROBE_FACE_COVERAGE");
            return new ProbeResult(fingerprint, rootId, assembled,
                new ReadOnlyDictionary<string, Face>(sourceFaces));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
