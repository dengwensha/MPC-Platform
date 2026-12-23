using MPC.Mesh.Contract;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

public sealed class IndependentConicalTrimOracleTests
{
    private static readonly MeshPoint N=new(-1d/3,2d/3,2d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,2d/3);
    private static readonly MeshPoint V=new(2d/3,2d/3,-1d/3);
    private readonly ITestOutputHelper _output;
    public IndependentConicalTrimOracleTests(ITestOutputHelper output)=>_output=output;
    private sealed record Fixture(MeshPoint Apex,MeshPoint Axis,MeshPoint Seam,MeshPoint Other,
        double Alpha,int Segments,MeshPoint[] Positions,int[] Indices,int[] Faces)
    {
        internal double R0=>Math.Tan(Alpha);
        internal double R1=>2*R0;
        internal double Sag=>R1*(1-Math.Cos(Math.PI/(4*Segments)));
        internal double Chord=>1.25*Sag;
        internal MeshPoint Place(double x,double y,double z)=>new(
            Apex.X+x*Seam.X+y*Other.X+z*Axis.X,Apex.Y+x*Seam.Y+y*Other.Y+z*Axis.Y,
            Apex.Z+x*Seam.Z+y*Other.Z+z*Axis.Z);
        internal MeshSnapshot Mesh()=>new(Guid.NewGuid(),MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp,Positions,Indices,faceIndices:Faces);
    }
    private static Fixture Make(int degrees=45,int pose=0,int segments=4)
    {
        int stride=segments+1;
        var f=new Fixture(pose==0?default:new(900000,-900000,900000),
            pose==0?new(0,0,1):N,pose==0?new(1,0,0):U,pose==0?new(0,1,0):V,
            degrees*Math.PI/180,segments,new MeshPoint[2*stride+2],Array.Empty<int>(),Array.Empty<int>());
        for(int i=0;i<stride;i++)
        {
            double phi=(Math.PI/2)*i/segments;
            f.Positions[i]=f.Place(f.R0*Math.Cos(phi),f.R0*Math.Sin(phi),1);
            f.Positions[stride+i]=f.Place(f.R1*Math.Cos(phi),f.R1*Math.Sin(phi),2);
        }
        int low=2*stride,high=low+1;f.Positions[low]=f.Place(0,0,1);f.Positions[high]=f.Place(0,0,2);
        var ind=new List<int>();var faces=new List<int>();
        void Tri(int role,int a,int b,int c){ind.AddRange(new[]{a,b,c});faces.Add(role);}
        void Quad(int role,int a,int b,int c,int d,bool alternate)
        {if(alternate){Tri(role,a,b,d);Tri(role,b,c,d);}else{Tri(role,a,b,c);Tri(role,a,c,d);}}
        for(int i=0;i<segments;i++)
        {
            Quad(0,i,i+1,stride+i+1,stride+i,i%2==1);
            Tri(1,low,i+1,i);Tri(2,high,stride+i,stride+i+1);
        }
        Quad(3,low,0,stride,high,true);
        Quad(4,low,high,2*stride-1,stride-1,false);
        return f with {Indices=ind.ToArray(),Faces=faces.ToArray()};
    }
    private static IndependentConicalTrimOracle.Coverage[] Verify(Fixture f,double? chord=null)=>
        IndependentConicalTrimOracle.Verify(f.Mesh(),f.Apex,f.Axis,f.Seam,f.Alpha,1,2,chord??f.Chord);
    private static void Reject(string code,Action action)=>
        Assert.Equal(code,Assert.Throws<InvalidDataException>(action).Message);
    private static void Near(double expected,double actual)=>
        Assert.InRange(Math.Abs(expected-actual),0d,1e-6);

