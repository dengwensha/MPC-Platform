using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle = MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Independent analytic controls; no new STEP or mesh production.
public sealed class GeneralizedNormalAndPlaneTests
{
    private const double CoordinateComparisonMm = 1e-8;
    private const double DirectionComparisonRadians = 1e-10; // test arithmetic only
    private const double LengthComparison = 1e-10;
    private static readonly MeshPoint Origin = new(11,-7,19);
    private static readonly MeshPoint Axis = new(2d/3,2d/3,1d/3);
    private static readonly MeshPoint U = new(2d/3,-1d/3,-2d/3);
    private static readonly MeshPoint V = new(-1d/3,2d/3,-2d/3);
    private readonly ITestOutputHelper _output;
    public GeneralizedNormalAndPlaneTests(ITestOutputHelper output) => _output=output;

    private static MeshPoint Place(MeshPoint o,double x,double y,double h) =>
        new(o.X+x*U.X+y*V.X+h*Axis.X,o.Y+x*U.Y+y*V.Y+h*Axis.Y,
            o.Z+x*U.Z+y*V.Z+h*Axis.Z);
    private static MeshPoint Scale(MeshPoint p,double k) => new(p.X*k,p.Y*k,p.Z*k);
    private static void Near(double expected,double actual,double reserve) =>
        Assert.InRange(Math.Abs(expected-actual),0d,reserve);
    private static void Direction(MeshPoint expected,MeshPoint actual,double angleReserve=DirectionComparisonRadians)
    {
        var error=Oracle.CompareNormal(actual,expected);
        Near(0,error.AngleRadians,angleReserve);
        Near(0,error.LengthSquaredError,LengthComparison);
    }
    private void Evidence(string name,string report)
    {
        _output.WriteLine(report);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,name+".txt"),report+Environment.NewLine);
        }
    }

    [Fact]
    public void AnalyticObliqueCylinderNormalMatchesKnownTransverseDirections()
    {
        // 3-4-5 radial triangle; independent expected normal is (3u+4v)/5.
        var expected=new MeshPoint((3*U.X+4*V.X)/5,(3*U.Y+4*V.Y)/5,(3*U.Z+4*V.Z)/5);
        var p=Place(Origin,3,4,20);
        Direction(expected,Oracle.CylinderNormal(p,Origin,Axis,true));
        Direction(U,Oracle.CylinderNormal(Place(Origin,5,0,0),Origin,Axis,true));
        Direction(V,Oracle.CylinderNormal(Place(Origin,0,5,0),Origin,Axis,true));
    }

    [Fact]
    public void AxisDirectionReversalScalingAndFaceOrientationAreIndependent()
    {
        var p=Place(Origin,5,0,7);
        foreach(double magnitude in new[]{-1d,4d,1e200,1e-200})
        {
            Direction(U,Oracle.CylinderNormal(p,Place(Origin,0,0,19),Scale(Axis,magnitude),true));
            Direction(Scale(U,-1),Oracle.CylinderNormal(p,Origin,Scale(Axis,magnitude),false));
        }
        Direction(new(1,0,0),Oracle.CylinderNormal(new(5,0,7),default,new(0,0,-1),true));
    }

    [Fact]
    public void CapNormalFollowsPlaneAndFaceOrientation()
    {
        Direction(Axis,Oracle.PlaneNormal(Scale(Axis,17),true));
        Direction(Scale(Axis,-1),Oracle.PlaneNormal(Scale(Axis,17),false));
        Direction(Scale(Axis,-1),Oracle.PlaneNormal(Scale(Axis,-17),true));
        Direction(Axis,Oracle.PlaneNormal(Scale(Axis,-17),false));
    }

    [Fact]
    public void ObliquePlanarCapHasZeroSupportingPlaneDistanceBeforeTrim()
    {
        var d=Oracle.Plane(Place(Origin,0,0,20),Place(Origin,5,0,20),
            Place(Origin,0,5,20),Place(Origin,0,0,20),Axis,true);
        Near(0,d.Maximum,CoordinateComparisonMm);
        // A point outside a disk still lies on its supporting plane: trim is S03.
        var outside=Oracle.Plane(Place(Origin,0,0,20),Place(Origin,50,0,20),
            Place(Origin,0,50,20),Place(Origin,0,0,20),Axis,true);
        Near(0,outside.Maximum,CoordinateComparisonMm);
    }

    [Theory]
    [InlineData(true,0.005,0.02)]
    [InlineData(false,0.02,0.005)]
    public void WholeTrianglePlaneExtremaAndOrientationHaveKnownSignedDistances(
        bool forward,double inward,double outward)
    {
        var d=Oracle.Plane(Place(Origin,0,0,19.995),Place(Origin,5,0,20.02),
            Place(Origin,0,5,20),Place(Origin,0,0,20),Scale(Axis,9),forward);
        Near(inward,d.Inward,CoordinateComparisonMm);
        Near(outward,d.Outward,CoordinateComparisonMm);
        Assert.True(d.Maximum>0.01); // explicit fixture budget
        Evidence(forward?"generalized-plane-forward":"generalized-plane-reversed",
            FormattableString.Invariant($"GENERALIZED_PLANE forward={(forward?1:0)} inward_mm={d.Inward:R} outward_mm={d.Outward:R}"));
    }

    [Fact]
    public void CorrectPlaneRejectsWrongReferenceOffsetAndDirection()
    {
        var a=Place(Origin,0,0,20);var b=Place(Origin,5,0,20);var c=Place(Origin,0,5,20);
        var wrongOffset=Oracle.Plane(a,b,c,Place(Origin,0,0,20.02),Axis,true);
        Near(0.02,wrongOffset.Inward,CoordinateComparisonMm);
        var wrongDirection=Oracle.Plane(a,b,c,a,U,true);
        Near(5,wrongDirection.Outward,CoordinateComparisonMm);
        Assert.True(wrongOffset.Maximum>0.01&&wrongDirection.Maximum>0.01);
    }

    [Fact]
    public void NormalComparisonSeparatesDirectionAndMagnitudeAndRejectsWrongWinding()
    {
        var same=Oracle.CompareNormal(U,U);
        Near(0,same.AngleRadians,DirectionComparisonRadians);
        Near(0,same.LengthSquaredError,LengthComparison);
        var longNormal=Oracle.CompareNormal(Scale(U,2),U);
        Near(0,longNormal.AngleRadians,DirectionComparisonRadians);
        Near(3,longNormal.LengthSquaredError,LengthComparison);
        Near(Math.PI/2,Oracle.CompareNormal(V,U).AngleRadians,DirectionComparisonRadians);
        Near(Math.PI,Oracle.CompareNormal(Scale(U,-1),U).AngleRadians,DirectionComparisonRadians);
        var a=Place(Origin,0,0,0);var b=Place(Origin,5,0,0);var c=Place(Origin,0,5,0);
        Direction(Axis,Oracle.FacetNormal(a,b,c));
        Near(Math.PI,Oracle.CompareNormal(Oracle.FacetNormal(a,c,b),Axis).AngleRadians,DirectionComparisonRadians);
    }

    [Fact]
    public void FacetAngleMatchesAnalyticReferenceAndExplicitFixtureLimits()
    {
        const double r=5, x=4.99;double y=Math.Sqrt(0.0999);
        var a=Place(Origin,x,-y,0);var b=Place(Origin,x,y,0);var c=Place(Origin,x,y,1);
        var facet=Oracle.FacetNormal(a,b,c);
        var radial=Oracle.CylinderNormal(a,Origin,Axis,true);
        var angle=Oracle.CompareNormal(facet,radial).AngleRadians;
        Near(Math.Acos(x/r),angle,DirectionComparisonRadians);
        Assert.True(angle<Math.PI/2); // positive winding is independent of profile.
        // The oracle returns a measurement; no implicit profile or angle gate.
        Assert.True(angle>0.05&&angle<0.07); // explicit tighter/looser fixture limits.
        Evidence("generalized-cylinder-facet-angle",FormattableString.Invariant(
            $"GENERALIZED_NORMAL measured_rad={angle:R} analytic_rad={Math.Acos(x/r):R}"));
    }

    [Fact]
    public void LargeBoundedCoordinatesAndUndefinedReferencesFailClosed()
    {
        var o=new MeshPoint(900000,-900000,900000);
        var p=Place(o,5,0,100000);
        Direction(U,Oracle.CylinderNormal(p,o,Axis,true),1e-8);
        // Points on the axis (including at nonzero height) have no radial normal.
        Assert.Equal("ORACLE_UNDEFINED_RADIAL_NORMAL",Assert.Throws<ArgumentException>(
            ()=>Oracle.CylinderNormal(Place(o,0,0,100000),o,Axis,true)).Message);
        Assert.Throws<ArgumentException>(()=>Oracle.CylinderNormal(p,o,default,true));
        Assert.Throws<ArgumentException>(()=>Oracle.CylinderNormal(p,o,new(double.NaN,0,1),true));
        Assert.Throws<ArgumentException>(()=>Oracle.CylinderNormal(new(1000001,0,0),o,Axis,true));
        Assert.Throws<ArgumentException>(()=>Oracle.PlaneNormal(default,true));
        Assert.Throws<ArgumentException>(()=>Oracle.PlaneNormal(new(0,double.PositiveInfinity,0),true));
        Assert.Throws<ArgumentException>(()=>Oracle.Plane(p,p,p,new(0,0,double.NaN),Axis,true));
        Assert.Throws<ArgumentException>(()=>Oracle.Plane(p,p,p,o,default,true));
        Assert.Throws<ArgumentException>(()=>Oracle.FacetNormal(p,p,p));
        Assert.Throws<ArgumentException>(()=>Oracle.CompareNormal(default,U));
        Assert.Throws<ArgumentException>(()=>Oracle.CompareNormal(U,default));
        Assert.Throws<ArgumentException>(()=>Oracle.CompareNormal(new(double.NaN,0,0),U));
    }
}
