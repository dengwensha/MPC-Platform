using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Bounded two-hemisphere solid only. Preserve the sampled equator verbatim;
// never resample it per face or collapse several vertices at a pole.
internal static class CanonicalSphereSolidTessellator
{
    private const double SeamTolerance=0.0025;
    internal const double SurfaceTolerance=0.01;
    private const double Epsilon=1e-8;

    internal static SolidMeshResult Create(Solid solid,Guid revision,CancellationToken token)
        => CreateCore(solid,revision,token,null,out _);

    // Headless opt-in only; the legacy seam, geometry and public admission are unchanged.
    internal static (SolidMeshResult Result,CircularSectionTolerance Tolerance) CreateParametric(
        Solid solid,Guid revision,ParametricGeometryTolerance profile,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var result=CreateCore(solid,revision,token,profile,out var tolerance);
        return (result,tolerance!);
    }

    private static SolidMeshResult CreateCore(Solid solid,Guid revision,CancellationToken token,
        ParametricGeometryTolerance? profile,out CircularSectionTolerance? tolerance)
    {
        tolerance=null;
        token.ThrowIfCancellationRequested();
        Require(solid.InnerShells.Count==0&&solid.OuterShell.IsClosed&&solid.OuterShell.Count==2,
            "SPHERE_SOLID_SCOPE");
        var faces=solid.OuterShell.Faces.ToArray();
        if(profile is not null)
        {
            if(faces[0].Surface is not Sphere3D requestedSphere)
                throw new ArgumentException("SPHERE_SEAM_SURFACE");
            tolerance=profile.PlanCircularSection(requestedSphere.Radius);
        }
        // Preserve the existing conservative seam-to-surface budget ratio.
        // Never coarsen the qualified legacy producer; the actual whole-triangle
        // bound below is authoritative, not the planning approximation.
        double surfaceBudget=Math.Min(SurfaceTolerance,tolerance?.LocalChordBudgetMillimetres??SurfaceTolerance);
        double seamBudget=Math.Min(SeamTolerance,surfaceBudget/4);
        Require(seamBudget>0,"SPHERE_SOLID_TOLERANCE");
        var boundaries=CanonicalSphereSeamSampler.Sample(faces[0],faces[1],seamBudget,token);
        var sphere=(Sphere3D)faces[0].Surface;
        var center=new MeshPoint(sphere.Center.X,sphere.Center.Y,sphere.Center.Z);
        double r=sphere.Radius;
        int n=boundaries[0].Ring.Count;
        int bands=(n+3)/4;
        int pointCount=2*(n*bands+1);
        int triangleCount=2*n*(2*bands-1);
        Require(pointCount<=MeshSnapshot.DensePrototypeMaxPositions&&
            triangleCount<=MeshSnapshot.DensePrototypeMaxTriangles,"SPHERE_SOLID_CAP");
        var points=new List<MeshPoint>(pointCount);
        var normals=new List<MeshPoint>(pointCount);
        var indices=new List<int>(3*triangleCount);
        var associations=new List<int>(triangleCount);
        var directed=new Dictionary<(MeshPoint,MeshPoint),int>();
        double area=0,volume=0;
        int Add(MeshPoint point)
        {
            var a=Sub(point,center);
            double length=Length(a);
            Require(double.IsFinite(length)&&length>0&&Math.Abs(length-r)<=Epsilon&&
                Math.Abs(point.X)<=1e6&&Math.Abs(point.Y)<=1e6&&Math.Abs(point.Z)<=1e6,
                "SPHERE_SOLID_RADIUS");
            points.Add(point);normals.Add(Scale(a,1/length));return points.Count-1;
        }
        void Use(MeshPoint a,MeshPoint b)=>directed[(a,b)]=directed.GetValueOrDefault((a,b))+1;
        void Triangle(int ai,int bi,int ci,int ordinal)
        {
            token.ThrowIfCancellationRequested();
            var a=points[ai];var b=points[bi];var c=points[ci];
            var cross=Cross(Sub(b,a),Sub(c,a));
            double length=Length(cross);
            Require(double.IsFinite(length)&&length>0&&Dot(cross,normals[ai])>0&&
                Dot(cross,normals[bi])>0&&Dot(cross,normals[ci])>0,"SPHERE_SOLID_WINDING");
            // All points in the triangle lie on this plane and hence are at
            // least its distance from the sphere center. Their radius is at
            // most the largest vertex radius by convexity. This bounds the
            // entire triangle, not only samples or the centroid.
            double planeDistance=Dot(cross,Sub(a,center))/length;
            Require(double.IsFinite(planeDistance)&&planeDistance>=r-surfaceBudget+Epsilon,
                "SPHERE_SOLID_DEVIATION");
            if(profile?.MaximumFacetNormalDeviationRadians is double limit)
            {
                var unit=Scale(cross,1/length);
                Require(Angle(unit,normals[ai])<=limit&&Angle(unit,normals[bi])<=limit&&
                    Angle(unit,normals[ci])<=limit,"SPHERE_SOLID_ANGLE");
            }
            area+=length/2;
            volume+=Dot(Sub(a,center),Cross(Sub(b,center),Sub(c,center)))/6;
            indices.AddRange([ai,bi,ci]);associations.Add(ordinal);
            Use(a,b);Use(b,c);Use(c,a);
        }
        for(int ordinal=0;ordinal<boundaries.Count;ordinal++)
        {
            var boundary=boundaries[ordinal];
            int offset=points.Count;
            // Ring at latitude zero is exact shared canonical sample data.
            foreach(var point in boundary.Ring){token.ThrowIfCancellationRequested();Add(point);}
            for(int k=1;k<bands;k++)
            {
                double latitude=Math.PI*k/(2*bands);
                double horizontal=r*Math.Cos(latitude),z=boundary.PoleSign*r*Math.Sin(latitude);
                foreach(var equator in boundary.Ring)
                {
                    token.ThrowIfCancellationRequested();
                    double x=equator.X-center.X,y=equator.Y-center.Y;
                    double len=Math.Sqrt(x*x+y*y);
                    Require(len>0,"SPHERE_SOLID_RADIUS");
                    Add(new(center.X+horizontal*x/len,center.Y+horizontal*y/len,center.Z+z));
                }
            }
            int pole=Add(new(center.X,center.Y,center.Z+boundary.PoleSign*r));
            for(int k=0;k<bands-1;k++)
                for(int i=0;i<n;i++)
                {
                    int a=offset+k*n+i,b=offset+k*n+(i+1)%n;
                    Triangle(a,b,b+n,ordinal);Triangle(a,b+n,a+n,ordinal);
                }
            int last=offset+(bands-1)*n;
            for(int i=0;i<n;i++)Triangle(last+i,last+(i+1)%n,pole,ordinal);
        }
        Require(points.Count==pointCount&&associations.Count==triangleCount&&
            points.Distinct().Count()==pointCount-n&&
            directed.All(e=>e.Value==1&&directed.GetValueOrDefault((e.Key.Item2,e.Key.Item1))==1)&&
            points.Distinct().Count()-directed.Count/2+triangleCount==2,"SPHERE_SOLID_CLOSURE");
        double exactArea=4*Math.PI*r*r,exactVolume=4*Math.PI*r*r*r/3;
        Require(double.IsFinite(area)&&double.IsFinite(volume)&&area>0&&volume>0&&
            Math.Abs(area-exactArea)/exactArea<=0.001&&Math.Abs(volume-exactVolume)/exactVolume<=0.001,
            "SPHERE_SOLID_MEASURE");
        token.ThrowIfCancellationRequested();
        return new SolidMeshResult(MeshSnapshot.CreateDensePrototype(revision,MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp,points.ToArray(),indices.ToArray(),normals.ToArray(),
            associations.ToArray()),Array.AsReadOnly(boundaries.Select(b=>b.CanonicalFaceId).ToArray()));
    }

    private static void Require(bool ok,string code){if(!ok)throw new ArgumentException(code);}
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static double Length(MeshPoint a)=>Math.Sqrt(Dot(a,a));
    private static double Angle(MeshPoint a,MeshPoint b)=>Math.Atan2(Length(Cross(a,b)),Dot(a,b));
}
