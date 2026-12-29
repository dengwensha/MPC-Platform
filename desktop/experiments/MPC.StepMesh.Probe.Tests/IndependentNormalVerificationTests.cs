using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Independent test oracle for analytic surface normals. No renderer or tessellator logic.
public sealed class IndependentNormalVerificationTests
{
    private const double NormalLimitRadians = 1e-6; // Test-only analytic reference check.
    private const double LengthSquaredLimit = 1e-10;
    private readonly ITestOutputHelper _output;
    public IndependentNormalVerificationTests(ITestOutputHelper output) => _output = output;

    [Fact]
    public void T002NormalsMatchCanonicalSphere() => CheckFixture("T002_SPHERE", true, 99224, 0);

    [Fact]
    public void T003NormalsMatchCanonicalCylinderAndPlanarCaps() => CheckFixture("T003_CYLINDER", false, 316, 316);

    private void CheckFixture(string name, bool sphere, int expectedCurved, int expectedPlanar)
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
        Assert.Equal(reference.SourceFaces.Keys.OrderBy(x => x, StringComparer.Ordinal).ToArray(),
            preview.Faces.Select(f => f.SourceFaceId).OrderBy(x => x, StringComparer.Ordinal).ToArray());
        var mesh = preview.Mesh;
        Assert.Equal(MeshLengthUnit.Millimetre, mesh.Unit);
        Assert.Equal(MeshCoordinateFrame.RightHandedZUp, mesh.Frame);
        Assert.Equal(mesh.Positions.Count, mesh.Normals.Count);
        Assert.Equal(mesh.TriangleCount, mesh.FaceIndices.Count);
        int curved = 0, planar = 0;
        double maxNormal = 0, maxFacet = 0, minDot = 1, maxLengthError = 0;
        var seen = new HashSet<int>();
        for (int i = 0; i < mesh.TriangleCount; i++)
        {
            int ordinal = mesh.FaceIndices[i];
            Assert.InRange(ordinal, 0, preview.Faces.Count-1);
            var link = preview.Faces[ordinal];
            Assert.Equal(ordinal, link.Ordinal);
            seen.Add(ordinal);
            var face = reference.SourceFaces[link.SourceFaceId];
            Assert.True(Enum.IsDefined(face.Orientation));
            double sign = face.Orientation == FaceOrientation.Forward ? 1 : -1;
            int ai = mesh.TriangleIndices[3*i], bi = mesh.TriangleIndices[3*i+1], ci = mesh.TriangleIndices[3*i+2];
            var a = mesh.Positions[ai]; var b = mesh.Positions[bi]; var c = mesh.Positions[ci];
            var facet = Unit(Cross(Sub(b,a),Sub(c,a)));
            bool flat = face.Surface is Plane3D;
            if (flat) planar++; else curved++;
            for (int j = 0; j < 3; j++)
            {
                int index = mesh.TriangleIndices[3*i+j];
                var p = mesh.Positions[index];
                var supplied = mesh.Normals[index];
                MeshPoint analytic;
                if (sphere)
                {
                    var s = Assert.IsType<Sphere3D>(face.Surface);
                    analytic = Unit(new(p.X-s.Center.X,p.Y-s.Center.Y,p.Z-s.Center.Z));
                }
                else if (face.Surface is Cylinder3D cylinder)
                {
                    Assert.Equal(0d,cylinder.AxisDirection.X);
                    Assert.Equal(0d,cylinder.AxisDirection.Y);
                    Assert.Equal(1d,Math.Abs(cylinder.AxisDirection.Z));
                    analytic = Unit(new(p.X-cylinder.AxisOrigin.X,p.Y-cylinder.AxisOrigin.Y,0));
                }
                else
                {
                    var plane = Assert.IsType<Plane3D>(face.Surface);
                    analytic = Unit(new(plane.Normal.X,plane.Normal.Y,plane.Normal.Z));
                }
                analytic = Scale(analytic,sign);
                double lengthError = Math.Abs(Dot(supplied,supplied)-1);
                Assert.InRange(lengthError,0,LengthSquaredLimit);
                double normalAngle = Angle(supplied,analytic);
                Assert.InRange(normalAngle,0,NormalLimitRadians);
                double facetDot = Dot(facet,analytic);
                Assert.True(facetDot > 0); // Geometric winding independent of declared/supplied normals.
                if (flat) Assert.True(facetDot >= 0.999999);
                maxNormal = Math.Max(maxNormal,normalAngle);
                maxFacet = Math.Max(maxFacet,Angle(facet,analytic));
                minDot = Math.Min(minDot,facetDot);
                maxLengthError = Math.Max(maxLengthError,lengthError);
            }
            if (flat)
            {
                Assert.Equal(mesh.Normals[ai],mesh.Normals[bi]);
                Assert.Equal(mesh.Normals[ai],mesh.Normals[ci]);
            }
        }
        Assert.Equal(expectedCurved,curved);
        Assert.Equal(expectedPlanar,planar);
        Assert.Equal(preview.Faces.Count,seen.Count);
        string evidence = FormattableString.Invariant(
            $"NORMAL_VERIFICATION fixture={name} curved={curved} planar={planar} max_normal_rad={maxNormal:R} max_facet_rad={maxFacet:R} min_facet_dot={minDot:R} max_length_squared_error={maxLengthError:R} limit_rad={NormalLimitRadians:R}");
        _output.WriteLine(evidence);
        string? directory = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,name+"-normal.txt"),evidence+Environment.NewLine);
        }
    }

    [Fact]
    public void R2CorrectRadialNormalsExceedCurrentFacetAngleGate() => CheckSmallRadius(2,0.995);

    [Fact]
    public void R5CorrectRadialNormalsExceedCurrentFacetAngleGate() => CheckSmallRadius(5,0.998);

    private static void CheckSmallRadius(double radius, double expectedDot)
    {
        const double sagitta = 0.01;
        double x = radius-sagitta, y = Math.Sqrt(radius*radius-x*x);
        var a = new MeshPoint(x,-y,0); var b = new MeshPoint(x,y,0); var c = new MeshPoint(x,y,1);
        var facet = Unit(Cross(Sub(b,a),Sub(c,a)));
        var normal = Unit(new(a.X,a.Y,0));
        Assert.Equal(expectedDot,Dot(facet,normal),12);
        Assert.Equal(Math.Acos(expectedDot),Angle(facet,normal),12);
        Assert.True(Dot(facet,normal) > 0);
        Assert.True(Dot(facet,normal) < 0.9995);
        Assert.Equal(sagitta,radius-x,12);
    }

    [Fact]
    public void IndependentAngleDetectsWrongAndReversedUnitNormals()
    {
        var expected = new MeshPoint(1,0,0);
        Assert.Equal(0d,Angle(expected,expected),12);
        Assert.Equal(Math.PI/2,Angle(new(0,1,0),expected),12);
        Assert.Equal(Math.PI,Angle(new(-1,0,0),expected),12);
        Assert.True(Angle(new(1,0.001,0),expected) > NormalLimitRadians);
    }

    [Fact]
    public void IndependentAngleRejectsZeroAndNonfiniteVectors()
    {
        Assert.Throws<ArgumentException>(() => Angle(default,new(1,0,0)));
        Assert.Throws<ArgumentException>(() => Angle(new(double.NaN,0,0),new(1,0,0)));
    }

    private static double Angle(MeshPoint a, MeshPoint b)
    {
        a=Unit(a); b=Unit(b);
        var cross=Cross(a,b);
        return Math.Atan2(Math.Sqrt(Dot(cross,cross)),Dot(a,b));
    }

    private static MeshPoint Unit(MeshPoint p)
    {
        double length=Math.Sqrt(Dot(p,p));
        if (!(length>0) || !double.IsFinite(length)) throw new ArgumentException("NORMAL_REFERENCE_INVALID");
        return Scale(p,1/length);
    }

    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
