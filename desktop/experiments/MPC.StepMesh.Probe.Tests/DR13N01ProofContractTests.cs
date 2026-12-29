using System.Reflection;
using MPC.Mesh.Contract;
using Xunit.Abstractions;
using Old=global::MPC.StepMesh.Probe.Tests.DR12N01LegacyConeOracle;
using Current=global::MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

public sealed class DR13N01ProofContractTests
{
    private readonly ITestOutputHelper output;
    public DR13N01ProofContractTests(ITestOutputHelper output)=>this.output=output;
    private static readonly MeshPoint Z=new(0,0,1);
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private static MeshPoint Place(MeshPoint o,MeshPoint p)=>new(
        o.X+p.X*U.X+p.Y*V.X+p.Z*N.X,
        o.Y+p.X*U.Y+p.Y*V.Y+p.Z*N.Y,
        o.Z+p.X*U.Z+p.Y*V.Z+p.Z*N.Z);
    private void Record(string name,string value)
    {
        output.WriteLine(value);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir,name),value+Environment.NewLine);
        }
    }

    [Fact]
    public void D1FixedSeedOldAndNewDecisionsDoNotReverse()
    {
        const uint seed=0xD120013;
        const int cases=192,cap=512;
        uint state=seed;
        // Explicit LCG avoids depending on a framework Random implementation.
        double Next(){state=unchecked(1664525u*state+1013904223u);return state/4294967296d;}
        int[,] deviation=new int[3,3],normal=new int[3,3];
        int Index(string value)=>value switch
        {
            "Certified"=>0,"Violation"=>1,"Inconclusive"=>2,
            _=>throw new InvalidOperationException("Unknown oracle outcome.")
        };
        for(int i=0;i<cases;i++)
        {
            double alpha=(1+84*Next())*Math.PI/180;
            double h0=1+99*Next(),h1=h0*(1.1+6*Next());
            double theta=.02+.70*Next(),center=-1+2*Next();
            int pose=i%3;
            var o=pose==2?new MeshPoint(900000,-900000,900000):pose==1?new MeshPoint(137,-211,89):default;
            var axis=pose==0?Z:N;
            MeshPoint Point(double h,double phi)
            {
                MeshPoint p=new(h*Math.Tan(alpha)*Math.Cos(phi),h*Math.Tan(alpha)*Math.Sin(phi),h);
                return pose==0?p:Place(o,p);
            }
            MeshPoint Normal(double phi)
            {
                MeshPoint p=new(Math.Cos(alpha)*Math.Cos(phi),Math.Cos(alpha)*Math.Sin(phi),-Math.Sin(alpha));
                return pose==0?p:Place(default,p);
            }
            var a=Point(h1,center-theta);var b=Point(h0,center+theta);var c=Point(h1,center+theta);
            var na=Normal(center-theta);var nb=Normal(center+theta);var nc=nb;
            bool forward=i%2==0;
            if(!forward)
            {
                (b,c)=(c,b);(nb,nc)=(nc,nb);
                MeshPoint Neg(MeshPoint p)=>new(-p.X,-p.Y,-p.Z);
                na=Neg(na);nb=Neg(nb);nc=Neg(nc);
            }
            double sag=h1*Math.Sin(alpha)*(1-Math.Cos(theta));
            double chord=(i%4) switch {0=>.8*sag,1=>1.2*sag,2=>2*h1, _=>.99*sag};
            double k=Math.Tan(alpha)*Math.Cos(theta);
            double dot=(Math.Cos(alpha)*Math.Cos(theta)+k*Math.Sin(alpha))/Math.Sqrt(1+k*k);
            double exactAngle=Math.Acos(Math.Clamp(dot,-1,1));
            double? angle=(i%4) switch {0=>.75*exactAngle,1=>Math.Min(1.55,1.2*exactAngle+1e-5),2=>null,_=>1.55};
            var od=Old.Certify(a,b,c,o,axis,alpha,chord,maxCells:cap);
            var nd=Current.Certify(a,b,c,o,axis,alpha,chord,maxCells:cap);
            var on=Old.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,forward,angle,maxCells:cap);
            var nn=Current.CertifyNormals(a,b,c,na,nb,nc,o,axis,alpha,forward,angle,maxCells:cap);
            deviation[Index(od.Status.ToString()),Index(nd.Status.ToString())]++;
            normal[Index(on.Status.ToString()),Index(nn.Status.ToString())]++;
            if(od.Status!=Old.Outcome.Inconclusive)Assert.Equal(od.Status.ToString(),nd.Status.ToString());
            if(on.Status!=Old.Outcome.Inconclusive)Assert.Equal(on.Status.ToString(),nn.Status.ToString());
        }
        foreach(var counts in new[]{deviation,normal})
        {
            Assert.Equal(cases,counts.Cast<int>().Sum());
            Assert.True(counts[0,0]>0);Assert.True(counts[1,1]>0);
            Assert.Equal(0,counts[0,1]+counts[1,0]+counts[0,2]+counts[1,2]);
        }
        Assert.True(deviation[2,0]+normal[2,0]>0);
        string Counts(int[,] a)=>string.Join(",",a.Cast<int>());
        Record("dr13-n01-d1.txt",FormattableString.Invariant($"DR13_N01_D1_PASS seed={seed:X8} cases={cases} max_cells={cap} deviation={Counts(deviation)} normal={Counts(normal)} reversals=0 lost_decisions=0"));
    }

    // Reflection exercises implementation-level interval guards without
    // making test entry points part of active prototype admission.
    private static Type Nested(string name)=>typeof(Current).GetNestedType(name,BindingFlags.NonPublic)
        ??throw new InvalidOperationException("Missing oracle nested type: "+name);
    private static object New(string type,params object[] args)=>Activator.CreateInstance(Nested(type),
        BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,args,null)
        ??throw new InvalidOperationException("Missing oracle constructor: "+type);
    private static object Interval(double lo,double hi)=>New("I",lo,hi);
    private static object Exact(double x)=>Interval(x,x);
    private static object Vector(double x,double y,double z)=>New("V",Exact(x),Exact(y),Exact(z));
    private static Array Points(params MeshPoint[] radial)
    {
        Array points=Array.CreateInstance(Nested("P"),radial.Length);
        for(int i=0;i<radial.Length;i++)
            points.SetValue(New("P",Vector(radial[i].X,radial[i].Y,radial[i].Z),Exact(1)),i);
        return points;
    }
    private static object? Call(string name,params object[] args)=>
        (typeof(Current).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)
            ??throw new InvalidOperationException("Missing oracle method: "+name)).Invoke(null,args);

    [Fact]
    public void B3ZeroStraddlingCoefficientUsesFallback()
    {
        // t=.48, s=+1, A in [-.481,-.479] -> K straddles zero.
        // Positive radial dots would permit the shortcut if sign were ignored.
        Array points=Points(new(1,0,0),new(2,0,0),new(1,.1,0));
        bool crossing=Assert.IsType<bool>(Call("CoupledNormalSupport",points,Vector(.6,0,-.8),
            Exact(.8),Interval(-.481,-.479),Exact(1),.48));
        bool positive=Assert.IsType<bool>(Call("CoupledNormalSupport",points,Vector(.6,0,-.8),
            Exact(.8),Interval(-.471,-.469),Exact(1),.48));
        Assert.False(crossing);Assert.True(positive);
        // End-to-end: downward horizontal facet, reference dot sin(alpha)
        // over the whole off-axis triangle. Limits on either side of equality.
        double alpha=Math.PI/4;
        MeshPoint P(double phi)=>new(Math.Tan(alpha)*Math.Cos(phi),Math.Tan(alpha)*Math.Sin(phi),1);
        MeshPoint Q(double phi)=>new(Math.Cos(alpha)*Math.Cos(phi),Math.Cos(alpha)*Math.Sin(phi),-Math.Sin(alpha));
        var a=P(0);var b=P(Math.PI/3);var c=P(Math.PI/6);
        var na=Q(0);var nb=Q(Math.PI/3);var nc=Q(Math.PI/6);
        var loose=Current.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,alpha+1e-4,maxCells:1);
        var tight=Current.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,alpha-1e-4,maxCells:1);
        var boundary=Current.CertifyNormals(a,b,c,na,nb,nc,default,Z,alpha,true,alpha,maxCells:1);
        Assert.Equal(Current.Outcome.Certified,loose.Status);
        Assert.Equal(Current.Outcome.Violation,tight.Status);
        Assert.NotEqual(Current.Outcome.Violation,boundary.Status);
        Record("dr13-n01-b3.txt",$"DR13_N01_B3_PASS crossing_shortcut=0 positive_shortcut=1 loose=Certified tight=Violation boundary={boundary.Status}");
    }

    [Fact]
    public void B4CancellingAndZeroDirectionsRetainConservativeBound()
    {
        const double oldLower=-.50000000000001;
        foreach(var points in new[]{
            Points(new(1,0,0),new(-1,0,0),new(0,1,0)),
            Points(new(1,0,0),new(-1,0,0),new(0,0,0))})
        {
            double lower=Assert.IsType<double>(Call("CoupledLower",points,Exact(.5),Exact(Math.Sqrt(.75)),oldLower,.1));
            Assert.Equal(oldLower,lower);
        }
        // Three cone vertices, opposite radial directions, axis on an edge.
        // The radial midpoint has F=-sin(alpha), so a .1 budget is invalid.
        var a=new MeshPoint(1,0,1);var b=new MeshPoint(-1,0,1);var c=new MeshPoint(0,1,1);
        var root=Current.Certify(a,b,c,default,Z,Math.PI/4,.1,maxCells:1);
        var full=Current.Certify(a,b,c,default,Z,Math.PI/4,.1);
        Assert.Equal(Current.Outcome.Inconclusive,root.Status);
        Assert.Equal(Current.Outcome.Violation,full.Status);
        Record("dr13-n01-b4.txt","DR13_N01_B4_PASS cancelling=1 zero=1 retained_bound=1 root=Inconclusive full=Violation");
    }
}
