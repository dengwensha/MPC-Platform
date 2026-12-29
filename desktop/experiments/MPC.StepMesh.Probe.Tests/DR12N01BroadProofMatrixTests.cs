using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle=global::MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Independent analytical patches: no producer, STEP mapper, or fixture admission.
public sealed class DR12N01BroadProofMatrixTests
{
    private readonly ITestOutputHelper output;
    public DR12N01BroadProofMatrixTests(ITestOutputHelper output)=>this.output=output;
    private static readonly MeshPoint Z=new(0,0,1);
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private static MeshPoint Place(MeshPoint o,MeshPoint p)=>new(
        o.X+p.X*U.X+p.Y*V.X+p.Z*N.X,
        o.Y+p.X*U.Y+p.Y*V.Y+p.Z*N.Y,
        o.Z+p.X*U.Z+p.Y*V.Z+p.Z*N.Z);
    public static IEnumerable<object[]> Cases()
    {
        foreach(int semi in new[]{1,5,15,45,70,85})
        foreach(int h0 in new[]{1,5,20,50,100})
        foreach(int pose in new[]{0,1})
            yield return new object[]{semi,h0,pose};
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void AnalyticalScaleAngleAndChordMatrix(int semi,int h0,int pose)
    {
        double alpha=semi*Math.PI/180;
        var origin=pose==0?default:new MeshPoint(137,-211,89);
        var axis=pose==0?Z:N;
        MeshPoint Point(double h,double phi)
        {
            MeshPoint p=new(h*Math.Tan(alpha)*Math.Cos(phi),h*Math.Tan(alpha)*Math.Sin(phi),h);
            return pose==0?p:Place(origin,p);
        }
        MeshPoint Normal(double phi)
        {
            MeshPoint p=new(Math.Cos(alpha)*Math.Cos(phi),Math.Cos(alpha)*Math.Sin(phi),-Math.Sin(alpha));
            return pose==0?p:Place(default,p);
        }
        var records=new List<string>();
        foreach(double chord in new[]{0.001,0.005,0.01,0.025,0.1})
        {
            // F is at least -sag and at most zero on either triangle;
            // fixed mid-ray support provides the lower bound with h<=2*h0.
            int segments=1;
            double Sag(int n)=>2*h0*Math.Sin(alpha)*(1-Math.Cos(Math.PI/(4*n)));
            while(Sag(segments)+1e-8>chord/2)segments++;
            double delta=Math.PI/(2*segments),sag=Sag(segments);
            Assert.True(sag>0&&sag<chord/2);
            var a=Point(h0,0);var b=Point(h0,delta);var c=Point(2*h0,delta);
            var na=Normal(0);var nb=Normal(delta);
            // Facet plane in centered azimuth coordinates:
            // x=h*tan(alpha)*cos(delta/2). Its outward unit normal
            // is proportional to (1,0,-k); min reference dot is at
            // either angular endpoint, independent of the oracle.
            double k=Math.Tan(alpha)*Math.Cos(delta/2);
            double minDot=(Math.Cos(alpha)*Math.Cos(delta/2)+k*Math.Sin(alpha))/Math.Sqrt(1+k*k);
            Assert.True(minDot>0&&minDot<1);
            double exactAngle=Math.Acos(minDot);
            double angle=exactAngle+Math.Max(1e-5,0.05*exactAngle);
            Assert.True(angle<Math.PI/2);
            var d=Oracle.Certify(a,b,c,origin,axis,alpha,chord,maxCells:1);
            Assert.Equal(Oracle.Outcome.Certified,d.Status);Assert.Equal(1,d.Cells);
            Assert.InRange(d.Lower,-chord,-0d+1e-8);Assert.InRange(d.Upper,-1e-8,chord);
            var n=Oracle.CertifyNormals(a,b,c,na,nb,nb,origin,axis,alpha,true,angle,maxCells:1);
            Assert.Equal(Oracle.Outcome.Certified,n.Status);Assert.Equal(1,n.Cells);
            Assert.InRange(n.MinFacetDot,Math.Cos(angle),minDot+1e-8);
            var absent=Oracle.CertifyNormals(a,b,c,na,nb,nb,origin,axis,alpha,true,null,maxCells:1);
            Assert.Equal(Oracle.Outcome.Certified,absent.Status);Assert.Equal(1,absent.Cells);
            // Independent negative: the high edge midpoint is on the
            // upper section at radius reduced by cos(delta/2); F=-sag.
            var highA=Point(2*h0,0);var highB=Point(2*h0,delta);
            double badChord=0.8*sag;
            var capped=Oracle.Certify(highA,highB,b,origin,axis,alpha,badChord,maxCells:1);
            Assert.Equal(Oracle.Outcome.Inconclusive,capped.Status);
            var bad=Oracle.Certify(highA,highB,b,origin,axis,alpha,badChord);
            Assert.Equal(Oracle.Outcome.Violation,bad.Status);Assert.True(bad.Upper< -badChord);
            var badNormal=Oracle.CertifyNormals(a,b,c,na,nb,nb,origin,axis,alpha,true,0.75*exactAngle);
            Assert.Equal(Oracle.Outcome.Violation,badNormal.Status);
            string record=FormattableString.Invariant($"DR12_N01_P2_PASS semi_deg={semi} h0_mm={h0} pose={pose} chord_mm={chord:R} segments={segments} sag_mm={sag:R} explicit_rad={angle:R} deviation=Certified deviation_cells={d.Cells} normal=Certified normal_cells={n.Cells} null_cells={absent.Cells} interior_deviation=Violation capped=Inconclusive tight_normal=Violation");
            records.Add(record);output.WriteLine(record);
        }
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllLines(Path.Combine(dir,$"dr12-n01-p2-{semi}-{h0}-{pose}.txt"),records);
        }
    }
}
