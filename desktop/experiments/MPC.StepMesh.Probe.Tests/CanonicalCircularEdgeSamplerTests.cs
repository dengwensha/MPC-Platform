using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.Topology.Primitives;

namespace MPC.StepMesh.Probe.Tests;

public sealed class CanonicalCircularEdgeSamplerTests
{
    private const double ChordTolerance=0.01;

    [Fact]
    public void T003FourSharedCanonicalHalfCirclesAreSampledOnceWithOppositeFaceUses()
    {
        var bytes=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","Step","Golden","T003_CYLINDER.step"));
        var imported=StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(imported.Succeeded,imported.DiagnosticCode);
        var geometry=Assert.IsType<StepCanonicalGeometryPreview>(imported.Geometry);
        Assert.Equal(4,geometry.SourceFaces.Count);
        Assert.Equal(2,geometry.SourceFaces.Values.Count(f=>f.Surface is Cylinder3D));
        Assert.Equal(2,geometry.SourceFaces.Values.Count(f=>f.Surface is Plane3D));
        var uses=new Dictionary<Edge,List<(Face Face,EdgeUse Use,LoopUseDirection Direction)>>(ReferenceEqualityComparer.Instance);
        foreach(var face in geometry.SourceFaces.Values)
        {
            Assert.Empty(face.InnerLoopUses);
            foreach(var use in face.OuterLoopUse.Loop.EdgeUses)
            {
                if(!uses.TryGetValue(use.Edge,out var list))uses.Add(use.Edge,list=[]);
                list.Add((face,use,face.OuterLoopUse.Direction));
            }
        }
        Assert.Equal(6,uses.Count);
        var arcs=uses.Where(p=>p.Key.Curve is Circle3D).ToArray();
        Assert.Equal(4,arcs.Length);
        var samples=new List<(double Z,double MidY)>();
        foreach(var pair in arcs)
        {
            var circle=Assert.IsType<Circle3D>(pair.Key.Curve);
            Assert.Equal(50d,circle.Radius,9);
            Assert.Equal(2,pair.Value.Count);
            Assert.Single(pair.Value.Where(u=>u.Face.Surface is Plane3D));
            Assert.Single(pair.Value.Where(u=>u.Face.Surface is Cylinder3D));
            var polyline=CanonicalCircularEdgeSampler.SampleHalfCircle(pair.Key,ChordTolerance);
            Assert.Equal(79,polyline.Segments);
            Assert.InRange(Math.Abs(polyline.SweepRadians-Math.PI),0,1e-12);
            Assert.InRange(polyline.DeviationBudget,0,ChordTolerance);
            Assert.Equal(Point(pair.Key.StartVertex.Position),polyline.Points[0]);
            Assert.Equal(Point(pair.Key.EndVertex.Position),polyline.Points[^1]);
            var first=pair.Value[0];var second=pair.Value[1];
            Assert.Equal(polyline.ForUse(first.Use,first.Direction).Reverse().ToArray(),
                polyline.ForUse(second.Use,second.Direction));
            Assert.Equal(polyline.Points.ToArray(),
                CanonicalCircularEdgeSampler.SampleHalfCircle(pair.Key,ChordTolerance).Points.ToArray());
            // Independent circle oracle: radial error, plane, and every
            // chord midpoint deviation in the fixture's actual XY planes.
            foreach(var point in polyline.Points)
            {
                Assert.InRange(Math.Abs(point.Z-circle.Center.Z),0,1e-8);
                Assert.InRange(Math.Abs(Math.Sqrt(point.X*point.X+point.Y*point.Y)-50),0,1e-8);
            }
            for(int i=1;i<polyline.Points.Count;i++)
            {
                var a=polyline.Points[i-1];var b=polyline.Points[i];
                double x=(a.X+b.X)/2,y=(a.Y+b.Y)/2;
                double deviation=50-Math.Sqrt(x*x+y*y);
                Assert.InRange(deviation,0,ChordTolerance);
                Assert.InRange(deviation,0,polyline.DeviationBudget);
            }
            samples.Add((circle.Center.Z,polyline.Points[polyline.Segments/2].Y));
        }
        Assert.Equal(new[]{0d,50d},samples.Select(p=>p.Z).Distinct().OrderBy(z=>z).ToArray());
        foreach(var ring in samples.GroupBy(p=>p.Z))
        {
            Assert.Equal(2,ring.Count());
            Assert.Contains(ring,p=>p.MidY>49);
            Assert.Contains(ring,p=>p.MidY< -49);
        }
    }

