using System.Diagnostics;
using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle=global::MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Baseline-comparable candidate diagnostics, not an alternative producer or an admission path.
public sealed class DR12N01ScaleBaselineTests
{
    private readonly ITestOutputHelper output;
    public DR12N01ScaleBaselineTests(ITestOutputHelper output)=>this.output=output;
    private static readonly MeshPoint Z=new(0,0,1);
    private const double Alpha=Math.PI/4;
    private static MeshPoint Point(double h,double phi)=>new(h*Math.Tan(Alpha)*Math.Cos(phi),h*Math.Tan(Alpha)*Math.Sin(phi),h);
    private static MeshPoint Normal(double phi)=>new(Math.Cos(Alpha)*Math.Cos(phi),Math.Cos(Alpha)*Math.Sin(phi),-Math.Sin(Alpha));
    private static void Record(ITestOutputHelper output,string name,string record)
    {
        output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,name),record+Environment.NewLine);}
    }
    private static long Median(long[] values)=>values.OrderBy(x=>x).ElementAt(1);

    // The analytic positive-nappe patch uses lower left/lower right/upper
    // right vertices. Whole-triangle residual lies in [-sag,0] in real
    // arithmetic: w·midRay >= h*tan(alpha)*cos(delta/2), h<=2*h0.
    // Half-budget sampling provides a strict margin over binary rounding.
    [Theory]
    [InlineData(1,0.025,8,"Certified")]
    [InlineData(1,0.005,16,"Certified")]
    [InlineData(1,0.001,36,"Certified")]
    [InlineData(5,0.025,16,"Certified")]
    [InlineData(5,0.01,25,"Certified")]
    [InlineData(20,0.025,32,"Certified")]
    [InlineData(50,0.025,50,"Certified")]
    [InlineData(100,0.025,71,"Certified")]
    public void ReproduceScaleLimitedDeviation(int h0,double chord,int segments,string expected)
    {
        int selected=1;
        double Sag(int k)=>2*h0*Math.Tan(Alpha)*(1-Math.Cos(Math.PI/(4*k)));
        while(Sag(selected)+1e-8>chord/2)selected++;
        Assert.Equal(segments,selected);
        double delta=Math.PI/(2*segments),sag=2*h0*Math.Sin(Alpha)*(1-Math.Cos(delta/2));
        Assert.True(sag<chord/2);
        var a=Point(h0,0);var b=Point(h0,delta);var c=Point(2*h0,delta);
        var na=Normal(0);var nb=Normal(delta);var nc=nb;
        Oracle.Result D()=>Oracle.Certify(a,b,c,default,Z,Alpha,chord);
        Oracle.NormalResult N()=>Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,Alpha,true,null);
        var dw=D();var nw=N();
        Assert.Equal(expected,dw.Status.ToString());
        Assert.Equal(1,dw.Cells);Assert.Equal(1,nw.Cells);
        Assert.Equal(Oracle.Outcome.Certified,nw.Status);
        var dt=new long[3];var nt=new long[3];
        for(int i=0;i<3;i++)
        {
            long start=Stopwatch.GetTimestamp();var d=D();dt[i]=Stopwatch.GetTimestamp()-start;
            start=Stopwatch.GetTimestamp();var n=N();nt[i]=Stopwatch.GetTimestamp()-start;
            Assert.Equal(dw.Status,d.Status);Assert.Equal(dw.Cells,d.Cells);
            Assert.Equal(nw.Status,n.Status);Assert.Equal(nw.Cells,n.Cells);
        }
        string record=FormattableString.Invariant($"DR12_N01_SCALE_DEVIATION_CANDIDATE_PASS h0_mm={h0} chord_mm={chord:R} segments={segments} first_triangle=1 analytic_sag_mm={sag:R} deviation={dw.Status} deviation_cells={dw.Cells} normal={nw.Status} normal_cells={nw.Cells} repeats=3 frequency={Stopwatch.Frequency} deviation_ticks={string.Join(",",dt)} normal_ticks={string.Join(",",nt)} deviation_median={Median(dt)} normal_median={Median(nt)} expected_valid=1");
        Record(output,FormattableString.Invariant($"dr12-n01-scale-{h0}-{chord:R}.txt"),record);
    }

    [Fact]
    public void IndependentlyConstructedAdverseTriangleHasInteriorPointOutsideChord()
    {
        // Separate analytical negative control; the DR12 altered complete mesh
        // was not supplied, so this does not claim to be its exact reproduction.
        const double sag=0.283,chord=0.025;
        double theta=Math.Acos(1-sag/(2*Math.Sin(Alpha)));
        double phi0=Math.PI/4-theta,phi1=Math.PI/4+theta;
        var a=Point(2,phi0);var b=Point(2,phi1);var c=Point(1,phi1);
        foreach(var p in new[]{a,b,c})
            Assert.InRange(Math.Abs(Math.Sqrt(p.X*p.X+p.Y*p.Y)*Math.Cos(Alpha)-p.Z*Math.Sin(Alpha)),0,1e-12);
        var midpoint=new MeshPoint((a.X+b.X)/2,(a.Y+b.Y)/2,2);
        double actual=Math.Sqrt(midpoint.X*midpoint.X+midpoint.Y*midpoint.Y)*Math.Cos(Alpha)-midpoint.Z*Math.Sin(Alpha);
        Assert.InRange(actual,-sag-1e-12,-sag+1e-12);
        var result=Oracle.Certify(a,b,c,default,Z,Alpha,chord);
        Assert.Equal(Oracle.Outcome.Violation,result.Status);
        Assert.True(result.Upper < -chord);
        Record(output,"dr12-n01-adverse-triangle.txt",FormattableString.Invariant($"DR12_N01_ADVERSE_TRIANGLE_DEVIATION_CANDIDATE_PASS chord_mm={chord:R} analytic_sag_mm={sag:R} cells={result.Cells} outcome=Violation complete_reviewer_mesh=NOT_PROVIDED"));
    }
}
