using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Independent reference import only. No producer, Worker admission or general STEP claim.
public sealed class ConicalStepReferenceTests
{
    private const string Hash="56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2";
    private const double Eps=1e-8;
    private static readonly MeshPoint[] Vertices={new(0,0,1),new(1,0,1),new(0,1,1),new(0,0,2),new(2,0,2),new(0,2,2)};
    private static readonly (int,int)[] Edges={(0,1),(1,2),(2,0),(0,3),(3,4),(4,5),(5,3),(1,4),(2,5)};
    private readonly ITestOutputHelper _output;
    public ConicalStepReferenceTests(ITestOutputHelper output)=>_output=output;
    private static byte[] Source()=>File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","RU-QuarterCone.step"));
    private static StepCanonicalGeometryPreview Import(byte[] bytes)
    {
        var r=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(r.Succeeded,r.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(r.Geometry);
    }
    private static MeshPoint P(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint V(Vector3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Norm(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static bool Near(double a,double b)=>Math.Abs(a-b)<=Eps;
    private static bool NearPoint(MeshPoint a,MeshPoint b)=>Norm(Sub(a,b))<=Eps;
    private static void Require(bool valid,string code){if(!valid)throw new InvalidDataException(code);}
    private static int Vertex(Point3D p)
    {
        int[] matches=Enumerable.Range(0,Vertices.Length).Where(i=>NearPoint(P(p),Vertices[i])).ToArray();
        Require(matches.Length==1,"CONE_REFERENCE_VERTEX");return matches[0];
    }
    private static (int,int) Key(int a,int b)=>(Math.Min(a,b),Math.Max(a,b));
    private static IEnumerable<(int,int)> Loop(int[] ids)=>ids.Select((a,i)=>(a,ids[(i+1)%ids.Length]));
    private static void Verify(StepCanonicalGeometryPreview g,double semi=Math.PI/4,string top="#802")
    {
        Require(g.Root=="#1000"&&g.SourceFaces.Keys.OrderBy(x=>x,StringComparer.Ordinal)
            .SequenceEqual(new[]{"#801","#802","#803","#804","#805"}),"CONE_REFERENCE_SOURCE");
        var t=g.Assembly.Topology;
        Require(t.Faces.Count==5&&t.Edges.Count==9&&t.Vertices.Count==6&&
            g.SourceFaces.Values.Select(x=>x.Id).Distinct().Count()==5&&
            t.Vertices.Select(x=>Vertex(x.Position)).Distinct().Count()==6,"CONE_REFERENCE_TOPOLOGY");
        Require(g.Assembly.Solid.OuterShell.IsClosed&&g.Assembly.Solid.InnerShells.Count==0,"CONE_REFERENCE_SHELL");

        var coneFace=g.SourceFaces["#805"];
        Require(coneFace.Surface is Cone3D,"CONE_REFERENCE_SURFACE");
        var c=(Cone3D)coneFace.Surface;
        Require(NearPoint(P(c.Apex),default)&&NearPoint(V(c.AxisDirection),new(0,0,1))&&
            Near(c.SemiAngle,semi),"CONE_REFERENCE_CONE");
        foreach(int id in new[]{1,2,4,5})
        {
            MeshPoint v=Vertices[id];
            Require(Near(Math.Sqrt(v.X*v.X+v.Y*v.Y),v.Z*Math.Tan(c.SemiAngle)),"CONE_REFERENCE_RADIUS");
        }
        foreach(var (id,origin,normal) in new[]{("#801",Vertices[0],new MeshPoint(0,0,-1)),
            (top,Vertices[3],new MeshPoint(0,0,1)),("#803",Vertices[0],new MeshPoint(0,-1,0)),
            ("#804",Vertices[0],new MeshPoint(-1,0,0))})
        {
            var f=g.SourceFaces[id];
            Require(f.Surface is Plane3D,"CONE_REFERENCE_SURFACE");
            var plane=(Plane3D)f.Surface;
            Require(NearPoint(P(plane.Origin),origin)&&NearPoint(V(plane.Normal),normal),"CONE_REFERENCE_PLANE");
        }

        var actual=new HashSet<(int,int)>();
        foreach(var edge in t.Edges)
        {
            int a=Vertex(edge.StartVertex.Position),b=Vertex(edge.EndVertex.Position);
            var key=Key(a,b);
            Require(actual.Add(key)&&Edges.Any(e=>Key(e.Item1,e.Item2)==key),"CONE_REFERENCE_EDGE");
            if(key==(1,2)||key==(4,5))
            {
                Require(edge.Curve is Circle3D,"CONE_REFERENCE_ARC");
                var arc=(Circle3D)edge.Curve;
                int center=key==(1,2)?0:3;
                Require(NearPoint(P(arc.Center),Vertices[center])&&NearPoint(V(arc.Normal),new(0,0,1))&&
                    Near(arc.Radius,center==0?1:2),"CONE_REFERENCE_ARC");
            }
            else
            {
                Require(edge.Curve is Line3D,"CONE_REFERENCE_LINE");
                var line=(Line3D)edge.Curve;
                var d=Sub(Vertices[b],Vertices[a]);
                Require(Norm(Cross(d,V(line.Direction)))<=Eps&&
                    Norm(Cross(Sub(Vertices[a],P(line.Origin)),V(line.Direction)))<=Eps&&
                    Near(Norm(V(line.Direction)),1),"CONE_REFERENCE_LINE");
            }
        }
        var oriented=new List<(int,int)>();
        foreach(var (id,loop) in new[]{("#801",new[]{0,2,1}),("#802",new[]{3,4,5}),
            ("#803",new[]{0,1,4,3}),("#804",new[]{0,3,5,2}),("#805",new[]{1,2,5,4})})
        {
            var f=g.SourceFaces[id];
            Require(f.Orientation==FaceOrientation.Forward&&f.InnerLoopUses.Count==0&&
                f.OuterLoopUse.Direction==LoopUseDirection.Forward,"CONE_REFERENCE_FACE");
            var uses=f.OuterLoopUse.Loop.EdgeUses.Select(e=>(Vertex(e.StartVertex.Position),Vertex(e.EndVertex.Position))).ToArray();
            Require(uses.Length==loop.Length&&Enumerable.Range(0,uses.Length).Any(shift=>
                Loop(loop).SequenceEqual(uses.Skip(shift).Concat(uses.Take(shift)))),"CONE_REFERENCE_TRIM");
            oriented.AddRange(uses);
        }
        Require(oriented.GroupBy(e=>Key(e.Item1,e.Item2)).Count()==9&&
            oriented.GroupBy(e=>Key(e.Item1,e.Item2)).All(es=>es.Count()==2&&es.First()==(es.Last().Item2,es.Last().Item1)),
            "CONE_REFERENCE_INCIDENCE");
    }

    [Fact]
    public void CapturedSourceMatchesIndependentCanonicalReference()
    {
        byte[] bytes=Source();
        Assert.Equal(4005,bytes.Length);
        Assert.Equal(Hash,Convert.ToHexString(SHA256.HashData(bytes)));
        var g=Import(bytes);Assert.Equal(Hash,g.Fingerprint);Verify(g);
        string record=$"CONICAL_STEP_REFERENCE_PASS sha256={g.Fingerprint} root={g.Root} faces={g.SourceFaces.Count} edges={g.Assembly.Topology.Edges.Count} vertices={g.Assembly.Topology.Vertices.Count} r0_mm=1 r1_mm=2 h0_mm=1 h1_mm=2 semi_deg=45";
        _output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir))
        {Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"conical-step-reference.txt"),record+Environment.NewLine);}
    }

