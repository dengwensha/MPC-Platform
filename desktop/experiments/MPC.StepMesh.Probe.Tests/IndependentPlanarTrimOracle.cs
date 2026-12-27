using System.Numerics;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Independent exact-binary64 chart certificate, not a world-to-chart mapper.
// The supplied chart points represent exact dyadic coordinates. No tolerance,
// snapping, producer topology, canonical evaluator or active admission.
internal static class IndependentPlanarTrimOracle
{
    internal readonly record struct Point(double X, double Y);
    internal sealed record Evidence(VerificationOutcome Outcome, string Code,
        int Vertices, int Triangles, int BoundaryEdges, int ArcEdges,
        BigInteger PolygonAreaNumerator, BigInteger AnalyticAreaNumerator, bool AnalyticAreaTimesPi)
    {
        // Both area numerators are in 2^-2149 mm²; quarter-disk analytic
        // area additionally multiplies by pi. Thus the deficit is symbolic
        // and exact, rather than an uncertified floating point subtraction.
        internal const int AreaExponent = -2149;
    }

    private const int MaxTriangles = 256, MaxVertices = 384;
    private const double MaxCoordinate = 1e6;
    private readonly record struct P(BigInteger X, BigInteger Y)
    {
        public static P operator -(P a, P b) => new(a.X-b.X,a.Y-b.Y);
        public static P operator +(P a, P b) => new(a.X+b.X,a.Y+b.Y);
    }
    private readonly record struct Key(int A,int B)
    {
        internal static Key Of(int a,int b) => a<b?new(a,b):new(b,a);
    }
    private readonly record struct Directed(int A,int B,int Triangle);
    private readonly record struct Tri(int A,int B,int C);
    private sealed class Failure(VerificationOutcome outcome,string code) : Exception(code)
    {
        internal VerificationOutcome Outcome { get; } = outcome;
    }
    private static void Require(bool ok,string code)
    {
        if(!ok) throw new Failure(VerificationOutcome.Violation,code);
    }
    private static void Scope(bool ok,string code)
    {
        if(!ok) throw new Failure(VerificationOutcome.Inconclusive,code);
    }

    // Every finite IEEE754 binary64 value is exactly integer * 2^-1074.
    // Exponent bits 0 are subnormal (no implicit leading 1). No intermediate
    // double subtraction/multiplication, even for tiny or translated charts.
    internal static BigInteger Exact(double x)
    {
        Scope(double.IsFinite(x)&&Math.Abs(x)<=MaxCoordinate,"PLANAR_COORDINATE_SCOPE");
        ulong bits=BitConverter.DoubleToUInt64Bits(x);
        int exp=(int)((bits>>52)&0x7ff);
        ulong mantissa=bits&0x000f_ffff_ffff_ffffUL;
        BigInteger n=exp==0?new BigInteger(mantissa):new BigInteger(mantissa|(1UL<<52))<<(exp-1);
        return (bits>>63)==0?n:-n;
    }
    private static P Convert(Point p)=>new(Exact(p.X),Exact(p.Y));
    private static BigInteger Cross(P a,P b)=>a.X*b.Y-a.Y*b.X;
    private static BigInteger Dot(P a,P b)=>a.X*b.X+a.Y*b.Y;
    private static BigInteger Orient(P a,P b,P c)=>Cross(b-a,c-a);
    private static bool On(P a,P b,P p)=>Orient(a,b,p).IsZero&&Dot(p-a,p-b)<=0;
    private static bool Intersect(P a,P b,P c,P d)
    {
        int s=Orient(a,b,c).Sign,t=Orient(a,b,d).Sign,u=Orient(c,d,a).Sign,v=Orient(c,d,b).Sign;
        return (s*t<0&&u*v<0)||(s==0&&On(a,b,c))||(t==0&&On(a,b,d))||
            (u==0&&On(c,d,a))||(v==0&&On(c,d,b));
    }

