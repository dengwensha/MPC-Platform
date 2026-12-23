using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Only an equatorial seam of two outward hemispheres, not a general spherical trim.
// Each ring is oriented by the canonical boundary; points are shared exactly.
public sealed record SphereHemisphereBoundary(Guid CanonicalFaceId,int PoleSign,
    IReadOnlyList<MeshPoint> Ring);

public static class CanonicalSphereSeamSampler
{
    private const double Epsilon=1e-8;

    public static IReadOnlyList<SphereHemisphereBoundary> Sample(Face first,Face second,
        double chordTolerance,CancellationToken token=default)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        token.ThrowIfCancellationRequested();
        Require(first.Id!=second.Id&&first.Orientation==FaceOrientation.Forward&&
            second.Orientation==FaceOrientation.Forward&&first.InnerLoopUses.Count==0&&
            second.InnerLoopUses.Count==0,"SPHERE_SEAM_SCOPE");
        if(first.Surface is not Sphere3D sphere||second.Surface is not Sphere3D other)
            throw new ArgumentException("SPHERE_SEAM_SURFACE");
        Require(Point(sphere.Center)==Point(other.Center)&&sphere.Radius==other.Radius,
            "SPHERE_SEAM_SURFACE");
        var center=Point(sphere.Center);
        double radius=sphere.Radius;
        var faces=new[]{first,second};
        var uses=new Dictionary<Edge,List<int>>(ReferenceEqualityComparer.Instance);
        foreach(var face in faces)
        {
            var loop=face.OuterLoopUse;
            Require(loop.Loop.EdgeUses.Count==2,"SPHERE_SEAM_SCOPE");
            foreach(var use in loop.Loop.EdgeUses)
            {
                int sign=(use.Direction==EdgeUseDirection.Forward?1:-1)*
                    (loop.Direction==LoopUseDirection.Forward?1:-1);
                if(!uses.TryGetValue(use.Edge,out var directions))uses.Add(use.Edge,directions=[]);
                directions.Add(sign);
            }
            Require(!ReferenceEquals(loop.Loop.EdgeUses[0].Edge,loop.Loop.EdgeUses[1].Edge),
                "SPHERE_SEAM_INCIDENCE");
        }
        Require(uses.Count==2&&uses.Values.All(s=>s.Count==2&&s[0]+s[1]==0),
            "SPHERE_SEAM_INCIDENCE");
        var samples=new Dictionary<Edge,CircularEdgePolyline>(ReferenceEqualityComparer.Instance);
        foreach(var edge in uses.Keys)
        {
            token.ThrowIfCancellationRequested();
            if(edge.Curve is not Circle3D circle)throw new ArgumentException("SPHERE_SEAM_CIRCLE");
            Require(Point(circle.Center)==center&&circle.Radius==radius&&
                Math.Abs(circle.Normal.X)<=Epsilon&&Math.Abs(circle.Normal.Y)<=Epsilon&&
                Math.Abs(Math.Abs(circle.Normal.Z)-1)<=Epsilon,"SPHERE_SEAM_CIRCLE");
            var sample=CanonicalCircularEdgeSampler.SampleHalfCircle(edge,chordTolerance,token);
            foreach(var point in sample.Points)
            {
                var radial=Sub(point,center);
                Require(Math.Abs(radial.Z)<=Epsilon&&
                    Math.Abs(Math.Sqrt(Dot(radial,radial))-radius)<=Epsilon,"SPHERE_SEAM_EQUATOR");
            }
            samples.Add(edge,sample);
        }
        Require(samples.Values.Select(s=>s.Segments).Distinct().Count()==1,"SPHERE_SEAM_SAMPLING");
        var boundaries=new List<SphereHemisphereBoundary>(2);
        foreach(var face in faces)
        {
            token.ThrowIfCancellationRequested();
            var loop=face.OuterLoopUse;
            var ordered=loop.Direction==LoopUseDirection.Forward
                ?loop.Loop.EdgeUses.ToArray():loop.Loop.EdgeUses.Reverse().ToArray();
            var arcs=ordered.Select(use=>samples[use.Edge].ForUse(use,loop.Direction)).ToArray();
            Require(arcs[0][^1]==arcs[1][0]&&arcs[1][^1]==arcs[0][0],"SPHERE_SEAM_RING");
            var ring=arcs.SelectMany(a=>a.Take(a.Length-1)).ToArray();
            Require(ring.Distinct().Count()==ring.Length,"SPHERE_SEAM_RING");
            double total=0;int pole=0;
            for(int i=0;i<ring.Length;i++)
            {
                token.ThrowIfCancellationRequested();
                var a=Sub(ring[i],center);var b=Sub(ring[(i+1)%ring.Length],center);
                double turn=Math.Atan2(a.X*b.Y-a.Y*b.X,a.X*b.X+a.Y*b.Y);
                int sign=Math.Sign(turn);
                Require(sign!=0&&Math.Abs(turn)<Math.PI,"SPHERE_SEAM_TURN");
                if(pole==0)pole=sign;
                Require(sign==pole,"SPHERE_SEAM_TURN");
                total+=turn;
            }
            Require(Math.Abs(total-pole*2*Math.PI)<=Epsilon,"SPHERE_SEAM_TURN");
            // For an outward radial face, n cross directed tangent points into
            // the patch: a +Z CCW equator gives the north hemisphere.
            boundaries.Add(new(face.Id,pole,Array.AsReadOnly(ring)));
        }
        Require(boundaries[0].PoleSign+boundaries[1].PoleSign==0,"SPHERE_SEAM_POLES");
        var ring0=boundaries[0].Ring;var ring1=boundaries[1].Ring;
        var directed=new HashSet<(MeshPoint,MeshPoint)>();
        for(int i=0;i<ring0.Count;i++)directed.Add((ring0[i],ring0[(i+1)%ring0.Count]));
        Require(ring0.Count==ring1.Count&&ring0.Count==directed.Count&&
            Enumerable.Range(0,ring1.Count).All(i=>directed.Contains((ring1[(i+1)%ring1.Count],ring1[i]))),
            "SPHERE_SEAM_INCIDENCE");
        token.ThrowIfCancellationRequested();
        return boundaries.AsReadOnly();
    }

    private static void Require(bool ok,string code){if(!ok)throw new ArgumentException(code);}
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
