using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Topology.Primitives;

namespace MPC.Application.Tests.Step;

// Tests exercise the internal Application service and its bounded preview boundary.
public sealed class GuardedCanonicalGeometryProbeTests
{
    private static string GoldenPath => Path.Combine(AppContext.BaseDirectory,
        "TestData", "Step", "Golden", "T001_PRISM.step");

    private static readonly string[] ExpectedFaces = ["#8", "#30", "#62", "#76", "#143", "#174"];

    [Fact]
    public void T001_ProducesCanonicalGeometryAndExactSourceFaceCoverage()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        GuardedCanonicalGeometry result = Extract(bytes);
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
        GuardedCanonicalGeometry a = Extract(bytes);
        GuardedCanonicalGeometry b = Extract(bytes);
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

    private static GuardedCanonicalGeometry Extract(byte[] captured) =>
        GuardedCanonicalGeometryService.ImportCaptured(captured);

    [Theory]
    [InlineData(0)]
    [InlineData(GuardedCanonicalGeometryService.MaxCaptureBytes + 1)]
    public void CaptureOutsidePrototypeBoundCannotReturnGeometry(int size)
    {
        Assert.Equal("GEOMETRY_CAPTURE_SIZE", Assert.Throws<InvalidDataException>(() =>
            GuardedCanonicalGeometryService.ImportCaptured(new byte[size])).Message);
    }

    [Fact]
    public void InventoryWithUnresolvedReferenceCannotReturnGeometry()
    {
        string source = File.ReadAllText(GoldenPath).Replace("\r\n", "\n", StringComparison.Ordinal);
        string changed = source.Replace("ENDSEC;\nEND-ISO-10303-21;",
            "#900=UNREVIEWED_ENTITY(#999999);\nENDSEC;\nEND-ISO-10303-21;", StringComparison.Ordinal);
        Assert.NotEqual(source, changed);
        Assert.Equal("GEOMETRY_INVENTORY", Assert.Throws<InvalidDataException>(() =>
            GuardedCanonicalGeometryService.ImportCaptured(Encoding.UTF8.GetBytes(changed))).Message);
    }

    [Fact]
    public void PreviewBoundary_SuccessOwnsGeometryAndNoDiagnostic()
    {
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        var result = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded);
        Assert.Null(result.DiagnosticCode);
        var geometry = Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), geometry.Fingerprint);
        Assert.Equal("#63", geometry.Root);
        Assert.Equal(6, geometry.SourceFaces.Count);
        Assert.Equal(6, geometry.Assembly.Topology.Faces.Count);
    }

    [Theory]
    [InlineData("empty", "GEOMETRY_CAPTURE_SIZE")]
    [InlineData("metre", "GEOMETRY_UNIT_CONTEXT")]
    [InlineData("malformed", "GEOMETRY_INVENTORY")]
    public void PreviewBoundary_RejectionNeverHasGeometry(string kind, string expectedCode)
    {
        byte[] bytes = kind switch
        {
            "empty" => [],
            "metre" => Encoding.UTF8.GetBytes(ImportUnitPrecheckTests.Variant("metre")),
            _ => Encoding.UTF8.GetBytes("not a STEP document")
        };
        var result = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.False(result.Succeeded);
        Assert.Null(result.Geometry);
        Assert.Equal(expectedCode, result.DiagnosticCode);
    }

    [Fact]
    public void PreviewBoundary_PreCancelledOperationPropagatesCancellation()
    {
        using var source = new CancellationTokenSource();
        source.Cancel();
        byte[] bytes = File.ReadAllBytes(GoldenPath);
        var exception = Assert.Throws<OperationCanceledException>(() =>
            StepCanonicalGeometryPreviewService.ImportCaptured(bytes, source.Token));
        Assert.Equal(source.Token, exception.CancellationToken);
    }
}
