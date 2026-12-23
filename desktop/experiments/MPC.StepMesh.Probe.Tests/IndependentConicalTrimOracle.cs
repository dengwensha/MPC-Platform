using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Bounded analytic quarter-frustum chart/topology certificate. Admits any
// qualified number of paired ring segments, either strip diagonal, and exact
// cap fans/radial quads. Not arbitrary conical trim, STEP or surface deviation.
internal static class IndependentConicalTrimOracle
{
    private const double Eps=1e-8,AngleReserve=1e-8,AreaReserve=1e-7;
    private const int MaxSegments=1024;
    internal readonly record struct Coverage(double ChartArea,double AnalyticArea,int BoundaryEdges);
    private readonly record struct Tri(int A,int B,int C)
    {
        // Canonical cyclic orientation, not sorted undirected indices.
        internal static Tri Of(int a,int b,int c)=>a<b&&a<c?new(a,b,c):b<c?new(b,c,a):new(c,a,b);
    }
    private readonly record struct RingPoint(int Id,double Theta);
    private static void Require(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static bool Bounded(MeshPoint p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z)&&
        Math.Abs(p.X)<=1e6&&Math.Abs(p.Y)<=1e6&&Math.Abs(p.Z)<=1e6;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static double Norm(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static MeshPoint Unit(MeshPoint p)
    {
        double m=Norm(p);Require(double.IsFinite(m)&&m>Eps,"CONE_TRIM_SCOPE");
        return new(p.X/m,p.Y/m,p.Z/m);
    }
    private static double Rho(MeshPoint p)=>Math.Sqrt(p.X*p.X+p.Y*p.Y);
    private static double Theta(MeshPoint p)=>Math.Atan2(Math.Max(0,p.Y),Math.Max(0,p.X));
    private static bool Near(double x,double y)=>Math.Abs(x-y)<=Eps;
    private static void AreaNear(double x,double y)=>
        Require(double.IsFinite(x)&&Math.Abs(x-y)<=AreaReserve*Math.Max(1,Math.Abs(y)),"CONE_TRIM_AREA");

    // Ordinals: lateral, bottom quarter disk, top quarter disk, phi=0
    // radial plane, phi=pi/2 radial plane. All analytic roles supplied by
    // reference independently, never inferred from producer face ordering.
    internal static Coverage[] Verify(MeshSnapshot mesh,MeshPoint apex,MeshPoint axis,MeshPoint seam,
        double alpha,double h0,double h1,double chord)
    {
        Require(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.FaceIndices.Count==mesh.TriangleCount&&mesh.TriangleCount<=4*MaxSegments+4&&
            Bounded(apex)&&Bounded(axis)&&Bounded(seam)&&double.IsFinite(alpha)&&alpha>0&&alpha<Math.PI/2&&
            double.IsFinite(h0)&&double.IsFinite(h1)&&h0>Eps&&h1>h0+Eps&&h1<=1e6&&
            double.IsFinite(chord)&&chord>0,"CONE_TRIM_SCOPE");
        var n=Unit(axis);var u=Unit(seam);
        Require(Math.Abs(Dot(n,u))<=1e-10,"CONE_TRIM_SCOPE");
        var v=Unit(Cross(n,u));u=Unit(Cross(v,n));
        double sin=Math.Sin(alpha),cos=Math.Cos(alpha),r0=h0*Math.Tan(alpha),r1=h1*Math.Tan(alpha);
        Require(r0>Eps&&r1<=1e6&&chord<r0&&cos>Eps,"CONE_TRIM_SCOPE");
        double s0=h0/cos,s1=h1/cos;
        MeshPoint Local(MeshPoint p)
        {
            Require(Bounded(p),"CONE_TRIM_VERTEX");
            var q=Sub(p,apex);return new(Dot(q,u),Dot(q,v),Dot(q,n));
        }

        // Exact world-coordinate welding, only for audit. No geometric
        // tolerance is used to merge identities or repair seams.
        var weld=new Dictionary<MeshPoint,int>();var local=new List<MeshPoint>();
        int[] map=new int[mesh.Positions.Count];
        for(int i=0;i<map.Length;i++)
        {
            var p=mesh.Positions[i];
            if(!weld.TryGetValue(p,out int id)){id=local.Count;weld.Add(p,id);local.Add(Local(p));}
            map[i]=id;
        }
        var triangles=Enumerable.Range(0,5).Select(_=>new HashSet<Tri>()).ToArray();
        var edges=new Dictionary<(int,int),(int Count,int Orientation)>();
        var used=new HashSet<int>();var sideIds=new HashSet<int>();
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mesh.FaceIndices[i];
            Require(role>=0&&role<5,"CONE_TRIM_ROLE");
            int a=map[mesh.TriangleIndices[3*i]],b=map[mesh.TriangleIndices[3*i+1]],c=map[mesh.TriangleIndices[3*i+2]];
            Require(a!=b&&b!=c&&a!=c,"CONE_TRIM_TOPOLOGY");
            Require(triangles[role].Add(Tri.Of(a,b,c)),"CONE_TRIM_TOPOLOGY");
            foreach(int id in new[]{a,b,c}){used.Add(id);if(role==0)sideIds.Add(id);}
            Edge(a,b);Edge(b,c);Edge(c,a);
        }
        void Edge(int a,int b)
        {
            var key=(Math.Min(a,b),Math.Max(a,b));edges.TryGetValue(key,out var e);
            edges[key]=(e.Count+1,e.Orientation+(a<b?1:-1));
        }
        Require(used.Count==local.Count&&edges.Values.All(e=>e.Count==2&&e.Orientation==0)&&
            used.Count-edges.Count+mesh.TriangleCount==2&&triangles.All(t=>t.Count>0),"CONE_TRIM_TOPOLOGY");

        // Reconcile side ring vertices with independent h/r/sector reference.
        // Pair by increasing azimuth only after proving distinct ordered
        // vertices on each ring; no assumed producer ordering or density.
        var bottom=new List<RingPoint>();var top=new List<RingPoint>();
        foreach(int id in sideIds)
        {
            var p=local[id];bool low=Near(p.Z,h0),high=Near(p.Z,h1);
            Require(low!=high&&p.X>=-Eps&&p.Y>=-Eps&&Near(Rho(p),low?r0:r1),"CONE_TRIM_VERTEX");
            (low?bottom:top).Add(new(id,Theta(p)));
        }
        bottom.Sort((a,b)=>a.Theta.CompareTo(b.Theta));top.Sort((a,b)=>a.Theta.CompareTo(b.Theta));
        int segments=bottom.Count-1;
        Require(segments>=1&&segments<=MaxSegments&&top.Count==bottom.Count&&
            mesh.TriangleCount==4*segments+4&&used.Count==2*segments+4,"CONE_TRIM_LAYOUT");
        for(int i=0;i<=segments;i++)
        {
            Require(Math.Abs(bottom[i].Theta-top[i].Theta)<=AngleReserve,"CONE_TRIM_PAIR");
            if(i==0||i==segments)
            {
                double end=i==0?0:Math.PI/2;
                Require(Math.Abs(bottom[i].Theta-end)<=AngleReserve&&Math.Abs(top[i].Theta-end)<=AngleReserve,"CONE_TRIM_SEAM");
            }
            if(i>0)Require(bottom[i].Theta-bottom[i-1].Theta>4*AngleReserve&&
                top[i].Theta-top[i-1].Theta>4*AngleReserve,"CONE_TRIM_ORDER");
        }
        int Center(double h)
        {
            int[] ids=Enumerable.Range(0,local.Count).Where(i=>Near(local[i].Z,h)&&Rho(local[i])<=Eps).ToArray();
            Require(ids.Length==1,"CONE_TRIM_CENTER");return ids[0];
        }
        int lowCenter=Center(h0),highCenter=Center(h1);

        // Chart proof: each paired azimuth interval is a distinct sector,
        // split into exactly two consistently oriented triangles. Consume
        // all triangles; duplicates, patches crossing sectors, holes and
        // equal-area replacements cannot satisfy the exact incidence sets.
        // The cap fans cover precisely the inscribed quarter polygons and
        // radial quadrilaterals cover their convex trims once.
        double sidePolygon=0,bottomPolygon=0,topPolygon=0;
        for(int i=0;i<segments;i++)
        {
            int a=bottom[i].Id,b=bottom[i+1].Id,c=top[i+1].Id,d=top[i].Id;
            ConsumeQuad(0,a,b,c,d);
            Consume(1,lowCenter,b,a);Consume(2,highCenter,d,c);
            double delta=bottom[i+1].Theta-bottom[i].Theta;
            sidePolygon+=(s1*s1-s0*s0)*Math.Sin(delta*sin)/2;
            bottomPolygon+=r0*r0*Math.Sin(delta)/2;topPolygon+=r1*r1*Math.Sin(delta)/2;
            BoundaryChord(a,b,r0);BoundaryChord(d,c,r1);
        }
        ConsumeQuad(3,lowCenter,bottom[0].Id,top[0].Id,highCenter);
        ConsumeQuad(4,lowCenter,highCenter,top[^1].Id,bottom[^1].Id);
        Require(triangles.All(t=>t.Count==0),"CONE_TRIM_COVERAGE");
        void Consume(int role,int a,int b,int c)=>
            Require(triangles[role].Remove(Tri.Of(a,b,c)),"CONE_TRIM_COVERAGE");
        void ConsumeQuad(int role,int a,int b,int c,int d)
        {
            var x=Tri.Of(a,b,c);var y=Tri.Of(a,c,d);
            if(triangles[role].Contains(x)&&triangles[role].Contains(y))
            {triangles[role].Remove(x);triangles[role].Remove(y);}
            else {Consume(role,a,b,d);Consume(role,b,c,d);}
        }
        void BoundaryChord(int a,int b,double radius)
        {
            var x=local[a];var y=local[b];
            double midpoint=Math.Sqrt(Math.Pow((x.X+y.X)/2,2)+Math.Pow((x.Y+y.Y)/2,2));
            // Numeric comparison reserve consumed INSIDE caller's budget.
            Require(radius-midpoint+Eps<=chord,"CONE_TRIM_CHORD");
        }

        // Independent developed polar chart: s=h/cos(alpha), psi=phi*sin(alpha).
        // For each oriented face compute actual chart triangle area, not
        // merely counts or expected area. Difference from curved sector is
        // exactly the arc/chord sector deficit for the paired-ring family.
        var measured=new double[5];
        MeshPoint Chart(MeshPoint p,int role)=>role switch
        {
            0=>new(p.Z/cos*Math.Cos(Theta(p)*sin),p.Z/cos*Math.Sin(Theta(p)*sin),0),
            1 or 2=>new(p.X,p.Y,0),
            3=>new(p.X,p.Z,0),
            _=>new(p.Z,p.Y,0)
        };
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mesh.FaceIndices[i];
            var a=Chart(local[map[mesh.TriangleIndices[3*i]]],role);
            var b=Chart(local[map[mesh.TriangleIndices[3*i+1]]],role);
            var c=Chart(local[map[mesh.TriangleIndices[3*i+2]]],role);
            double area=(role is 0 or 1?-1:1)*Cross(Sub(b,a),Sub(c,a)).Z/2;
            Require(double.IsFinite(area)&&area>0,"CONE_TRIM_ORIENTATION");measured[role]+=area;
        }
        double radial=(r0+r1)*(h1-h0)/2;
        double[] polygon={sidePolygon,bottomPolygon,topPolygon,radial,radial};
        double[] analytic={(s1*s1-s0*s0)*Math.PI*sin/4,Math.PI*r0*r0/4,Math.PI*r1*r1/4,radial,radial};
        int[] boundary={2*segments+2,segments+2,segments+2,4,4};
        var result=new Coverage[5];
        for(int i=0;i<5;i++)
        {
            AreaNear(measured[i],polygon[i]);
            Require(measured[i]<=analytic[i]+AreaReserve*Math.Max(1,analytic[i]),"CONE_TRIM_AREA");
            result[i]=new(measured[i],analytic[i],boundary[i]);
        }
        return result;
    }
}
