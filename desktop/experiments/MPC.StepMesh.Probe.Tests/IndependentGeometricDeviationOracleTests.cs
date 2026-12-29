using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using Xunit.Abstractions;
using Oracle = MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentGeometricDeviationOracleTests
{
    // Independent acceptance limit, not read from producer provenance.
    private const double LimitMm = 0.01;
    private readonly ITestOutputHelper _output;

    public IndependentGeometricDeviationOracleTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void T002WholeTriangleRadialDeviationMatchesCanonicalSphere() =>
        CheckFixture("T002_SPHERE", sphere: true, curvedTriangles: 99224, planarTriangles: 0);

    [Fact]
    public void T003WholeTriangleRadialDeviationMatchesCanonicalCylinder() =>
        CheckFixture("T003_CYLINDER", sphere: false, curvedTriangles: 316, planarTriangles: 316);

    private void CheckFixture(string name, bool sphere, int curvedTriangles, int planarTriangles)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "TestData", "Step", "Golden", name + ".step"));
        var reference = Assert.IsType<StepCanonicalGeometryPreview>(
            StepCanonicalGeometryPreviewService.ImportCaptured(bytes).Geometry);
        var preview = Assert.IsType<StepMeshPreview>((sphere
            ? StepMeshPreviewService.CreateSphereForProbe(bytes)
            : StepMeshPreviewService.CreateCylinderForProbe(bytes)).Preview);
        Assert.Equal(reference.Fingerprint, preview.SourceSha256);
        Assert.Equal(reference.Root, preview.SourceRoot);
        Assert.Equal(reference.SourceFaces.Count, preview.Faces.Count);
        // STEP source IDs identify faces across independent imports of the same bytes.
        // Canonical GUIDs belong to the individual import, not to the STEP entity.
        Assert.Equal(reference.SourceFaces.Keys.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            preview.Faces.Select(f => f.SourceFaceId).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        Assert.All(preview.Faces, link => Assert.NotEqual(Guid.Empty, link.CanonicalFaceId));
        Assert.Equal(preview.Faces.Count, preview.Faces.Select(f => f.CanonicalFaceId).Distinct().Count());
        Assert.Equal(MeshLengthUnit.Millimetre, preview.Mesh.Unit);
        Assert.Equal(MeshCoordinateFrame.RightHandedZUp, preview.Mesh.Frame);

        var mesh = preview.Mesh;
        Assert.Equal(mesh.TriangleCount, mesh.FaceIndices.Count);
        int curved = 0, planar = 0, worstTriangle = -1;
        double inward = 0, outward = 0, worst = -1;
        var seen = new HashSet<int>();
        for (int i = 0; i < mesh.TriangleCount; i++)
        {
            int ordinal = mesh.FaceIndices[i];
            Assert.InRange(ordinal, 0, preview.Faces.Count - 1);
            var link = preview.Faces[ordinal];
            Assert.Equal(ordinal, link.Ordinal);
            var face = reference.SourceFaces[link.SourceFaceId];
            seen.Add(ordinal);
            var a = mesh.Positions[mesh.TriangleIndices[3*i]];
            var b = mesh.Positions[mesh.TriangleIndices[3*i+1]];
            var c = mesh.Positions[mesh.TriangleIndices[3*i+2]];
            Oracle.Deviation deviation;
            if (sphere)
            {
                var s = Assert.IsType<Sphere3D>(face.Surface);
                deviation = Oracle.Sphere(a, b, c, new(s.Center.X,s.Center.Y,s.Center.Z), s.Radius);
            }
            else if (face.Surface is Cylinder3D cylinder)
            {
                Assert.Equal(0d, cylinder.AxisDirection.X);
                Assert.Equal(0d, cylinder.AxisDirection.Y);
                Assert.Equal(1d, Math.Abs(cylinder.AxisDirection.Z));
                deviation = Oracle.ZCylinder(a,b,c,
                    new(cylinder.AxisOrigin.X,cylinder.AxisOrigin.Y,cylinder.AxisOrigin.Z), cylinder.Radius);
            }
            else
            {
                Assert.IsType<Plane3D>(face.Surface);
                planar++;
                continue; // Curved radial error is not a planar trim/cap certificate.
            }
            curved++;
            inward = Math.Max(inward, deviation.Inward);
            outward = Math.Max(outward, deviation.Outward);
            if (deviation.Maximum > worst)
            {
                worst = deviation.Maximum;
                worstTriangle = i;
            }
        }
        Assert.Equal(curvedTriangles, curved);
        Assert.Equal(planarTriangles, planar);
        Assert.Equal(preview.Faces.Count, seen.Count);
        Assert.InRange(worstTriangle, 0, mesh.TriangleCount-1);
        string evidence = FormattableString.Invariant(
            $"GEOMETRIC_DEVIATION fixture={name} curved={curved} planar_excluded={planar} inward_mm={inward:R} outward_mm={outward:R} worst_triangle={worstTriangle} limit_mm={LimitMm:R}");
        _output.WriteLine(evidence);
        Assert.InRange(worst, 0, LimitMm);
        // Preserve successful fixture measurements in the existing CI evidence directory.
        string? directory = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, name + "-deviation.txt"), evidence + Environment.NewLine);
        }
    }

    [Fact]
    public void SphereRejectsInteriorDeviationEvenWithAllVerticesOnSurface()
    {
        // The closest point is strictly inside the triangle: origin.
        var d = Oracle.Sphere(new(50,0,0), new(-25,25*Math.Sqrt(3),0),
            new(-25,-25*Math.Sqrt(3),0), default, 50);
        Assert.Equal(50d, d.Inward, 10);
        Assert.Equal(0d, d.Outward, 10);
        Assert.True(d.Maximum > LimitMm);
    }

    [Fact]
    public void CylinderRejectsChordMidpointEvenWithAllVerticesOnSurface()
    {
        // Radial projection is degenerate (two equal XY points).
        // The entire chord crosses the cylinder axis.
        var d = Oracle.ZCylinder(new(50,0,0), new(-50,0,0), new(50,0,10), default, 50);
        Assert.Equal(50d, d.Inward, 10);
        Assert.Equal(0d, d.Outward, 10);
        Assert.True(d.Maximum > LimitMm);
    }

    [Fact]
    public void SphereRejectsOutwardVertex()
    {
        var d = Oracle.Sphere(new(50.02,0,0), new(50,0.1,0), new(50,0,0.1), default, 50);
        Assert.Equal(0.02, d.Outward, 10);
        Assert.True(d.Maximum > LimitMm);
    }

    [Fact]
    public void TranslatedSphereInteriorProjectionHasIndependentKnownDistance()
    {
        // Plane z=3 relative to center; perpendicular foot lies strictly inside.
        var center = new MeshPoint(10,20,30);
        var d = Oracle.Sphere(new(14,20,33),new(7.6,23.2,33),new(7.6,16.8,33),center,5);
        Assert.Equal(2d,d.Inward,10);
        Assert.Equal(0d,d.Outward,10);
    }

    [Fact]
    public void InvalidMetricInputsFailClosed()
    {
        Assert.Throws<ArgumentException>(() => Oracle.Sphere(new(double.NaN,0,0), default, default, default, 50));
        Assert.Throws<ArgumentException>(() => Oracle.Sphere(default, default, default, default, 0));
        Assert.Throws<ArgumentException>(() => Oracle.ZCylinder(default, default, default, default, double.PositiveInfinity));
    }
}
