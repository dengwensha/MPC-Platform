using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle = MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Analytic qualification only. No STEP producer, transport or renderer calls.
public sealed class GeneralizedCylinderDeviationTests
{
    private const double Radius = 5;
    private const double ChordBudgetMm = 0.01; // Fixture acceptance, not a default.
    private const double ComparisonMm = 1e-8; // Numerical assertion only.
    private static readonly MeshPoint Origin = new(11, -7, 19);
    private static readonly MeshPoint Axis = new(2d/3, 2d/3, 1d/3);
    private static readonly MeshPoint U = new(2d/3, -1d/3, -2d/3);
    private static readonly MeshPoint V = new(-1d/3, 2d/3, -2d/3);
    private readonly ITestOutputHelper _output;
    public GeneralizedCylinderDeviationTests(ITestOutputHelper output) => _output = output;

    // Independently specified rational orthonormal frame from V01.
    private static MeshPoint Place(MeshPoint o, double x, double y, double h) =>
        new(o.X + x*U.X + y*V.X + h*Axis.X,
            o.Y + x*U.Y + y*V.Y + h*Axis.Y,
            o.Z + x*U.Z + y*V.Z + h*Axis.Z);
    private static MeshPoint Scale(MeshPoint p, double s) => new(p.X*s, p.Y*s, p.Z*s);
    private static void Near(double expected, double actual) =>
        Assert.InRange(Math.Abs(expected-actual), 0d, ComparisonMm);

