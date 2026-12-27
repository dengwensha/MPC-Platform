using System.Numerics;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Exact binary64 world-coordinate triangle intersections. Test-only;
// no spatial tolerance, canonical geometry, tessellator or renderer dependency.
internal static class IndependentWorldTriangleCompatibility
{
    private readonly record struct P(BigInteger X,BigInteger Y,BigInteger Z)
    {
        public static P operator -(P a,P b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        internal BigInteger At(int i)=>i==0?X:i==1?Y:Z;
        internal bool Zero=>X.IsZero&&Y.IsZero&&Z.IsZero;
    }
    private readonly record struct Q(BigInteger X,BigInteger Y);
    private readonly record struct R : IComparable<R>
    {
        private readonly BigInteger n,d;
        internal R(BigInteger numerator,BigInteger denominator)
        {
            if(denominator.IsZero)throw new InvalidDataException("WORLD_SECTION_DENOMINATOR");
            n=denominator.Sign<0?-numerator:numerator;
            d=BigInteger.Abs(denominator);
        }
        public int CompareTo(R other)=>(n*other.d).CompareTo(other.n*d);
    }
    private sealed class Triangle
    {
        internal readonly P[] Points;
        internal readonly P Normal;
        internal Triangle(P[] points)
        {
            Points=points;
            Normal=Cross(points[1]-points[0],points[2]-points[0]);
            Check(!Normal.Zero,"WORLD_TRIANGLE_DEGENERATE");
        }
    }
    internal sealed record Result(int Triangles,int Pairs,int SameFace,int CrossFace,
        int Disjoint,int Vertices,int Edges,int CrossEdges);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static P Convert(MeshPoint p)=>new(IndependentPlanarTrimOracle.Exact(p.X),
        IndependentPlanarTrimOracle.Exact(p.Y),IndependentPlanarTrimOracle.Exact(p.Z));
    private static P Cross(P a,P b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static BigInteger Dot(P a,P b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static int Axis(P p)=>!p.X.IsZero?0:!p.Y.IsZero?1:2;
    private static Q Project(P p,int drop)=>drop==0?new(p.Y,p.Z):drop==1?new(p.X,p.Z):new(p.X,p.Y);
    private static BigInteger Orient(Q a,Q b,Q c)=>(b.X-a.X)*(c.Y-a.Y)-(b.Y-a.Y)*(c.X-a.X);
    private static bool On(Q a,Q b,Q p)=>Orient(a,b,p).IsZero&&
        (p.X-a.X)*(p.X-b.X)+(p.Y-a.Y)*(p.Y-b.Y)<=0;
    private static bool Inside(Q[] t,Q p)
    {
        int a=Orient(t[0],t[1],p).Sign,b=Orient(t[1],t[2],p).Sign,c=Orient(t[2],t[0],p).Sign;
        return (a>=0&&b>=0&&c>=0)||(a<=0&&b<=0&&c<=0);
    }
    private static bool Coplanar(Triangle a,Triangle b,P[] shared)
    {
        // Drop a nonzero normal component: injective on the common plane.
        // Every vertex of the convex intersection is an input vertex or an
        // edge intersection. All must lie in the permitted common simplex.
        int axis=Axis(a.Normal);
        Q[] x=a.Points.Select(p=>Project(p,axis)).ToArray(),y=b.Points.Select(p=>Project(p,axis)).ToArray();
        Q[] s=shared.Select(p=>Project(p,axis)).ToArray();
        bool Allowed(Q p)=>s.Length==1?p==s[0]:s.Length==2&&On(s[0],s[1],p);
        if(x.Any(p=>Inside(y,p)&&!Allowed(p))||y.Any(p=>Inside(x,p)&&!Allowed(p)))return false;
        for(int i=0;i<3;i++)for(int j=0;j<3;j++)
        {
            Q p=x[i],q=x[(i+1)%3],r=y[j],t=y[(j+1)%3];
            int o1=Orient(p,q,r).Sign,o2=Orient(p,q,t).Sign,o3=Orient(r,t,p).Sign,o4=Orient(r,t,q).Sign;
            // Proper crossings are never part of a shared input vertex/edge.
            if(o1*o2<0&&o3*o4<0)return false;
            // Also covers collinear segment overlap and endpoint-edge touch.
            if((On(p,q,r)&&!Allowed(r))||(On(p,q,t)&&!Allowed(t))||
                (On(r,t,p)&&!Allowed(p))||(On(r,t,q)&&!Allowed(q)))return false;
        }
        return true;
    }
    private static (R Lo,R Hi) Section(P[] p,BigInteger[] distance,int axis)
    {
        var cut=new List<R>();
        for(int i=0;i<3;i++)
        {
            int j=(i+1)%3;
            var a=distance[i];var b=distance[j];
            if(a.IsZero)cut.Add(new(p[i].At(axis),BigInteger.One));
            if(a.Sign*b.Sign<0)
                cut.Add(new(p[i].At(axis)*b-p[j].At(axis)*a,b-a));
        }
        Check(cut.Count is 1 or 2,"WORLD_SECTION_SCOPE");
        if(cut.Count==1)return(cut[0],cut[0]);
        return cut[0].CompareTo(cut[1])<=0?(cut[0],cut[1]):(cut[1],cut[0]);
    }
    private static bool StrictSide(BigInteger[] d)=>d.All(x=>x.Sign>0)||d.All(x=>x.Sign<0);
    private static R Max(R a,R b)=>a.CompareTo(b)>=0?a:b;
    private static R Min(R a,R b)=>a.CompareTo(b)<=0?a:b;
    private static bool Compatible(Triangle a,Triangle b,P[] shared)
    {
        if(shared.Length==3)return false;
        for(int axis=0;axis<3;axis++)
            if(a.Points.Max(p=>p.At(axis))<b.Points.Min(p=>p.At(axis))||
                b.Points.Max(p=>p.At(axis))<a.Points.Min(p=>p.At(axis)))return shared.Length==0;
        var da=a.Points.Select(p=>Dot(b.Normal,p-b.Points[0])).ToArray();
        var db=b.Points.Select(p=>Dot(a.Normal,p-a.Points[0])).ToArray();
        if(StrictSide(da)||StrictSide(db))return shared.Length==0;
        P line=Cross(a.Normal,b.Normal);
        if(line.Zero)
        {
            Check(da.All(x=>x.IsZero)&&db.All(x=>x.IsZero),"WORLD_PARALLEL_PLANES");
            return Coplanar(a,b,shared);
        }
        // Nonparallel planes intersect in one line. The selected coordinate
        // is injective on that line; exact plane sections are closed intervals.
        int k=Axis(line);
        var x=Section(a.Points,da,k);var y=Section(b.Points,db,k);
        R lo=Max(x.Lo,y.Lo),hi=Min(x.Hi,y.Hi);
        if(shared.Length==0)return lo.CompareTo(hi)>0;
        R first=new(shared[0].At(k),BigInteger.One);
        if(shared.Length==1)return lo.CompareTo(first)==0&&hi.CompareTo(first)==0;
        R second=new(shared[1].At(k),BigInteger.One);
        return lo.CompareTo(Min(first,second))==0&&hi.CompareTo(Max(first,second))==0;
    }
    private static int Pair(Triangle a,Triangle b)
    {
        P[] shared=a.Points.Intersect(b.Points).ToArray();
        Check(Compatible(a,b,shared),"WORLD_UNEXPECTED_INTERSECTION");
        return shared.Length;
    }
    internal static int Pair(MeshPoint[] a,MeshPoint[] b)
    {
        Check(a.Length==3&&b.Length==3,"WORLD_TRIANGLE_SCOPE");
        return Pair(new Triangle(a.Select(Convert).ToArray()),new Triangle(b.Select(Convert).ToArray()));
    }
    internal static Result Inspect(MeshSnapshot mesh)
    {
        int n=mesh.TriangleCount;
        Check(n>0&&n<=256&&mesh.FaceIndices.Count==n&&mesh.TriangleIndices.Count==3*n,
            "WORLD_RESOURCE_SCOPE");
        var p=mesh.Positions.Select(Convert).ToArray();
        var triangles=Enumerable.Range(0,n).Select(t=>new Triangle(
            Enumerable.Range(0,3).Select(k=>p[mesh.TriangleIndices[3*t+k]]).ToArray())).ToArray();
        int same=0,cross=0,disjoint=0,vertices=0,edges=0,crossEdges=0;
        for(int i=0;i<n;i++)for(int j=i+1;j<n;j++)
        {
            bool different=mesh.FaceIndices[i]!=mesh.FaceIndices[j];
            if(different)cross++;else same++;
            switch(Pair(triangles[i],triangles[j]))
            {
                case 0:disjoint++;break;
                case 1:vertices++;break;
                case 2:edges++;if(different)crossEdges++;break;
            }
        }
        return new(n,same+cross,same,cross,disjoint,vertices,edges,crossEdges);
    }
}
