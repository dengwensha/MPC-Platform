using System.Diagnostics;
using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

public sealed class BoundedContourTriangulatorTests(ITestOutputHelper output)
{
    [Fact]
    public void ConcaveLoopPreservesOriginalBoundaryAndArea()
    {
        ContourPoint[] outer = [new(0,0),new(6,0),new(6,2),new(2,2),new(2,6),new(0,6)];
        int[] indices = BoundedContourTriangulator.Create(outer);
        AssertGeometry(outer, [], indices, 20, Rectangle(0,0,6,6), Rectangle(2,2,6,6));
        Assert.Equal(4, indices.Length / 3);
        Assert.Equal(indices, BoundedContourTriangulator.Create(outer));
        AssertGeometry(outer.Reverse().ToArray(), [],
            BoundedContourTriangulator.Create(outer.Reverse().ToArray()), 20,
            Rectangle(0,0,6,6), Rectangle(2,2,6,6));
    }

    [Fact]
    public void T101CanonicalFace53TriangulatesWithoutFillingPocket()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "TestData", "Step", "Golden", "T101_BASIC_POCKET.step");
        byte[] bytes = File.ReadAllBytes(path);
        var result = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(result.Succeeded, result.DiagnosticCode);
        var geometry = Assert.IsType<StepCanonicalGeometryPreview>(result.Geometry);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), geometry.Fingerprint);
        Face face = geometry.SourceFaces["#53"];
        Assert.NotEqual(Guid.Empty, face.Id);
        var plane = Assert.IsType<Plane3D>(face.Surface);
        Assert.Equal(0d, plane.Origin.Y, 8);
        var inner = Assert.Single(face.InnerLoops);
        ContourPoint[] Project(Loop loop)
        {
            Assert.Equal(4, loop.EdgeUses.Count);
            return loop.EdgeUses.Select(use =>
            {
                Assert.IsType<Line3D>(use.Edge.Curve);
                var p = use.StartVertex.Position;
                Assert.Equal(0d, p.Y, 8);
                return new ContourPoint(p.X, p.Z);
            }).ToArray();
        }
        var outer = Project(face.OuterLoop);
        var hole = Project(inner);
        Assert.Equal(Rectangle(-50,-40,50,40).OrderBy(p => p.X).ThenBy(p => p.Y),
            outer.OrderBy(p => p.X).ThenBy(p => p.Y));
        Assert.Equal(Rectangle(-30,-20,30,20).OrderBy(p => p.X).ThenBy(p => p.Y),
            hole.OrderBy(p => p.X).ThenBy(p => p.Y));
        var indices = BoundedContourTriangulator.Create(outer,hole);
        AssertGeometry(outer, hole, indices, 5600, Rectangle(-50,-40,50,40), Rectangle(-30,-20,30,20));
        Assert.Equal(8, indices.Length / 3);
        // This is a numeric face spike, not a display mesh or full-solid result.
        // Verify neutral content identity separately from ephemeral revision/face ID.
        MeshSnapshot Snapshot(int[] ix) => new(Guid.NewGuid(), MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, outer.Concat(hole).Select(p => new MeshPoint(p.X,p.Y,0)).ToArray(),
            ix, Enumerable.Repeat(new MeshPoint(0,0,1),8).ToArray(), new int[ix.Length/3]);
        var first = Snapshot(indices);
        var second = Snapshot(BoundedContourTriangulator.Create(outer,hole));
        Assert.Equal(StepMeshContentFingerprint.Compute(first), StepMeshContentFingerprint.Compute(second));
        Assert.NotEqual(first.Revision,second.Revision);
        long start = GC.GetAllocatedBytesForCurrentThread();
        var timer = Stopwatch.StartNew();
        for (int i=0;i<20;i++) BoundedContourTriangulator.Create(outer,hole);
        timer.Stop();
        output.WriteLine($"CONTOUR_SPIKE_METRIC iterations=20 vertices=8 triangles=8 elapsed_ms={timer.Elapsed.TotalMilliseconds:F3} allocated_bytes={GC.GetAllocatedBytesForCurrentThread()-start} source={geometry.Fingerprint} face=#53");
    }

    [Fact]
    public void InvalidContoursRejectWithoutHealing()
    {
        var outer = Rectangle(0,0,10,10);
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(
            [new(0,0),new(10,10),new(0,10),new(10,0)])); // bow tie
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(outer,Rectangle(8,8,12,12)));
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(outer,Rectangle(0,2,4,4)));
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(
            [new(0,0),new(1,0),new(2,0),new(2,2),new(0,2)]));
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(
            [new(0,0),new(double.NaN,0),new(1,1)]));
        Assert.Throws<ArgumentException>(() => BoundedContourTriangulator.Create(
            [new(0,0),new(1,0),new(1,1),new(0,0)]));
    }

    [Fact]
    public void CancellationAndVertexBudgetRejectBeforePublication()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            BoundedContourTriangulator.Create(Rectangle(0,0,10,10), cancellationToken:cts.Token));
        var overBudget = Enumerable.Range(0,BoundedContourTriangulator.MaxVertices+1)
            .Select(i => new ContourPoint(Math.Cos(i),Math.Sin(i))).ToArray();
        Assert.Equal("CONTOUR_BUDGET", Assert.Throws<ArgumentException>(() =>
            BoundedContourTriangulator.Create(overBudget)).Message);
    }

    [Fact]
    public void ThreeDisjointHolesPreserveAllBoundariesAndExcludeTheirInteriors()
    {
        var outer=Rectangle(0,0,20,10);
        ContourPoint[][] holes=[Rectangle(2,2,5,5),Rectangle(8,3,11,6),Rectangle(14,2,18,7)];
        var ix=BoundedContourTriangulator.CreateWithHoles(outer,holes);
        Assert.Equal(20,ix.Length/3);
        AssertGeometryWithHoles(outer,holes,ix,162,outer,holes);
        Assert.Equal(ix,BoundedContourTriangulator.CreateWithHoles(outer,holes));
        var reversed=holes.Select(h=>h.Reverse().ToArray()).ToArray();
        AssertGeometryWithHoles(outer.Reverse().ToArray(),reversed,
            BoundedContourTriangulator.CreateWithHoles(outer.Reverse().ToArray(),reversed),162,outer,holes);
    }

    [Fact]
    public void MultipleHolesCannotOverlapTouchNestOrExceedCap()
    {
        var outer=Rectangle(0,0,20,20);
        var hole=Rectangle(2,2,8,8);
        void Reject(ContourPoint[] other,string code)=>Assert.Equal(code,Assert.Throws<ArgumentException>(()=>
            BoundedContourTriangulator.CreateWithHoles(outer,new[]{hole,other})).Message);
        Reject(Rectangle(6,6,10,10),"CONTOUR_INTERSECTION");
        Reject(Rectangle(8,3,10,6),"CONTOUR_INTERSECTION");
        Reject(Rectangle(3,3,5,5),"CONTOUR_HOLE_OVERLAP");
        Assert.Equal("CONTOUR_BUDGET",Assert.Throws<ArgumentException>(()=>
            BoundedContourTriangulator.CreateWithHoles(outer,new[]{hole,hole,hole,hole})).Message);
    }

    private static ContourPoint[] Rectangle(double x0,double y0,double x1,double y1) =>
        [new(x0,y0),new(x1,y0),new(x1,y1),new(x0,y1)];

    // Independent fixture oracle: polygon clipping of each triangle against a
    // convex rectangle and every other triangle, plus exact indexed edge counts.
    // Fixture coordinates are integral mm; 1e-7 mm² is far below fixture scale.
    internal static void AssertGeometry(ContourPoint[] outer, ContourPoint[] hole, int[] ix,
        double expectedArea, ContourPoint[] bounds, ContourPoint[] excluded)
        => AssertGeometryWithHoles(outer,hole.Length==0?Array.Empty<ContourPoint[]>():new[]{hole},ix,
            expectedArea,bounds,excluded.Length==0?Array.Empty<ContourPoint[]>():new[]{excluded});

    internal static void AssertGeometryWithHoles(ContourPoint[] outer,ContourPoint[][] holes,int[] ix,
        double expectedArea,ContourPoint[] bounds,ContourPoint[][] excluded)
    {
        var p = outer.Concat(holes.SelectMany(h=>h)).ToArray();
        var triangles = new List<ContourPoint[]>();
        var edges = new Dictionary<(int,int),int>();
        var border = new HashSet<(int,int)>();
        static (int,int) Key(int a,int b) => a < b ? (a,b) : (b,a);
        for (int i=0;i<outer.Length;i++) border.Add(Key(i,(i+1)%outer.Length));
        int offset=outer.Length;
        foreach(var hole in holes)
        {
            for(int i=0;i<hole.Length;i++) border.Add(Key(offset+i,offset+(i+1)%hole.Length));
            offset+=hole.Length;
        }
        double area = 0;
        Assert.Equal(0,ix.Length%3);
        for (int i=0;i<ix.Length;i+=3)
        {
            int a=ix[i],b=ix[i+1],c=ix[i+2];
            Assert.All(new[]{a,b,c}, v=>Assert.InRange(v,0,p.Length-1));
            ContourPoint[] t=[p[a],p[b],p[c]];
            double triangleArea=Cross(t[0],t[1],t[2])/2;
            Assert.True(double.IsFinite(triangleArea) && triangleArea>0);
            Assert.InRange(Math.Abs(Area(Clip(t,bounds))-triangleArea),0,1e-7);
            foreach(var hole in excluded) Assert.InRange(Area(Clip(t,hole)),0,1e-7);
            foreach (var other in triangles) Assert.InRange(Area(Clip(t,other)),0,1e-7);
            triangles.Add(t); area+=triangleArea;
            foreach(var key in new[]{Key(a,b),Key(b,c),Key(c,a)})
                edges[key]=edges.GetValueOrDefault(key)+1;
        }
        Assert.InRange(Math.Abs(area-expectedArea),0,1e-7);
        Assert.All(border,e=>Assert.Equal(1,edges.GetValueOrDefault(e)));
        Assert.All(edges,e=>Assert.Equal(border.Contains(e.Key)?1:2,e.Value));
    }
    private static double Cross(ContourPoint a,ContourPoint b,ContourPoint c) =>
        (b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
    private static double Area(IReadOnlyList<ContourPoint> p)
    {
        double a=0;
        for(int i=0;i<p.Count;i++) a+=p[i].X*p[(i+1)%p.Count].Y-p[i].Y*p[(i+1)%p.Count].X;
        return Math.Abs(a)/2;
    }
    private static List<ContourPoint> Clip(ContourPoint[] subject,ContourPoint[] clip)
    {
        var poly=subject.ToList();
        for(int i=0;i<clip.Length && poly.Count>0;i++)
        {
            var a=clip[i]; var b=clip[(i+1)%clip.Length];
            var input=poly; poly=[];
            var prev=input[^1]; double s=Cross(a,b,prev);
            foreach(var q in input)
            {
                double e=Cross(a,b,q);
                if((s>=0)!=(e>=0))
                {
                    double t=s/(s-e);
                    poly.Add(new(prev.X+t*(q.X-prev.X),prev.Y+t*(q.Y-prev.Y)));
                }
                if(e>=0) poly.Add(q);
                prev=q;s=e;
            }
        }
        return poly;
    }
}
