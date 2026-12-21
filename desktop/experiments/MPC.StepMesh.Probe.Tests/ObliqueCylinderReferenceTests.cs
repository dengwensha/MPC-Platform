using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Independent reference import only; no new producer or fixture admission.
public sealed class ObliqueCylinderReferenceTests
{
    private const string Hash="B36C53660B5BEAFC2BFEF4331984EB602C033066F735E8D9A67B02224287AB05";
    private const double R=50,H=50,PositionReserve=1e-8,DirectionReserve=1e-10;
    private static readonly MeshPoint O=new(11,-7,19);
    private static readonly MeshPoint N=new(2d/3,2d/3,1d/3);
    private static readonly MeshPoint U=new(2d/3,-1d/3,-2d/3);
    private static readonly MeshPoint V=new(-1d/3,2d/3,-2d/3);
    private readonly ITestOutputHelper _output;
    public ObliqueCylinderReferenceTests(ITestOutputHelper output)=>_output=output;
    private static byte[] Source()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","T003_OBLIQUE_R50.step"));
    private static StepCanonicalGeometryPreview Import(byte[] bytes)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded,result.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
    }
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Vector(Vector3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static MeshPoint Top(MeshPoint o)=>new(o.X+H*N.X,o.Y+H*N.Y,o.Z+H*N.Z);
    private static void Require(bool condition,string code)
    {if(!condition)throw new InvalidDataException(code);}
    private static bool Near(double a,double b)=>Math.Abs(a-b)<=PositionReserve;
    private static bool NearPoint(MeshPoint a,MeshPoint b)=>Length(Sub(a,b))<=PositionReserve;
    private static bool Parallel(MeshPoint a,MeshPoint b)=>Length(Cross(a,b))<=DirectionReserve&&Math.Abs(Math.Abs(Dot(a,b))-1)<=DirectionReserve;

    private static void VerifyReference(StepCanonicalGeometryPreview g,MeshPoint origin,double radius,
        string topId="#10",string bottomId="#55")
    {
        Require(g.Root=="#98"&&g.SourceFaces.Keys.OrderBy(x=>x,StringComparer.Ordinal)
            .SequenceEqual(new[]{"#10","#101","#55","#89"}),"REFERENCE_SOURCE_LINK");
        Require(g.Assembly.Topology.Faces.Count==4&&g.Assembly.Topology.Edges.Count==6&&
            g.Assembly.Topology.Vertices.Count==4,"REFERENCE_TOPOLOGY");
        Require(g.SourceFaces.Values.Select(f=>f.Id).Distinct().Count()==4&&
            g.SourceFaces.Values.All(f=>f.InnerLoopUses.Count==0),"REFERENCE_TOPOLOGY");
        foreach(string id in new[]{"#89","#101"})
        {
            var face=g.SourceFaces[id];
            Require(face.Surface is Cylinder3D,"REFERENCE_SURFACE");
            var c=(Cylinder3D)face.Surface;
            Require(Parallel(Vector(c.AxisDirection),N)&&
                Length(Cross(Sub(Point(c.AxisOrigin),origin),N))<=PositionReserve&&
                Near(c.Radius,radius)&&face.Orientation==FaceOrientation.Forward,"REFERENCE_CYLINDER");
            Require(face.OuterLoopUse.Loop.EdgeUses.Count==4&&
                face.OuterLoopUse.Loop.EdgeUses.Count(e=>e.Edge.Curve is Circle3D)==2&&
                face.OuterLoopUse.Loop.EdgeUses.Count(e=>e.Edge.Curve is Line3D)==2,"REFERENCE_TRIM");
        }
        foreach(var (id,center,sign) in new[]{(topId,Top(origin),1),(bottomId,origin,-1)})
        {
            var face=g.SourceFaces[id];
            Require(face.Surface is Plane3D,"REFERENCE_SURFACE");
            var plane=(Plane3D)face.Surface;
            var normal=Scale(Vector(plane.Normal),face.Orientation==FaceOrientation.Forward?1:-1);
            Require(NearPoint(Point(plane.Origin),center)&&Length(Sub(normal,Scale(N,sign)))<=DirectionReserve,"REFERENCE_CAP");
            Require(face.OuterLoopUse.Loop.EdgeUses.Count==2&&
                face.OuterLoopUse.Loop.EdgeUses.All(e=>e.Edge.Curve is Circle3D),"REFERENCE_TRIM");
        }
        foreach(var edge in g.Assembly.Topology.Edges)
        {
            var a=Sub(Point(edge.StartVertex.Position),origin);var b=Sub(Point(edge.EndVertex.Position),origin);
            foreach(var q in new[]{a,b})
                Require(Near(Math.Abs(Dot(q,U)),radius)&&Near(Dot(q,V),0)&&
                    (Near(Dot(q,N),0)||Near(Dot(q,N),H)),"REFERENCE_SEAM_VERTEX");
            if(edge.Curve is Circle3D arc)
            {
                Require(Near(arc.Radius,radius)&&Parallel(Vector(arc.Normal),N)&&
                    (NearPoint(Point(arc.Center),origin)||NearPoint(Point(arc.Center),Top(origin)))&&
                    Near(Dot(a,N),Dot(b,N))&&Near(Dot(a,U),-Dot(b,U)),"REFERENCE_ARC");
            }
            else if(edge.Curve is Line3D line)
            {
                Require(Parallel(Vector(line.Direction),N)&&Near(Length(Sub(a,b)),H)&&
                    Near(Dot(a,U),Dot(b,U)),"REFERENCE_SEAM");
            }
            else throw new InvalidDataException("REFERENCE_TRIM");
        }
    }

    [Fact]
    public void ImportedFixtureMatchesIndependentReferenceAndOriginalTopology()
    {
        byte[] bytes=Source();
        Assert.Equal(Hash,Convert.ToHexString(SHA256.HashData(bytes)));
        var g=Import(bytes);
        Assert.Equal(Hash,g.Fingerprint);
        VerifyReference(g,O,R);
        // The source graph is preserved, independently re-import the reviewed
        // original for discrete edge-use and face-orientation correspondence.
        byte[] original=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden","T003_CYLINDER.step"));
        Assert.Equal(StepMeshPreviewService.ReviewedCylinderSourceFingerprint,Convert.ToHexString(SHA256.HashData(original)));
        var baseline=Import(original);
        foreach(var id in g.SourceFaces.Keys)
        {
            var before=baseline.SourceFaces[id];var after=g.SourceFaces[id];
            Assert.Equal(before.Orientation,after.Orientation);
            Assert.Equal(before.OuterLoopUse.Direction,after.OuterLoopUse.Direction);
            Assert.Equal(before.OuterLoopUse.Loop.EdgeUses.Select(x=>(x.Direction,x.Edge.Curve.GetType())).ToArray(),
                after.OuterLoopUse.Loop.EdgeUses.Select(x=>(x.Direction,x.Edge.Curve.GetType())).ToArray());
        }
        string record=FormattableString.Invariant($"OBLIQUE_STEP_REFERENCE_PASS sha256={g.Fingerprint} root={g.Root} faces={g.SourceFaces.Count} edges={g.Assembly.Topology.Edges.Count} vertices={g.Assembly.Topology.Vertices.Count} radius_mm={R:R} height_mm={H:R}");
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"oblique-step-reference.txt"),record+Environment.NewLine);
        }
    }

    [Fact]
    public void WrongAnalyticReferenceAndFaceAssociationAreRejected()
    {
        var g=Import(Source());
        Assert.Equal("REFERENCE_CYLINDER",Assert.Throws<InvalidDataException>(()=>VerifyReference(g,new(12,-7,19),R)).Message);
        Assert.Equal("REFERENCE_CYLINDER",Assert.Throws<InvalidDataException>(()=>VerifyReference(g,O,R+1)).Message);
        Assert.Equal("REFERENCE_CAP",Assert.Throws<InvalidDataException>(()=>VerifyReference(g,O,R,"#55","#10")).Message);
    }

    [Fact]
    public void MalformedDirectionDoesNotPublishCanonicalGeometry()
    {
        string source=Encoding.Latin1.GetString(Source());
        var pattern=new Regex(@"#77\s*=\s*DIRECTION\s*\([^;]+;");
        Assert.Single(pattern.Matches(source).Cast<Match>());
        string changed=pattern.Replace(source,"#77 = DIRECTION ( 'NONE', 0.0 ) ;");
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(Encoding.Latin1.GetBytes(changed));
        Assert.False(result.Succeeded);Assert.Null(result.Geometry);
        Assert.Equal("GEOMETRY_MALFORMED_PARAMETERS",result.DiagnosticCode);
    }

    [Fact]
    public void NewSourceRemainsRejectedByExistingMeshAndViewerPaths()
    {
        var bytes=Source();VerifyReference(Import(bytes),O,R);
        using var stream=new MemoryStream(bytes,false);
        var result=StepMeshPreviewService.CreateViewerFromStream(stream);
        Assert.False(result.Succeeded);Assert.Null(result.Preview);
        Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",result.DiagnosticCode);
        var headless=StepMeshPreviewService.CreateCylinderForProbe(bytes);
        Assert.False(headless.Succeeded);Assert.Null(headless.Preview);
        Assert.Equal("MESH_UNSUPPORTED_CYLINDER_SOLID",headless.DiagnosticCode);
    }
}