    [Fact]
    public void TiltedCircleKeepsCanonicalEndpointsAndRefinesWithinBudget()
    {
        var circle=new Circle3D(new(10,20,30),new(0,-0.8,0.6),10);
        var edge=Make(circle,new(20,20,30),new(0,20,30));
        var coarse=CanonicalCircularEdgeSampler.SampleHalfCircle(edge,0.1);
        var fine=CanonicalCircularEdgeSampler.SampleHalfCircle(edge,0.001);
        Assert.True(fine.Segments>coarse.Segments);
        Assert.True(fine.DeviationBudget<coarse.DeviationBudget);
        Assert.Equal(new MeshPoint(20,20,30),fine.Points[0]);
        Assert.Equal(new MeshPoint(0,20,30),fine.Points[^1]);
        Assert.All(fine.Points,p=>
        {
            double x=p.X-10,y=p.Y-20,z=p.Z-30;
            Assert.InRange(Math.Abs(-0.8*y+0.6*z),0,1e-8);
            Assert.InRange(Math.Abs(Math.Sqrt(x*x+y*y+z*z)-10),0,1e-8);
        });
        var mid=fine.Points[fine.Segments/2];
        Assert.True(mid.Y>25&&mid.Z>37);
        var use=new EdgeUse(edge,EdgeUseDirection.Reversed);
        Assert.Equal(fine.Points.Reverse().ToArray(),fine.ForUse(use));
        Assert.Equal(fine.Points.ToArray(),fine.ForUse(use,LoopUseDirection.Reversed));
        // Mutating a directional copy cannot affect the shared sample.
        var copy=fine.ForUse(use);copy[0]=default;
        Assert.Equal(new MeshPoint(0,20,30),fine.ForUse(use)[0]);
        var unrelated=Make(circle,new(20,20,30),new(0,20,30));
        Assert.Equal("ARC_USE_BINDING",Assert.Throws<ArgumentException>(()=>fine.ForUse(new EdgeUse(unrelated))).Message);
        Assert.Equal("ARC_SEGMENT_CAP",Assert.Throws<ArgumentException>(()=>
            CanonicalCircularEdgeSampler.SampleHalfCircle(edge,1e-9)).Message);
    }

    [Fact]
    public void UnsupportedArcTrimsInvalidEndpointsAndCancellationFailClosed()
    {
        var circle=new Circle3D(new(0,0,0),new(0,0,1),50);
        var edge=Make(circle,new(50,0,0),new(-50,0,0));
        void Reject(Edge e,string code)=>Assert.Equal(code,Assert.Throws<ArgumentException>(()=>
            CanonicalCircularEdgeSampler.SampleHalfCircle(e,ChordTolerance)).Message);
        Reject(Make(circle,new(50,0,0),new(0,50,0)),"ARC_SWEEP");
        Reject(Make(circle,new(50,0,0),new(50,0,0)),"ARC_SWEEP");
        Reject(Make(circle,new(50,0,0),new(-49,0,0)),"ARC_ENDPOINT");
        Reject(Make(circle,new(50,0,1),new(-50,0,0)),"ARC_ENDPOINT");
        Reject(new Edge(new Vertex(0,0,0),new Vertex(1,0,0),new Line3D(new(0,0,0),new(1,0,0))),"ARC_CURVE");
        Assert.Equal("ARC_TOLERANCE",Assert.Throws<ArgumentException>(()=>
            CanonicalCircularEdgeSampler.SampleHalfCircle(edge,double.NaN)).Message);
        using var cts=new CancellationTokenSource();cts.Cancel();
        Assert.Throws<OperationCanceledException>(()=>
            CanonicalCircularEdgeSampler.SampleHalfCircle(edge,ChordTolerance,cts.Token));
    }

    private static Edge Make(Circle3D circle,Point3D a,Point3D b)=>new(new Vertex(a),new Vertex(b),circle);
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
}