    private void Evidence(string name,string evidence)
    {
        _output.WriteLine(evidence);
        string? directory=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory,name+".txt"),evidence+Environment.NewLine);
        }
    }

    private Oracle.Deviation Chord(MeshPoint o, MeshPoint direction, double depth, double height=0)
    {
        double x=Radius-depth, y=Math.Sqrt(Radius*Radius-x*x);
        return Oracle.Cylinder(Place(o,x,-y,height),Place(o,x,y,height),
            Place(o,x,y,height+1),o,direction,Radius);
    }

    [Theory]
    [InlineData(0.005,true)]
    [InlineData(0.01,true)] // At the exact analytic boundary, compare metric only.
    [InlineData(0.02,false)]
    public void ObliqueTranslatedChordHasKnownWholeTriangleDeviation(double depth,bool within)
    {
        var d=Chord(Origin,Axis,depth);
        Near(depth,d.Inward); Near(0,d.Outward);
        if(depth!=ChordBudgetMm) Assert.Equal(within,d.Maximum<=ChordBudgetMm);
        Evidence(FormattableString.Invariant($"generalized-cylinder-chord-{depth:R}"),FormattableString.Invariant(
            $"GENERALIZED_CYLINDER_CHORD analytic_mm={depth:R} inward_mm={d.Inward:R} outward_mm={d.Outward:R} budget_mm={ChordBudgetMm:R}"));
    }

    [Fact]
    public void ReversalScalingAndEquivalentAxisOriginPreserveDeviation()
    {
        var a=Place(Origin,4.99,-Math.Sqrt(0.0999),0);
        var b=Place(Origin,4.99,Math.Sqrt(0.0999),0);
        var c=Place(Origin,4.99,Math.Sqrt(0.0999),1);
        foreach(double factor in new[]{1d,-1d,7d,1e200,1e-200})
        {
            var d=Oracle.Cylinder(a,b,c,Place(Origin,0,0,17),Scale(Axis,factor),Radius);
            Near(0.01,d.Inward); Near(0,d.Outward);
        }
    }

    [Fact]
    public void ZAndTranslatedZAgreeWithLegacyOracle()
    {
        foreach(var o in new[]{default(MeshPoint),Origin})
        {
            double y=Math.Sqrt(0.0999);
            var a=new MeshPoint(o.X+4.99,o.Y-y,o.Z);
            var b=new MeshPoint(o.X+4.99,o.Y+y,o.Z);
            var c=new MeshPoint(o.X+4.99,o.Y+y,o.Z+1);
            var legacy=Oracle.ZCylinder(a,b,c,o,Radius);
            var d=Oracle.Cylinder(a,b,c,o,new(0,0,1),Radius);
            Near(0.01,d.Inward); Near(0,d.Outward);
            Near(legacy.Inward,d.Inward); Near(legacy.Outward,d.Outward);
        }
    }

    [Fact]
    public void DiameterChordFailsDespiteAllVerticesOnSupportingSurface()
    {
        var d=Oracle.Cylinder(Place(Origin,5,0,0),Place(Origin,-5,0,0),
            Place(Origin,5,0,1),Origin,Axis,Radius);
        Near(5,d.Inward); Near(0,d.Outward);
        Assert.True(d.Maximum>ChordBudgetMm);
    }

    [Fact]
    public void InteriorProjectionAndPointProjectionHaveKnownMinima()
    {
        // Origin lies strictly inside the transverse triangle.
        var interior=Oracle.Cylinder(Place(Origin,5,0,0),Place(Origin,-3,4,1),
            Place(Origin,-3,-4,2),Origin,Axis,Radius);
        Near(5,interior.Inward); Near(0,interior.Outward);
        // The entire nonzero axial span projects to one radial point.
        var point=Oracle.Cylinder(Place(Origin,5,0,0),Place(Origin,5,0,5),
            Place(Origin,5,0,10),Origin,Axis,Radius);
        Near(0,point.Inward); Near(0,point.Outward);
    }

    [Fact]
    public void OutwardVertexAndWrongReferenceExceedFixtureBudget()
    {
        var a=Place(Origin,5.02,0,0);
        var b=Place(Origin,5,0,1);
        var c=Place(Origin,5,0,2);
        var d=Oracle.Cylinder(a,b,c,Origin,Axis,Radius);
        Near(0.02,d.Outward); Near(0,d.Inward);
        Assert.True(d.Maximum>ChordBudgetMm);
        a=Place(Origin,5,0,0);
        var correct=Oracle.Cylinder(a,b,c,Origin,Axis,Radius);
        Near(0,correct.Maximum);
        Assert.True(Oracle.Cylinder(a,b,c,Origin,U,Radius).Maximum>ChordBudgetMm);
        Assert.True(Oracle.Cylinder(a,b,c,Place(Origin,1,0,0),Axis,Radius).Maximum>ChordBudgetMm);
        Assert.True(Oracle.Cylinder(a,b,c,Origin,Axis,5.5).Maximum>ChordBudgetMm);
    }

    [Fact]
    public void BoundedLargeTranslationAndAxialSpanKeepAnalyticMetric()
    {
        var d=Chord(new(900000,-900000,900000),Axis,0.01,100000);
        Near(0.01,d.Inward); Near(0,d.Outward);
        Evidence("generalized-cylinder-large-coordinates",FormattableString.Invariant(
            $"GENERALIZED_CYLINDER_LARGE_COORDINATES inward_mm={d.Inward:R} outward_mm={d.Outward:R} comparison_mm={ComparisonMm:R}"));
    }

    [Fact]
    public void NonfiniteZeroAndOutOfDomainReferencesFailClosed()
    {
        var p=Place(Origin,5,0,0);
        foreach(var direction in new[]{default(MeshPoint),new MeshPoint(double.NaN,0,1),
            new MeshPoint(0,double.PositiveInfinity,1)})
            Assert.Equal("ORACLE_INVALID_GEOMETRY",Assert.Throws<ArgumentException>(
                ()=>Oracle.Cylinder(p,p,p,Origin,direction,Radius)).Message);
        foreach(var radius in new[]{0d,-1d,double.NaN,double.PositiveInfinity,1000001d})
            Assert.Throws<ArgumentException>(()=>Oracle.Cylinder(p,p,p,Origin,Axis,radius));
        foreach(var invalid in new[]{new MeshPoint(double.NaN,0,0),
            new MeshPoint(0,double.NegativeInfinity,0),new MeshPoint(1000001,0,0)})
        {
            Assert.Throws<ArgumentException>(()=>Oracle.Cylinder(invalid,p,p,Origin,Axis,Radius));
            Assert.Throws<ArgumentException>(()=>Oracle.Cylinder(p,invalid,p,Origin,Axis,Radius));
            Assert.Throws<ArgumentException>(()=>Oracle.Cylinder(p,p,invalid,Origin,Axis,Radius));
            Assert.Throws<ArgumentException>(()=>Oracle.Cylinder(p,p,p,invalid,Axis,Radius));
        }
    }
}
