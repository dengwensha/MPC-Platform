using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Headless experiment: one canonical edge, one immutable polyline.
// A face must consume the samples in its effective topological direction;
// it must not independently re-evaluate the shared edge.
public sealed class CircularEdgePolyline
{
    private readonly Edge edge;
    public IReadOnlyList<MeshPoint> Points { get; }
    public int Segments => Points.Count-1;
    public double SweepRadians { get; }
    public double DeviationBudget { get; }

    internal CircularEdgePolyline(Edge edge,MeshPoint[] points,double sweep,double deviationBudget)
    {
        this.edge=edge;
        Points=Array.AsReadOnly(points);
        SweepRadians=sweep;
        DeviationBudget=deviationBudget;
    }

    public MeshPoint[] ForUse(EdgeUse use,LoopUseDirection loopDirection=LoopUseDirection.Forward)
    {
        ArgumentNullException.ThrowIfNull(use);
        if(!ReferenceEquals(edge,use.Edge)||!Enum.IsDefined(loopDirection))
            throw new ArgumentException("ARC_USE_BINDING");
        bool reversed=(use.Direction==EdgeUseDirection.Reversed)^(loopDirection==LoopUseDirection.Reversed);
        return reversed?Points.Reverse().ToArray():Points.ToArray();
    }
}

// T003's current canonical mapping admits only SAME_SENSE=true EDGE_CURVE.
// Circle3D retains center, radius and oriented normal; endpoint radial vectors
// set a stable frame, so no discarded STEP reference direction is needed.
// Only near-antipodal endpoints (one semicircle) admitted in this increment.
// No tessellated solid, general trim inference, snapping or geometry mutation.
public static class CanonicalCircularEdgeSampler
{
    public const int MaxSegments=256;
    private const double EndpointTolerance=1e-8;
    private const double AngleTolerance=1e-8;
    private const double CoordinateLimit=1e6;

    public static CircularEdgePolyline SampleHalfCircle(Edge edge,double chordTolerance,
        CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(edge);
        cancellationToken.ThrowIfCancellationRequested();
        Require(double.IsFinite(chordTolerance)&&chordTolerance>0,"ARC_TOLERANCE");
        if(edge.Curve is not Circle3D circle)throw new ArgumentException("ARC_CURVE");
        var center=Point(circle.Center);
        var a=Point(edge.StartVertex.Position);
        var b=Point(edge.EndVertex.Position);
        double radius=circle.Radius;
        Require(Bounded(center)&&Bounded(a)&&Bounded(b)&&radius>=1e-6&&radius<=CoordinateLimit,"ARC_COORDINATE");

        var n=Normalize(new(circle.Normal.X,circle.Normal.Y,circle.Normal.Z));
        var da=Sub(a,center);var db=Sub(b,center);
        var ra=Sub(da,Scale(n,Dot(da,n)));var rb=Sub(db,Scale(n,Dot(db,n)));
        Require(Length(ra)>0&&Length(rb)>0,"ARC_ENDPOINT");
        var u=Normalize(ra);var v=Normalize(Cross(n,u));
        double sweep=Math.Atan2(Dot(rb,v),Dot(rb,u));
        if(sweep<=0)sweep+=2*Math.PI;
        Require(Math.Abs(sweep-Math.PI)<=AngleTolerance,"ARC_SWEEP");

        MeshPoint At(double angle)=>Add(center,Scale(Add(Scale(u,Math.Cos(angle)),Scale(v,Math.Sin(angle))),radius));
        var start=At(0);var end=At(sweep);
        double endpointError=Math.Max(Length(Sub(a,start)),Length(Sub(b,end)));
        Require(double.IsFinite(endpointError)&&endpointError<=EndpointTolerance,"ARC_ENDPOINT");
        // Circular sagitta plus actual endpoint displacement and conservative
        // floating-point reserve. Not a formal interval-arithmetic certificate.
        // Use sin² form for numerical stability at small chord angles.
        double reserve=1e-12*Math.Max(1,Math.Max(radius,
            Math.Max(Math.Abs(center.X),Math.Max(Math.Abs(center.Y),Math.Abs(center.Z)))));
        double Bound(int count)=>2*radius*Math.Pow(Math.Sin(sweep/(4*count)),2)+endpointError+reserve;
        int segments=2;
        while(segments<=MaxSegments&&Bound(segments)>chordTolerance)
        {
            cancellationToken.ThrowIfCancellationRequested();
            segments++;
        }
        Require(segments<=MaxSegments,"ARC_SEGMENT_CAP");

        var points=new MeshPoint[segments+1];
        points[0]=a;points[^1]=b; // ORIGINAL canonical vertices, never snapped.
        for(int i=1;i<segments;i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            points[i]=At(sweep*i/segments);
            Require(Bounded(points[i]),"ARC_COORDINATE");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new CircularEdgePolyline(edge,points,sweep,Bound(segments));
    }

    // Explicit opt-in: the legacy producer path continues to call SampleHalfCircle.
    // Audit the actual emitted chord normals (including canonical endpoint effects)
    // rather than relying on the planning relation alone.
    public static ParametricCircularEdgeSample SampleParametricHalfCircle(Edge edge,
        ParametricGeometryTolerance tolerance,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(edge);
        ArgumentNullException.ThrowIfNull(tolerance);
        cancellationToken.ThrowIfCancellationRequested();
        if(edge.Curve is not Circle3D circle)throw new ArgumentException("ARC_CURVE");
        var plan=tolerance.PlanCircularSection(circle.Radius);
        var polyline=SampleHalfCircle(edge,plan.LocalChordBudgetMillimetres,cancellationToken);
        var center=Point(circle.Center);
        var n=Normalize(new(circle.Normal.X,circle.Normal.Y,circle.Normal.Z));
        double maxAngle=0;
        for(int i=1;i<polyline.Points.Count;i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var a=polyline.Points[i-1];var b=polyline.Points[i];
            var rawNormal=Cross(Sub(b,a),n);
            Require(Length(rawNormal)>0,"ARC_ANGULAR_GEOMETRY");
            var chordNormal=Normalize(rawNormal);
            foreach(var p in new[]{a,b})
            {
                var radial=Sub(p,center);
                Require(Length(radial)>0,"ARC_ANGULAR_GEOMETRY");
                radial=Normalize(radial);
                double dot=Dot(radial,chordNormal);
                double angle=Math.Atan2(Length(Cross(radial,chordNormal)),dot);
                Require(double.IsFinite(angle)&&dot>0,"ARC_ANGULAR_GEOMETRY");
                maxAngle=Math.Max(maxAngle,angle);
            }
        }
        if(plan.ExplicitAngularLimitRadians is double limit)
            Require(maxAngle<=limit,"ARC_ANGULAR_TOLERANCE");
        return new(plan,polyline,maxAngle);
    }

    private static void Require(bool condition,string code)
    {
        if(!condition)throw new ArgumentException(code);
    }
    private static bool Bounded(MeshPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z)&&
        Math.Abs(p.X)<=CoordinateLimit&&Math.Abs(p.Y)<=CoordinateLimit&&Math.Abs(p.Z)<=CoordinateLimit;
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Add(MeshPoint a,MeshPoint b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint a)=>Math.Sqrt(Dot(a,a));
    private static MeshPoint Normalize(MeshPoint a)=>Scale(a,1/Length(a));
}