    internal static Evidence VerifyConvexQuad(IReadOnlyList<Point> corners,IReadOnlyList<Point> positions,
        IReadOnlyList<int> indices)=>Run(corners,0,0,false,positions,indices);
    internal static Evidence VerifyQuarterDisk(double radius,double chordBudget,IReadOnlyList<Point> positions,
        IReadOnlyList<int> indices)=>Run(null,radius,chordBudget,true,positions,indices);

    private static Evidence Run(IReadOnlyList<Point>? corners,double radius,double chord,bool arc,
        IReadOnlyList<Point> positions,IReadOnlyList<int> indices)
    {
        try { return Certify(corners,radius,chord,arc,positions,indices); }
        catch(Failure e) { return new(e.Outcome,e.Message,0,0,0,0,0,0,false); }
    }
    private static Evidence Certify(IReadOnlyList<Point>? corners,double radius,double chord,bool arc,
        IReadOnlyList<Point> positions,IReadOnlyList<int> indices)
    {
        Scope(positions.Count<=MaxVertices&&indices.Count<=3*MaxTriangles,"PLANAR_RESOURCE_SCOPE");
        Require(positions.Count>=3&&indices.Count>=3&&indices.Count%3==0,"PLANAR_BUFFERS");
        P[] p=positions.Select(Convert).ToArray();
        Require(p.Distinct().Count()==p.Length,"PLANAR_VERTEX_IDENTITY");
        var triangles=new List<Tri>();
        var edges=new Dictionary<Key,List<Directed>>();
        var links=Enumerable.Range(0,p.Length).Select(_=>new List<Key>()).ToArray();
        BigInteger twiceArea=0;
        void AddEdge(int a,int b,int ti)
        {
            Key k=Key.Of(a,b);
            if(!edges.TryGetValue(k,out var uses)) { uses=[]; edges.Add(k,uses); }
            uses.Add(new(a,b,ti));
        }
        for(int i=0;i<indices.Count;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            Require(a>=0&&a<p.Length&&b>=0&&b<p.Length&&c>=0&&c<p.Length&&a!=b&&b!=c&&a!=c,"PLANAR_INDEX");
            BigInteger area=Orient(p[a],p[b],p[c]);
            Require(area.Sign>0,"PLANAR_ORIENTATION");
            twiceArea+=area;
            int ti=triangles.Count;triangles.Add(new(a,b,c));
            AddEdge(a,b,ti);AddEdge(b,c,ti);AddEdge(c,a,ti);
            links[a].Add(Key.Of(b,c));links[b].Add(Key.Of(c,a));links[c].Add(Key.Of(a,b));
        }

        // One oriented triangular disk: dual adjacency, opposing internal
        // edges, unique directed boundary cycle and manifold vertex links.
        var next=new Dictionary<int,int>();var prev=new Dictionary<int,int>();
        var adjacent=triangles.Select(_=>new List<int>()).ToArray();
        foreach(var uses in edges.Values)
        {
            Require(uses.Count is 1 or 2,"PLANAR_EDGE_INCIDENCE");
            var a=uses[0];
            if(uses.Count==1)
                Require(next.TryAdd(a.A,a.B)&&prev.TryAdd(a.B,a.A),"PLANAR_BOUNDARY_BRANCH");
            else
            {
                var b=uses[1];
                Require(a.A==b.B&&a.B==b.A,"PLANAR_EDGE_ORIENTATION");
                adjacent[a.Triangle].Add(b.Triangle);adjacent[b.Triangle].Add(a.Triangle);
            }
        }
        Require(next.Count>=3&&prev.Count==next.Count&&next.Keys.All(prev.ContainsKey),"PLANAR_BOUNDARY");
        int first=next.Keys.First(),cur=first;
        var cycle=new List<int>();var seen=new HashSet<int>();
        do
        {
            Require(seen.Add(cur)&&next.ContainsKey(cur),"PLANAR_BOUNDARY");
            cycle.Add(cur);cur=next[cur];
        }while(cur!=first);
        Require(cycle.Count==next.Count&&p.Length-edges.Count+triangles.Count==1,"PLANAR_DISK");
        Require(Reach(0,i=>adjacent[i]).Count==triangles.Count,"PLANAR_DISCONNECTED");
        for(int v=0;v<p.Length;v++)
        {
            Require(links[v].Count>0&&links[v].Distinct().Count()==links[v].Count,"PLANAR_VERTEX_LINK");
            var graph=new Dictionary<int,List<int>>();
            void Link(int a,int b)
            {
                if(!graph.TryGetValue(a,out var list)){list=[];graph.Add(a,list);}
                list.Add(b);
            }
            foreach(var k in links[v]) {Link(k.A,k.B);Link(k.B,k.A);}
            bool boundary=next.ContainsKey(v);
            Require(graph.Values.All(x=>x.Count is 1 or 2)&&
                graph.Values.Count(x=>x.Count==1)==(boundary?2:0)&&
                Reach(graph.Keys.First(),i=>graph[i]).Count==graph.Count,"PLANAR_VERTEX_LINK");
        }

        P[] boundaryPoints=cycle.Select(i=>p[i]).ToArray();
        int arcEdges=0;
        BigInteger analyticArea;
        if(arc)
        {
            Scope(double.IsFinite(radius)&&radius>0&&radius<=MaxCoordinate&&double.IsFinite(chord)&&chord>0&&chord<radius,
                "PLANAR_ARC_SCOPE");
            BigInteger r=Exact(radius),b=Exact(chord);
            P origin=new(0,0),x=new(r,0),y=new(0,r);
            boundaryPoints=Rotate(boundaryPoints,origin);
            int ix=Array.IndexOf(boundaryPoints,x),iy=Array.IndexOf(boundaryPoints,y);
            Require(ix>0&&iy>ix,"PLANAR_ARC_CORNERS");
            LineChain(boundaryPoints,0,ix,origin,x);
            P[] closed=boundaryPoints.Append(origin).ToArray();
            LineChain(closed,iy,closed.Length-1,y,origin);
            for(int i=ix;i<=iy;i++)
            {
                P a=boundaryPoints[i];
                Require(a.X>=0&&a.Y>=0&&Dot(a,a)==r*r,"PLANAR_ARC_ENDPOINT");
                if(i==iy)break;
                P c=boundaryPoints[i+1];
                Require(Cross(a,c)>0,"PLANAR_ARC_ORDER");
                // For exact circle endpoints in one quarter, midpoint is the
                // minimum chord radius; both Hausdorff directions attain at
                // midpoint. r-|a+c|/2 <= b iff squared inequality below.
                Require(Dot(a+c,a+c)>=4*(r-b)*(r-b),"PLANAR_ARC_CHORD");
                arcEdges++;
            }
            // True area pi*r²/4 = (r²/2)*2^-2149*pi.
            // r is an integer in units 2^-1074. Half integer numerator
            // for the smallest subnormal radius is out of this result schema.
            Scope(r.IsEven,"PLANAR_AREA_SCOPE");
            analyticArea=r*r/2;
        }
        else
        {
            Scope(corners is not null&&corners.Count==4,"PLANAR_REFERENCE_SCOPE");
            P[] q=corners!.Select(Convert).ToArray();
            // Exact, strictly convex CCW four-sided reference. No inferred
            // polygon or tolerance; scope is a reviewed radial trapezoid.
            Scope(q.Distinct().Count()==4&&Enumerable.Range(0,4).All(i=>
                Enumerable.Range(0,4).Where(j=>j!=i&&j!=(i+1)%4)
                .All(j=>Orient(q[i],q[(i+1)%4],q[j])>0)),"PLANAR_REFERENCE_SCOPE");
            boundaryPoints=Rotate(boundaryPoints,q[0]);
            int[] ids=q.Select(v=>Array.IndexOf(boundaryPoints,v)).Append(boundaryPoints.Length).ToArray();
            Require(ids[0]==0&&Enumerable.Range(0,4).All(i=>ids[i]>=0&&ids[i+1]>ids[i]),"PLANAR_REFERENCE_CORNERS");
            var closed=boundaryPoints.Append(q[0]).ToArray();
            for(int i=0;i<4;i++) LineChain(closed,ids[i],ids[i+1],q[i],q[(i+1)%4]);
            analyticArea=TwiceArea(q);
        }

        BigInteger polygonArea=TwiceArea(boundaryPoints);
        Require(polygonArea>0,"PLANAR_BOUNDARY_AREA");
        // Convex bounded domain; all vertices (hence filled triangles) inside.
        for(int i=0;i<boundaryPoints.Length;i++)
        {
            P a=boundaryPoints[i],b=boundaryPoints[(i+1)%boundaryPoints.Length];
            Require(boundaryPoints.All(c=>Orient(a,b,c)>=0)&&p.All(c=>Orient(a,b,c)>=0),"PLANAR_CONTAINMENT");
        }

        // Exact exceptional-set handling: no crossing/touching nonincident
        // edges, and no collinear same-ray overlap at a shared endpoint.
        Key[] all=edges.Keys.ToArray();
        for(int i=0;i<all.Length;i++)
        for(int j=i+1;j<all.Length;j++)
        {
            Key a=all[i],b=all[j];
            int common=a.A==b.A||a.A==b.B?a.A:a.B==b.A||a.B==b.B?a.B:-1;
            if(common>=0)
            {
                P u=p[a.A==common?a.B:a.A]-p[common],v=p[b.A==common?b.B:b.A]-p[common];
                Require(!Cross(u,v).IsZero||Dot(u,v)<0,"PLANAR_EDGE_OVERLAP");
            }
            else Require(!Intersect(p[a.A],p[a.B],p[b.A],p[b.B]),"PLANAR_EDGE_INTERSECTION");
        }
        // Also reject strict containment of a nonincident vertex in a
        // triangle, which could otherwise escape edge crossing detection.
        foreach(var t in triangles)
            for(int i=0;i<p.Length;i++)
                if(i!=t.A&&i!=t.B&&i!=t.C)
                    Require(!(Orient(p[t.A],p[t.B],p[i])>0&&Orient(p[t.B],p[t.C],p[i])>0&&
                        Orient(p[t.C],p[t.A],p[i])>0),"PLANAR_TRIANGLE_OVERLAP");
        // Closed finite union of nonoverlapping triangles inside domain;
        // exact equal area and certified boundary exclude any uncovered point.
        Require(twiceArea==polygonArea&& (arc||polygonArea==analyticArea),"PLANAR_COVERAGE");
        return new(VerificationOutcome.Certified,"PLANAR_CERTIFIED",p.Length,triangles.Count,next.Count,
            arcEdges,polygonArea,analyticArea,arc);
    }

