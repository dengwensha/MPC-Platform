using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentConicalDeviationOracleTests
{
    private static readonly MeshPoint Z=new(0,0,1);
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private readonly ITestOutputHelper _output;
    public IndependentConicalDeviationOracleTests(ITestOutputHelper output)=>_output=output;
    private const double Theta=Math.PI/12;
    private static (MeshPoint A,MeshPoint B,MeshPoint C) Patch(double alpha)
    {
        double r1=Math.Tan(alpha),r2=2*r1;
        return(new(r2*Math.Cos(Theta),-r2*Math.Sin(Theta),2),
            new(r2*Math.Cos(Theta),r2*Math.Sin(Theta),2),
            new(r1*Math.Cos(Theta),r1*Math.Sin(Theta),1));
    }
    private static double Sag(double alpha)=>2*Math.Sin(alpha)*(1-Math.Cos(Theta));
    private static MeshPoint Place(MeshPoint o,MeshPoint p)=>new(
        o.X+p.X*U.X+p.Y*V.X+p.Z*N.X,
        o.Y+p.X*U.Y+p.Y*V.Y+p.Z*N.Y,
        o.Z+p.X*U.Z+p.Y*V.Z+p.Z*N.Z);
    private static MeshPoint Scale(MeshPoint p,double s)=>new(p.X*s,p.Y*s,p.Z*s);

    [Theory]
    [InlineData(45,0)]
    [InlineData(45,1)]
    [InlineData(5,0)]
    [InlineData(5,1)]
    public void KnownWholeTriangleSagittaCertifiedAndInteriorViolationFound(int degrees,int pose)
    {
        double alpha=degrees*Math.PI/180,sag=Sag(alpha),budget=1.2*sag;
        var (a,b,c)=Patch(alpha);
        // The top edge midpoint is the exact worst inward residual in real
        // arithmetic: all radii have x >= h*tan(alpha)*cos(theta), and h<=2.
        foreach(var p in new[]{a,b,c})
            Assert.InRange(Math.Abs(Math.Sqrt(p.X*p.X+p.Y*p.Y)*Math.Cos(alpha)-p.Z*Math.Sin(alpha)),0,1e-12);
        MeshPoint o=pose==0?default:new(900000,-900000,900000);
        var axis=pose==0?Z:Scale(N,17);
        if(pose==1){a=Place(o,a);b=Place(o,b);c=Place(o,c);}
        var pass=Oracle.Certify(a,b,c,o,axis,alpha,budget);
        Assert.Equal(Oracle.Outcome.Certified,pass.Status);
        Assert.InRange(pass.Lower,-budget,-sag+1e-8);
        Assert.InRange(pass.Upper,-1e-8,budget);
        Assert.Equal(1,pass.Cells);
        var fail=Oracle.Certify(a,b,c,o,axis,alpha,0.8*sag);
        Assert.Equal(Oracle.Outcome.Violation,fail.Status);
        Assert.True(fail.Upper< -0.8*sag);
        string record=FormattableString.Invariant($"CONICAL_WHOLE_TRIANGLE_PASS semi_deg={degrees} pose={pose} analytic_sag_mm={sag:R} budget_mm={budget:R} lower_mm={pass.Lower:R} upper_mm={pass.Upper:R} cells={pass.Cells} interior_rejected=1");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"conical-oracle-{degrees}-{pose}.txt"),record+Environment.NewLine);
        }
    }

    [Fact]
    public void OutwardVertexAndWrongSemiAngleRejected()
    {
        const double alpha=Math.PI/4;
        var (a,b,c)=Patch(alpha);
        var outward=new MeshPoint(1.1*a.X,1.1*a.Y,a.Z);
        var fail=Oracle.Certify(outward,b,c,default,Z,alpha,0.01);
        Assert.Equal(Oracle.Outcome.Violation,fail.Status);
        Assert.True(fail.Lower>0.01);
        Assert.Equal(Oracle.Outcome.Violation,Oracle.Certify(a,b,c,default,Z,Math.PI/36,0.01).Status);
    }

    [Fact]
    public void BoundedSubdivisionFailsClosedAtWorkAndDepthCaps()
    {
        const double alpha=Math.PI/4;
        // All vertices lie on the cone, but the two high vertices span
        // 40 degrees: their midpoint violates the 99% sag budget.
        MeshPoint Point(double h,double phi)=>new(h*Math.Tan(alpha)*Math.Cos(phi),
            h*Math.Tan(alpha)*Math.Sin(phi),h);
        var a=Point(2,0);var b=Point(1,Math.PI/9);var c=Point(2,2*Math.PI/9);
        double sag=2*Math.Sin(alpha)*(1-Math.Cos(Math.PI/9)),budget=0.99*sag;
        var depth=Oracle.Certify(a,b,c,default,Z,alpha,budget,maxDepth:0);
        var work=Oracle.Certify(a,b,c,default,Z,alpha,budget,maxCells:1);
        Assert.Equal(Oracle.Outcome.Inconclusive,depth.Status);
        Assert.Equal(Oracle.Outcome.Inconclusive,work.Status);
        Assert.Equal(1,depth.Cells);Assert.Equal(1,work.Cells);
        Assert.Equal(Oracle.Outcome.Violation,Oracle.Certify(a,b,c,default,Z,alpha,budget).Status);
        Assert.Equal(Oracle.Outcome.Inconclusive,Oracle.Certify(a,b,c,default,Z,alpha,sag,maxDepth:0).Status);
    }

    [Fact]
    public void ApexNegativeNappeAndReversedAxisAreNotAdmitted()
    {
        const double alpha=Math.PI/4;
        var (a,b,c)=Patch(alpha);
        // Use the two distinct upper rim generators; apex,b,c are collinear.
        Assert.Equal("CONE_ORACLE_NAPPE",Assert.Throws<ArgumentException>(()=>
            Oracle.Certify(default,a,b,default,Z,alpha,0.1)).Message);
        Assert.Equal("CONE_ORACLE_NAPPE",Assert.Throws<ArgumentException>(()=>
            Oracle.Certify(a,b,c,default,Scale(Z,-1),alpha,0.1)).Message);
        Assert.Equal("CONE_ORACLE_NAPPE",Assert.Throws<ArgumentException>(()=>
            Oracle.Certify(new(1,0,-1),b,c,default,Z,alpha,0.1)).Message);
    }

    [Fact]
    public void DegenerateAndInvalidValuesFailClosed()
    {
        const double alpha=Math.PI/4;
        var (a,b,c)=Patch(alpha);
        Assert.Equal("CONE_ORACLE_DEGENERATE",Assert.Throws<ArgumentException>(()=>
            Oracle.Certify(a,a,c,default,Z,alpha,0.1)).Message);
        foreach(var axis in new[]{default(MeshPoint),new MeshPoint(double.NaN,0,1),new MeshPoint(0,0,double.PositiveInfinity)})
            Assert.Throws<ArgumentException>(()=>Oracle.Certify(a,b,c,default,axis,alpha,0.1));
        foreach(double angle in new[]{0d,-alpha,Math.PI/2,double.NaN,double.PositiveInfinity})
            Assert.Throws<ArgumentException>(()=>Oracle.Certify(a,b,c,default,Z,angle,0.1));
        foreach(double chord in new[]{0d,-1d,double.NaN,double.PositiveInfinity})
            Assert.Throws<ArgumentException>(()=>Oracle.Certify(a,b,c,default,Z,alpha,chord));
        Assert.Throws<ArgumentException>(()=>Oracle.Certify(new(1000001,0,1),b,c,default,Z,alpha,0.1));
        Assert.Throws<ArgumentException>(()=>Oracle.Certify(a,b,c,default,Z,alpha,0.1,maxCells:100001));
        Assert.Throws<ArgumentException>(()=>Oracle.Certify(a,b,c,default,Z,alpha,0.1,maxDepth:19));
        Assert.Equal(Oracle.Outcome.Inconclusive,Oracle.Certify(a,b,c,default,new(0,0,1e-300),alpha,0.1).Status);
    }
}