    [Fact]
    public void WrongSemiAngleAndSwappedCapReferenceReject()
    {
        var g=Import(Source());
        Assert.Equal("CONE_REFERENCE_CONE",Assert.Throws<InvalidDataException>(()=>Verify(g,Math.PI/36)).Message);
        Assert.Equal("CONE_REFERENCE_PLANE",Assert.Throws<InvalidDataException>(()=>Verify(g,top:"#801")).Message);
    }

    [Fact]
    public void InvalidUnitsRejectAndDifferentCapturedBytesHaveDifferentIdentity()
    {
        byte[] bytes=Source();
        string source=Encoding.Latin1.GetString(bytes);
        const string unit="SI_UNIT(.MILLI.,.METRE.)";
        Assert.Contains(unit,source);
        var wrong=StepCanonicalGeometryPreviewService.ImportCaptured(Encoding.Latin1.GetBytes(source.Replace(unit,"SI_UNIT($,.METRE.)",StringComparison.Ordinal)));
        Assert.False(wrong.Succeeded);Assert.Null(wrong.Geometry);Assert.Equal("GEOMETRY_UNIT_CONTEXT",wrong.DiagnosticCode);
        byte[] changed=bytes.Append((byte)10).ToArray();
        var copy=Import(changed);Verify(copy);
        Assert.NotEqual(Hash,copy.Fingerprint);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(changed)),copy.Fingerprint);
    }

    [Fact]
    public void ExistingMeshPreviewRoutesDoNotAdmitCone()
    {
        byte[] bytes=Source();Verify(Import(bytes));
        using var stream=new MemoryStream(bytes,false);
        var viewer=StepMeshPreviewService.CreateViewerFromStream(stream);
        Assert.False(viewer.Succeeded);Assert.Null(viewer.Preview);Assert.Equal("MESH_UNSUPPORTED_PLANAR_SOLID",viewer.DiagnosticCode);
        var cylinder=StepMeshPreviewService.CreateCylinderForProbe(bytes);
        Assert.False(cylinder.Succeeded);Assert.Null(cylinder.Preview);Assert.Equal("MESH_UNSUPPORTED_CYLINDER_SOLID",cylinder.DiagnosticCode);
        var sphere=StepMeshPreviewService.CreateSphereForProbe(bytes);
        Assert.False(sphere.Succeeded);Assert.Null(sphere.Preview);Assert.Equal("MESH_UNSUPPORTED_SPHERE_SOLID",sphere.DiagnosticCode);
    }
}