    private static HashSet<int> Reach(int start,Func<int,IEnumerable<int>> neighbors)
    {
        var reached=new HashSet<int>{start};var work=new Queue<int>();work.Enqueue(start);
        while(work.TryDequeue(out int i))foreach(int n in neighbors(i))if(reached.Add(n))work.Enqueue(n);
        return reached;
    }
    private static P[] Rotate(P[] a,P first)
    {
        int i=Array.IndexOf(a,first);Require(i>=0,"PLANAR_REFERENCE_CORNERS");
        return a.Skip(i).Concat(a.Take(i)).ToArray();
    }
    private static void LineChain(P[] a,int first,int last,P from,P to)
    {
        Require(a[first]==from&&a[last]==to,"PLANAR_REFERENCE_CORNERS");
        P d=to-from;
        BigInteger lastPosition=-1;
        for(int i=first;i<=last;i++)
        {
            BigInteger t=Dot(a[i]-from,d);
            Require(On(from,to,a[i])&&t>lastPosition,"PLANAR_LINE_CHAIN");
            lastPosition=t;
        }
    }
    private static BigInteger TwiceArea(P[] polygon)
    {
        BigInteger a=0;
        for(int i=0;i<polygon.Length;i++)a+=Cross(polygon[i],polygon[(i+1)%polygon.Length]);
        return a;
    }
}
