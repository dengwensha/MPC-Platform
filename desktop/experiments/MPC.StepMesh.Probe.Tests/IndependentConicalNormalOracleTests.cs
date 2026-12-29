using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentConicalNormalOracleTests
{
    private static readonly MeshPoint Z=new(0,0,1);
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private const double Theta=Math.PI/12;
    private readonly ITestOutputHelper _output;
    public IndependentConicalNormalOracleTests(ITestOutputHelper output)=>_output=output;
    private static MeshPoint Scale(MeshPoint p,double s)=>new(p.X*s,p.Y*s,p.Z*s);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Place(MeshPoint o,MeshPoint p)=>new(
        o.X+p.X*U.X+p.Y*V.X+p.Z*N.X,
        o.Y+p.X*U.Y+p.Y*V.Y+p.Z*N.Y,
        o.Z+p.X*U.Z+p.Y*V.Z+p.Z*N.Z);
    private static MeshPoint Point(double alpha,double h,double phi)=>new(
        h*Math.Tan(alpha)*Math.Cos(phi),h*Math.Tan(alpha)*Math.Sin(phi),h);
    private static MeshPoint Normal(double alpha,double phi)=>new(
        Math.Cos(alpha)*Math.Cos(phi),Math.Cos(alpha)*Math.Sin(phi),-Math.Sin(alpha));
    private static (MeshPoint A,MeshPoint B,MeshPoint C,MeshPoint NA,MeshPoint NB,MeshPoint NC) Patch(double alpha)=>
        (Point(alpha,2,-Theta),Point(alpha,1,Theta),Point(alpha,2,Theta),
         Normal(alpha,-Theta),Normal(alpha,Theta),Normal(alpha,Theta));

    [Theory]
    [InlineData(45,0)]
    [InlineData(45,1)]
    [InlineData(5,0)]
    [InlineData(5,1)]
    public void WholeFacetCertificateWithAndWithoutExplicitAngle(int degrees,int pose)
    {
        double alpha=degrees*Math.PI/180,angle=20*Math.PI/180;
        var (a,b,c,na,nb,nc)=Patch(alpha);
        var o=pose==0?default:new MeshPoint(900000,-900000,900000);
        var axis=pose==0?Z:Scale(N,17);
        if(pose==1)
        {
            a=Place(o,a);b=Place(o,b);c=Place(o,c);
            na=Place(default,na);nb=Place(default,nb);nc=Place(default,nc);
        }
        // Independent plane x-h*tan(alpha)*cos(theta)=0; outward unit
        // facet direction is proportional to (1,0,-tan(alpha)*cos(theta)).
        double k=Math.Tan(alpha)*Math.Cos(Theta);
        double exactMin=(Math.Cos(alpha)*Math.Cos(Theta)+k*Math.Sin(alpha))/Math.Sqrt(1+k*k);
        var pass=Oracle.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,true,angle);
        Assert.Equal(Oracle.Outcome.Certified,pass.Status);
        Assert.InRange(pass.MinFacetDot,Math.Cos(angle),exactMin+1e-8);
        Assert.InRange(pass.MaxVertexVectorError,0,1e-8);
        Assert.InRange(pass.MaxVertexLengthSquaredError,0,1e-10);
        // Tight but independently valid limit, with strict margin over
        // binary placement error. One cell must certify the entire patch.
        double tightAngle=Math.Acos(exactMin)+1e-5;
        var tight=Oracle.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,true,tightAngle,maxCells:1);
        Assert.Equal(Oracle.Outcome.Certified,tight.Status);
        Assert.Equal(1,tight.Cells);
        Assert.InRange(tight.MinFacetDot,Math.Cos(tightAngle),exactMin+1e-8);
        var reversed=Oracle.CertifyNormals(a,c,b,Scale(na,-1),Scale(nc,-1),Scale(nb,-1),o,axis,alpha,false,tightAngle,maxCells:1);
        Assert.Equal(Oracle.Outcome.Certified,reversed.Status);Assert.Equal(1,reversed.Cells);
        Assert.Equal(Oracle.Outcome.Certified,Oracle.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,true,null).Status);
        Assert.Equal(Oracle.Outcome.Violation,Oracle.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,true,0.05).Status);
        string record=FormattableString.Invariant($"CONICAL_NORMAL_CERTIFICATE_PASS semi_deg={degrees} pose={pose} exact_min_dot={exactMin:R} certified_min_dot={pass.MinFacetDot:R} explicit_rad={angle:R} vertex_vector={pass.MaxVertexVectorError:R} length_squared={pass.MaxVertexLengthSquaredError:R} cells={pass.Cells} absent=1 tight_rejected=1");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,$"conical-normal-{degrees}-{pose}.txt"),record+Environment.NewLine);
        }
    }

    [Fact]
    public void ReversedFaceNeedsBothReversedNormalsAndWinding()
    {
        const double alpha=Math.PI/4;
        var (a,b,c,na,nb,nc)=Patch(alpha);
        Assert.Equal(Oracle.Outcome.Certified,Oracle.CertifyNormals(a,c,b,Scale(na,-1),Scale(nc,-1),Scale(nb,-1),default,Z,alpha,false,0.4).Status);
        Assert.Equal(Oracle.Outcome.Violation,Oracle.CertifyNormals(a,c,b,na,nc,nb,default,Z,alpha,true,null).Status);
        Assert.Equal(Oracle.Outcome.Violation,Oracle.CertifyNormals(a,b,c,Scale(na,-1),Scale(nb,-1),Scale(nc,-1),default,Z,alpha,false,null).Status);
    }

    [Fact]
    public void CorrectDirectionWrongLengthAndCylindricalOrReversedNormalsFail()
    {
        const double alpha=Math.PI/4;
        var (a,b,c,na,nb,nc)=Patch(alpha);
        foreach(var wrong in new[]{Scale(na,1.01),Scale(na,-1),new MeshPoint(Math.Cos(Theta),-Math.Sin(Theta),0)})
            Assert.Equal(Oracle.Outcome.Violation,Oracle.CertifyNormals(a,b,c,wrong,nb,nc,default,Z,alpha,true,null).Status);
    }

    [Fact]
    public void InteriorNormalViolationDespiteAllVerticesPassingExplicitAngle()
    {
        const double alpha=Math.PI/4,q=0.2;
        double t=Math.Sqrt(1-q*q),angle=54*Math.PI/180;
        double phi0=-Math.PI/3,phi1=Math.PI/3,phi2=70*Math.PI/180;
        // Three exact cone points on the independently specified tilted
        // plane q*x+t*z=1. Downward facet f=(-q,0,-t) has the smallest
        // analytic normal dot at azimuth zero, inside edge A-B, not at a vertex.
        MeshPoint OnPlane(double phi)=>Point(alpha,1/(q*Math.Cos(phi)+t),phi);
        var a=OnPlane(phi0);var b=OnPlane(phi1);var c=OnPlane(phi2);
        var na=Normal(alpha,phi0);var nb=Normal(alpha,phi1);var nc=Normal(alpha,phi2);
        var facet=new MeshPoint(-q,0,-t);
        foreach(var normal in new[]{na,nb,nc})Assert.True(Dot(facet,normal)>Math.Cos(angle));
        Assert.True(Dot(facet,Normal(alpha,0))<Math.Cos(angle));
        // K<0: vertex-only concavity shortcut is forbidden for this case.
        Assert.True(Math.Cos(angle)+Math.Sin(alpha)*Dot(facet,Z)<0);
        if(Dot(IndependentGeometricDeviationOracle.FacetNormal(a,b,c),facet)<0)
        { (b,c)=(c,b);(nb,nc)=(nc,nb); }
        Assert.Equal(Oracle.Outcome.Inconclusive,Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,angle,maxCells:1).Status);
        var result=Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,angle);
        Assert.Equal(Oracle.Outcome.Violation,result.Status);
        Assert.True(result.MinFacetDot<Math.Cos(angle));
    }

    [Fact]
    public void UndefinedInteriorRadialDirectionDoesNotCertify()
    {
        const double alpha=Math.PI/4;
        double phi=2*Math.PI/3;
        var a=Point(alpha,1,0);var b=Point(alpha,1,-phi);var c=Point(alpha,1,phi);
        var na=Normal(alpha,0);var nb=Normal(alpha,-phi);var nc=Normal(alpha,phi);
        // Downward facet and all vertex normals have positive dot, but the
        // radial projected hull covers the axis: no normal at an interior point.
        Assert.Equal(Oracle.Outcome.Inconclusive,Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,null,maxDepth:4).Status);
        Assert.Equal(Oracle.Outcome.Inconclusive,Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,null,maxCells:1).Status);
    }

    [Fact]
    public void InvalidReferenceWindingAndAngleInputsFailClosed()
    {
        const double alpha=Math.PI/4;
        var (a,b,c,na,nb,nc)=Patch(alpha);
        Assert.Throws<ArgumentException>(()=>Oracle.CertifyNormals(a,b,c,na,nb,nc,default,default,alpha,true,null));
        Assert.Throws<ArgumentException>(()=>Oracle.CertifyNormals(a,a,c,na,na,nc,default,Z,alpha,true,null));
        Assert.Throws<ArgumentException>(()=>Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Scale(Z,-1),alpha,true,null));
        foreach(double angle in new[]{0d,-0.1,Math.PI/2,double.NaN,double.PositiveInfinity})
            Assert.Throws<ArgumentException>(()=>Oracle.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,angle));
        Assert.Throws<ArgumentException>(()=>Oracle.CertifyNormals(a,b,c,new(double.NaN,0,0),nb,nc,default,Z,alpha,true,null));
    }
}