    [Theory]
    [InlineData(45,0,4)]
    [InlineData(45,1,8)]
    [InlineData(5,0,8)]
    [InlineData(5,1,4)]
    public void FiveTrimChartsMatchIndependentAnalyticAndChordPolygonAreas(int degrees,int pose,int segments)
    {
        var f=Make(degrees,pose,segments);var r=Verify(f);
        double delta=Math.PI/(2*segments),slantSquaredDiff=3/Math.Pow(Math.Cos(f.Alpha),2);
        double[] chart={slantSquaredDiff*segments*Math.Sin(delta*Math.Sin(f.Alpha))/2,
            f.R0*f.R0*segments*Math.Sin(delta)/2,f.R1*f.R1*segments*Math.Sin(delta)/2,
            (f.R0+f.R1)/2,(f.R0+f.R1)/2};
        double[] analytic={Math.PI*(f.R0+f.R1)/(4*Math.Cos(f.Alpha)),
            Math.PI*f.R0*f.R0/4,Math.PI*f.R1*f.R1/4,(f.R0+f.R1)/2,(f.R0+f.R1)/2};
        int[] boundary={2*segments+2,segments+2,segments+2,4,4};
        Assert.Equal(5,r.Length);Assert.Equal(4*segments+4,f.Mesh().TriangleCount);
        for(int i=0;i<5;i++)
        {Near(chart[i],r[i].ChartArea);Near(analytic[i],r[i].AnalyticArea);Assert.Equal(boundary[i],r[i].BoundaryEdges);}
        string[] records=r.Select((x,i)=>FormattableString.Invariant(
            $"CONICAL_TRIM_CERTIFICATE_PASS semi_deg={degrees} pose={pose} segments={segments} face={i} chart_mm2={x.ChartArea:R} analytic_mm2={x.AnalyticArea:R} boundary_edges={x.BoundaryEdges}")).ToArray();
        foreach(string record in records)_output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,$"conical-trim-{degrees}-{pose}.txt"),records);}
    }

    [Fact]
    public void RingVertexOutsideReferenceSectorOrHeightRejected()
    {
        var outside=Make();outside.Positions[1]=outside.Place(outside.R0*Math.Cos(0.2),-outside.R0*Math.Sin(0.2),1);
        Reject("CONE_TRIM_VERTEX",()=>Verify(outside));
        var axial=Make();axial.Positions[axial.Segments+1]=axial.Place(axial.R1,0,2.01);
        Reject("CONE_TRIM_VERTEX",()=>Verify(axial));
    }

    [Fact]
    public void SameAreaSwappedRadialFaceRolesDoNotPass()
    {
        var f=Make();var r=Verify(f);Near(r[3].ChartArea,r[4].ChartArea);
        var roles=f.Faces.Select(x=>x==3?4:x==4?3:x).ToArray();
        Reject("CONE_TRIM_COVERAGE",()=>Verify(f with {Faces=roles}));
    }

    [Fact]
    public void MissingDuplicateOrReversedTrianglesRejected()
    {
        var f=Make();
        Reject("CONE_TRIM_TOPOLOGY",()=>Verify(f with {Indices=f.Indices[3..],Faces=f.Faces[1..]}));
        Reject("CONE_TRIM_TOPOLOGY",()=>Verify(f with
        {Indices=f.Indices.Concat(f.Indices.Take(3)).ToArray(),Faces=f.Faces.Append(f.Faces[0]).ToArray()}));
        (f.Indices[1],f.Indices[2])=(f.Indices[2],f.Indices[1]);
        Reject("CONE_TRIM_TOPOLOGY",()=>Verify(f));
    }

    [Fact]
    public void NearCoincidentButUnweldedSeamRejectedWithoutRepair()
    {
        var f=Make();int id=f.Indices[0];var p=f.Positions[id];
        f.Indices[0]=f.Positions.Length;
        Reject("CONE_TRIM_TOPOLOGY",()=>Verify(f with {Positions=f.Positions.Append(new MeshPoint(p.X,p.Y+1e-10,p.Z)).ToArray()}));
    }

    [Fact]
    public void DisconnectedClosedDuplicatePartRejected()
    {
        var f=Make();int count=f.Positions.Length;
        var copy=f.Positions.Select(p=>new MeshPoint(p.X+10,p.Y,p.Z)).ToArray();
        Reject("CONE_TRIM_TOPOLOGY",()=>Verify(f with
        {
            Positions=f.Positions.Concat(copy).ToArray(),
            Indices=f.Indices.Concat(f.Indices.Select(i=>i+count)).ToArray(),
            Faces=f.Faces.Concat(f.Faces).ToArray()
        }));
    }

    [Fact]
    public void TightBoundaryChordAndMismatchedRingAzimuthReject()
    {
        var f=Make();Reject("CONE_TRIM_CHORD",()=>Verify(f,f.Sag/2));
        int id=f.Segments+2;double phi=Math.PI/(2*f.Segments)+0.01;
        f.Positions[id]=f.Place(f.R1*Math.Cos(phi),f.R1*Math.Sin(phi),2);
        Reject("CONE_TRIM_PAIR",()=>Verify(f));
    }

    [Fact]
    public void WrongCapRoleCenterAndReferenceFrameReject()
    {
        var f=Make();
        Reject("CONE_TRIM_COVERAGE",()=>Verify(f with {Faces=f.Faces.Select(x=>x==1?2:x==2?1:x).ToArray()}));
        f.Positions[^1]=f.Place(0.01,0,2);
        Reject("CONE_TRIM_CENTER",()=>Verify(f));
        var clean=Make();Reject("CONE_TRIM_SCOPE",()=>Verify(clean with {Seam=clean.Axis}));
    }
}
