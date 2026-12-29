using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.Topology.Primitives;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalSphereSeamSamplerTests
{
    private const double Tolerance=0.0025;

    [Fact]
    public void T002CanonicalSharedSeamHasOppositeDirectedHemispheres()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden","T002_SPHERE.step"));
        var imported=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(imported.Succeeded,imported.DiagnosticCode);
        var geometry=Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
        Assert.Equal(new[]{"#34","#44"},geometry.SourceFaces.Keys.OrderBy(x=>x).ToArray());
        var a=geometry.SourceFaces["#34"];var b=geometry.SourceFaces["#44"];
        Assert.All(new[]{a,b},f=>
        {
            var s=Assert.IsType<Sphere3D>(f.Surface);
            Assert.Equal(new Point3D(0,0,0),s.Center);
            Assert.Equal(50d,s.Radius);
        });
        var result=CanonicalSphereSeamSampler.Sample(a,b,Tolerance);
        Assert.Equal(new[]{-1,1},result.Select(x=>x.PoleSign).OrderBy(x=>x).ToArray());
        Assert.Equal(a.Id,result[0].CanonicalFaceId);
        Assert.Equal(b.Id,result[1].CanonicalFaceId);
        var edges=new HashSet<(MeshPoint,MeshPoint)>();
        foreach(var boundary in result)
        {
            var ring=boundary.Ring;
            Assert.Equal(316,ring.Count);
            Assert.Equal(316,ring.Distinct().Count());
            Assert.Contains(ring,p=>p.X>49);
            Assert.Contains(ring,p=>p.X< -49);
            double signedArea=0;
            for(int i=0;i<ring.Count;i++)
            {
                var p=ring[i];var q=ring[(i+1)%ring.Count];
                Assert.InRange(Math.Abs(p.Z),0,1e-8);
                Assert.InRange(Math.Abs(Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z)-50),0,1e-8);
                double x=(p.X+q.X)/2,y=(p.Y+q.Y)/2,z=(p.Z+q.Z)/2;
                Assert.InRange(50-Math.Sqrt(x*x+y*y+z*z),0,Tolerance);
                signedArea+=(p.X*q.Y-p.Y*q.X)/2;
                if(boundary==result[0])Assert.True(edges.Add((p,q)));
                else Assert.Contains((q,p),edges);
            }
            Assert.Equal(boundary.PoleSign,Math.Sign(signedArea));
            Assert.InRange(Math.Abs(Math.Abs(signedArea)-316*2500*Math.Sin(2*Math.PI/316)/2),0,1e-6);
        }
        Assert.All(a.OuterLoopUse.Loop.EdgeUses,u=>
        {
            Assert.Contains(u.Edge.StartVertex.Position,result[0].Ring.Select(p=>new Point3D(p.X,p.Y,p.Z)));
            Assert.Contains(u.Edge.EndVertex.Position,result[0].Ring.Select(p=>new Point3D(p.X,p.Y,p.Z)));
        });
        var repeat=CanonicalSphereSeamSampler.Sample(a,b,Tolerance);
        Assert.Equal(result[0].Ring.ToArray(),repeat[0].Ring.ToArray());
        Assert.Equal(result[1].Ring.ToArray(),repeat[1].Ring.ToArray());
    }

    [Fact]
    public void SphereSeamRejectsSameDirectionOverlappingArcsAndWrongSurface()
    {
        var (a,b)=Pair();
        var same=new Face(a.Surface,a.OuterLoop);
        Assert.Equal("SPHERE_SEAM_INCIDENCE",Assert.Throws<ArgumentException>(()=>
            CanonicalSphereSeamSampler.Sample(a,same,Tolerance)).Message);
        var different=new Face(new Sphere3D(new(0,0,0),49),b.OuterLoop);
        Assert.Equal("SPHERE_SEAM_SURFACE",Assert.Throws<ArgumentException>(()=>
            CanonicalSphereSeamSampler.Sample(a,different,Tolerance)).Message);
        var (overlapA,overlapB)=Pair(overlap:true);
        var ex=Assert.Throws<ArgumentException>(()=>
            CanonicalSphereSeamSampler.Sample(overlapA,overlapB,Tolerance));
        Assert.Contains(ex.Message,new[]{"SPHERE_SEAM_RING","SPHERE_SEAM_TURN"});
    }

    [Fact]
    public void SphereSeamHonorsBudgetAndCancellationAndIsImmutable()
    {
        var (a,b)=Pair();
        var coarse=CanonicalSphereSeamSampler.Sample(a,b,0.01);
        var fine=CanonicalSphereSeamSampler.Sample(a,b,Tolerance);
        Assert.Equal(158,coarse[0].Ring.Count);
        Assert.Equal(316,fine[0].Ring.Count);
        Assert.Throws<NotSupportedException>(()=>((IList<MeshPoint>)fine[0].Ring)[0]=default);
        Assert.Equal("ARC_SEGMENT_CAP",Assert.Throws<ArgumentException>(()=>
            CanonicalSphereSeamSampler.Sample(a,b,1e-9)).Message);
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>CanonicalSphereSeamSampler.Sample(a,b,Tolerance,cts.Token));
    }

    private static (Face First,Face Second) Pair(bool overlap=false)
    {
        var surface=new Sphere3D(new(0,0,0),50);
        var start=new Vertex(0,-50,0);var end=new Vertex(0,50,0);
        var e1=new Edge(start,end,new Circle3D(new(0,0,0),new(0,0,1),50));
        var e2=new Edge(start,end,new Circle3D(new(0,0,0),new(0,0,overlap?1:-1),50));
        return (new Face(surface,new Loop([new EdgeUse(e1),new EdgeUse(e2,EdgeUseDirection.Reversed)])),
            new Face(surface,new Loop([new EdgeUse(e2),new EdgeUse(e1,EdgeUseDirection.Reversed)])));
    }
}
