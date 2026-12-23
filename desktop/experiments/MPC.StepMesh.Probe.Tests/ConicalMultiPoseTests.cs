using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;

namespace MPC.StepMesh.Probe.Tests;

// Fixed analytic references are defined independently of the canonical producer.
public sealed class ConicalMultiPoseTests
{
    private static readonly string[] Roles={"#805","#801","#802","#803","#804"};
    private static readonly (int,int)[] Edges={(0,1),(1,2),(2,0),(0,3),(3,4),(4,5),(5,3),(1,4),(2,5)};
    private readonly ITestOutputHelper _output;
    public ConicalMultiPoseTests(ITestOutputHelper output)=>_output=output;
    private static (string Name,string Hash,int Bytes) Identity(int degrees,int pose)=>(degrees,pose) switch
    {
        (45,1)=>("RU-QuarterCone-45-Oblique.step","71BB757278C22B7D9B116EE15037B7B53EEB8665BC673025514DF3FFC7A87937",5039),
        (5,0)=>("RU-QuarterCone-5-Z.step","00D90535E2230FA5222C80D5196E70C191EF20AC3C5E709B39B67F73446375D0",4216),
        (5,1)=>("RU-QuarterCone-5-Oblique.step","504BCF27AA85D1F3A44B7E0114D97D772C18C019812D44AA34288690D1F0983B",5046),
        _=>throw new ArgumentException("CONE_MULTIPOSE_REFERENCE")
    };
    private sealed record Reference(int Degrees,int Pose,MeshPoint Apex,MeshPoint U,MeshPoint V,MeshPoint N)
    {
        internal double Alpha=>Degrees*Math.PI/180;
        internal double R=>Math.Tan(Alpha);
        internal double Chord=>Degrees==5?0.005:0.025;
        internal double ExplicitAngle=>(Degrees==5?8:10)*Math.PI/180;
        internal MeshPoint Vector(double x,double y,double z)=>new(x*U.X+y*V.X+z*N.X,x*U.Y+y*V.Y+z*N.Y,x*U.Z+y*V.Z+z*N.Z);
        internal MeshPoint Place(double x,double y,double z)
        {var p=Vector(x,y,z);return new(Apex.X+p.X,Apex.Y+p.Y,Apex.Z+p.Z);}
        internal MeshPoint[] Vertices=>new[]{Place(0,0,1),Place(R,0,1),Place(0,R,1),
            Place(0,0,2),Place(2*R,0,2),Place(0,2*R,2)};
        internal MeshPoint[] PlaneNormals=>new[]{default,Vector(0,0,-1),N,Vector(0,-1,0),Vector(-1,0,0)};
    }
    private static Reference Expected(int degrees,int pose)=>pose==0?
        new(degrees,pose,default,new(1,0,0),new(0,1,0),new(0,0,1)):
        new(degrees,pose,new(11,-7,19),new(2d/3,-1d/3,2d/3),new(2d/3,2d/3,-1d/3),new(-1d/3,2d/3,2d/3));
    private static MeshPoint P(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint V(Vector3D p)=>new(p.X,p.Y,p.Z);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Norm(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static void Near(double expected,double actual,double reserve=1e-8)=>Assert.InRange(Math.Abs(expected-actual),0d,reserve);
    private static void NearPoint(MeshPoint expected,MeshPoint actual)=>Near(0,Norm(Sub(expected,actual)));
    private static (int,int) Key(int a,int b)=>(Math.Min(a,b),Math.Max(a,b));
    private static IEnumerable<(int,int)> Loop(int[] ids)=>ids.Select((a,i)=>(a,ids[(i+1)%ids.Length]));
    private static byte[] Source(Reference f)
    {
        var id=Identity(f.Degrees,f.Pose);
        byte[] bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",id.Name));
        Assert.Equal(id.Bytes,bytes.Length);Assert.Equal(id.Hash,Convert.ToHexString(SHA256.HashData(bytes)));return bytes;
    }
    private static StepCanonicalGeometryPreview Import(Reference f)
    {
        var result=StepCanonicalGeometryPreviewService.ImportCaptured(Source(f));
        Assert.True(result.Succeeded,result.DiagnosticCode);
        var g=Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
        Assert.Equal(Identity(f.Degrees,f.Pose).Hash,g.Fingerprint);
        return g;
    }

    private static void VerifyReference(StepCanonicalGeometryPreview g,Reference f)
    {
        Assert.Equal("#1000",g.Root);Assert.Equal(Roles.OrderBy(x=>x).ToArray(),g.SourceFaces.Keys.OrderBy(x=>x).ToArray());
        Assert.Equal(5,g.SourceFaces.Values.Select(x=>x.Id).Distinct().Count());
        var t=g.Assembly.Topology;Assert.Equal(5,t.Faces.Count);Assert.Equal(9,t.Edges.Count);Assert.Equal(6,t.Vertices.Count);
        Assert.True(g.Assembly.Solid.OuterShell.IsClosed);Assert.Empty(g.Assembly.Solid.InnerShells);
        MeshPoint[] vertices=f.Vertices;
        int Vertex(Point3D p)=>Assert.Single(Enumerable.Range(0,vertices.Length).Where(i=>Norm(Sub(P(p),vertices[i]))<=1e-8));
        Assert.Equal(6,t.Vertices.Select(x=>Vertex(x.Position)).Distinct().Count());
        var cone=Assert.IsType<Cone3D>(g.SourceFaces["#805"].Surface);
        NearPoint(f.Apex,P(cone.Apex));NearPoint(f.N,V(cone.AxisDirection));Near(f.Alpha,cone.SemiAngle);
        var normals=f.PlaneNormals;
        for(int role=1;role<5;role++)
        {
            var plane=Assert.IsType<Plane3D>(g.SourceFaces[Roles[role]].Surface);
            NearPoint(normals[role],V(plane.Normal));NearPoint(role==2?vertices[3]:vertices[0],P(plane.Origin));
        }
        var edges=new HashSet<(int,int)>();
        foreach(var edge in t.Edges)
        {
            int a=Vertex(edge.StartVertex.Position),b=Vertex(edge.EndVertex.Position);var k=Key(a,b);
            Assert.True(edges.Add(k));Assert.Contains(k,Edges.Select(x=>Key(x.Item1,x.Item2)));
            if(k==(1,2)||k==(4,5))
            {
                var circle=Assert.IsType<Circle3D>(edge.Curve);
                NearPoint(k==(1,2)?vertices[0]:vertices[3],P(circle.Center));NearPoint(f.N,V(circle.Normal));
                Near(k==(1,2)?f.R:2*f.R,circle.Radius);
            }
            else
            {
                var line=Assert.IsType<Line3D>(edge.Curve);
                Near(0,Norm(Cross(Sub(vertices[a],vertices[b]),V(line.Direction))));
                Near(0,Norm(Cross(Sub(vertices[a],P(line.Origin)),V(line.Direction))));
                Near(1,Norm(V(line.Direction)));
            }
        }
        int[][] loops={new[]{1,2,5,4},new[]{0,2,1},new[]{3,4,5},new[]{0,1,4,3},new[]{0,3,5,2}};
        var directed=new List<(int,int)>();
        for(int role=0;role<5;role++)
        {
            var face=g.SourceFaces[Roles[role]];Assert.Equal(FaceOrientation.Forward,face.Orientation);
            Assert.Empty(face.InnerLoopUses);Assert.Equal(LoopUseDirection.Forward,face.OuterLoopUse.Direction);
            var uses=face.OuterLoopUse.Loop.EdgeUses.Select(e=>(Vertex(e.StartVertex.Position),Vertex(e.EndVertex.Position))).ToArray();
            Assert.Equal(loops[role].Length,uses.Length);
            Assert.True(Enumerable.Range(0,uses.Length).Any(shift=>Loop(loops[role]).SequenceEqual(uses.Skip(shift).Concat(uses.Take(shift)))));
            directed.AddRange(uses);
        }
        var groups=directed.GroupBy(x=>Key(x.Item1,x.Item2)).ToArray();Assert.Equal(9,groups.Length);
        Assert.All(groups,x=>{Assert.Equal(2,x.Count());Assert.Equal(x.First(),(x.Last().Item2,x.Last().Item1));});
    }

    [Theory]
    [InlineData(45,1)]
    [InlineData(5,0)]
    [InlineData(5,1)]
    public void EachExactStepVariantMatchesIndependentReference(int degrees,int pose)
    {
        var f=Expected(degrees,pose);var g=Import(f);VerifyReference(g,f);
        string record=FormattableString.Invariant($"CONICAL_MULTIPOSE_REFERENCE_PASS semi_deg={degrees} pose={pose} source_sha256={g.Fingerprint} faces=5 edges=9 vertices=6 r0_mm={f.R:R} r1_mm={2*f.R:R}");
        Write($"conical-multipose-reference-{degrees}-{pose}.txt",new[]{record});
    }

    [Theory]
    [InlineData(45,1,false)]
    [InlineData(45,1,true)]
    [InlineData(5,0,false)]
    [InlineData(5,0,true)]
    [InlineData(5,1,false)]
    [InlineData(5,1,true)]
    public void IndependentCertificatesOnEveryProducedTriangle(int degrees,int pose,bool explicitAngle)
    {
        var f=Expected(degrees,pose);
        var g=Import(f);VerifyReference(g,f);
        double? angle=explicitAngle?f.ExplicitAngle:null;
        var profile=new ParametricMeshProfile(0.1,f.Chord,angle);
        var result=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),profile,default);
        Assert.Equal(Roles,result.CanonicalFaceIds.Select(id=>g.SourceFaces.Single(x=>x.Value.Id==id).Key).ToArray());
        var independent=Import(f);VerifyReference(independent,f);
        Assert.All(independent.SourceFaces.Values,face=>Assert.DoesNotContain(face.Id,result.CanonicalFaceIds));
        var raw=result.Mesh;Assert.Equal(MeshLengthUnit.UnitlessSynthetic,raw.Unit);Assert.Null(raw.Provenance);
        var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,raw.Positions.ToArray(),
            raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
        var trim=IndependentConicalTrimOracle.Verify(mesh,f.Apex,f.N,f.U,f.Alpha,1,2,f.Chord);
        double r=f.R;double[] areas={Math.PI*3*r/(4*Math.Cos(f.Alpha)),Math.PI*r*r/4,Math.PI*r*r,1.5*r,1.5*r};
        for(int role=0;role<5;role++)Near(areas[role],trim[role].AnalyticArea);
        double lo=double.PositiveInfinity,hi=double.NegativeInfinity,minDot=1;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mesh.FaceIndices[i],a=mesh.TriangleIndices[3*i],b=mesh.TriangleIndices[3*i+1],c=mesh.TriangleIndices[3*i+2];
            var pa=mesh.Positions[a];var pb=mesh.Positions[b];var pc=mesh.Positions[c];
            if(role==0)
            {
                var d=Oracle.Certify(pa,pb,pc,f.Apex,f.N,f.Alpha,f.Chord);
                Assert.Equal(Oracle.Outcome.Certified,d.Status);lo=Math.Min(lo,d.Lower);hi=Math.Max(hi,d.Upper);
                var normal=Oracle.CertifyNormals(pa,pb,pc,mesh.Normals[a],mesh.Normals[b],mesh.Normals[c],f.Apex,f.N,f.Alpha,true,angle);
                Assert.Equal(Oracle.Outcome.Certified,normal.Status);minDot=Math.Min(minDot,normal.MinFacetDot);
            }
            else
            {
                var normal=f.PlaneNormals[role];var origin=role==2?f.Vertices[3]:f.Vertices[0];
                foreach(int vertex in new[]{a,b,c})
                {Near(0,Dot(Sub(mesh.Positions[vertex],origin),normal));NearPoint(normal,mesh.Normals[vertex]);}
                Near(1,Dot(IndependentGeometricDeviationOracle.FacetNormal(pa,pb,pc),normal));
            }
        }
        Assert.InRange(lo,-f.Chord,f.Chord);Assert.InRange(hi,-f.Chord,f.Chord);Assert.True(minDot>0);
        if(angle is double limit)Assert.True(minDot>=Math.Cos(limit));
        int segments=(mesh.TriangleCount-4)/4;Assert.Equal(4*segments+4,mesh.TriangleCount);
        // A coarse chord-only 5-degree draft is not allowed to masquerade
        // as a mesh with a tighter explicitly requested 4-degree normal budget.
        bool tightRejected=false;
        if(degrees==5&&!explicitAngle)
        {
            int i=Enumerable.Range(0,mesh.TriangleCount).First(j=>mesh.FaceIndices[j]==0);
            int a=mesh.TriangleIndices[3*i],b=mesh.TriangleIndices[3*i+1],c=mesh.TriangleIndices[3*i+2];
            var tight=Oracle.CertifyNormals(mesh.Positions[a],mesh.Positions[b],mesh.Positions[c],
                mesh.Normals[a],mesh.Normals[b],mesh.Normals[c],f.Apex,f.N,f.Alpha,true,Math.PI/45);
            Assert.Equal(Oracle.Outcome.Violation,tight.Status);tightRejected=true;
        }
        int explicitFlag=explicitAngle?1:0;
        string record=FormattableString.Invariant($"CONICAL_MULTIPOSE_PRODUCER_PASS semi_deg={degrees} pose={pose} explicit={explicitFlag} source_sha256={g.Fingerprint} profile_sha256={profile.ProfileSha256} content_sha256={StepMeshContentFingerprint.Compute(mesh)} segments={segments} triangles={mesh.TriangleCount} lower_mm={lo:R} upper_mm={hi:R} min_facet_dot={minDot:R} tight_rejected={(tightRejected?1:0)}");
        string[] records=trim.Select((x,i)=>FormattableString.Invariant($"CONICAL_MULTIPOSE_TRIM_PASS role={i} source_face={Roles[i]} chart_mm2={x.ChartArea:R} analytic_mm2={x.AnalyticArea:R} boundary_edges={x.BoundaryEdges}")).Prepend(record).ToArray();
        Write($"conical-multipose-{degrees}-{pose}-{explicitFlag}.txt",records);
    }
    private void Write(string file,string[] records)
    {
        foreach(string record in records)_output.WriteLine(record);
        string? dir=Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if(!string.IsNullOrWhiteSpace(dir)){Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,file),records);}
    }
}
