using System.Numerics;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Exact local-coordinate quarter-cone side radial-projection certificate.
// No atan2, sampled surface extrema, producer layout or active admission.
// Ideal cone slope and local positions are exact binary64 dyadics. Actual
// STEP/world-frame rounding and support/normal deviation remain separate.
internal static class IndependentConeSliceOracle
{
    internal readonly record struct ConePoint(double X,double Y,double Height);
    internal sealed record ConeChartProof(VerificationOutcome Outcome,string Code,int Vertices,int Triangles,
        int BoundaryEdges,int ArcEdges,int CriticalHeights,int OpenSlabs,int SliceChecks,int HorizontalInteriorEdges);

    private const int MaxTriangles=128,MaxVertices=192;
    private const double MaxCoordinate=1e6;
    private readonly record struct P(BigInteger X,BigInteger Y,BigInteger Z)
    {
        public static P operator -(P a,P b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    }
    private readonly record struct Key(int A,int B)
    {
        internal static Key Of(int a,int b)=>a<b?new(a,b):new(b,a);
    }
    private readonly record struct Directed(int A,int B,int Triangle);
    private readonly record struct Triangle(int A,int B,int C);
    // Denominator >0; comparison of angular rays only needs the numerators.
    private readonly record struct Ray(BigInteger X,BigInteger Y);
    private readonly record struct SliceSegment(Key A,Key B);
    private sealed class ConeFailure(VerificationOutcome outcome,string code):Exception(code)
    {
        internal VerificationOutcome Outcome {get;}=outcome;
    }
    private static void Require(bool ok,string code)
    {
        if(!ok)throw new ConeFailure(VerificationOutcome.Violation,code);
    }
    private static void Scope(bool ok,string code)
    {
        if(!ok)throw new ConeFailure(VerificationOutcome.Inconclusive,code);
    }
    private static BigInteger Exact(double x)
    {
        Scope(double.IsFinite(x)&&Math.Abs(x)<=MaxCoordinate,"CONE_SLICE_COORDINATE_SCOPE");
        return IndependentPlanarTrimOracle.Exact(x);
    }
    private static P Convert(ConePoint x)=>new(Exact(x.X),Exact(x.Y),Exact(x.Height));
    private static P Cross(P a,P b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static BigInteger RayCross(Ray a,Ray b)=>a.X*b.Y-a.Y*b.X;
    private static BigInteger RadialDot(P n,P p)=>n.X*p.X+n.Y*p.Y;
    private static bool SameRay(Ray a,Ray b)=>RayCross(a,b).IsZero;

    internal static ConeChartProof Verify(double slope,double h0,double h1,double chord,
        IReadOnlyList<ConePoint> vertices,IReadOnlyList<int> indices)
    {
        try { return Certify(slope,h0,h1,chord,vertices,indices); }
        catch(ConeFailure e) {return new(e.Outcome,e.Message,0,0,0,0,0,0,0,0);}
    }

    private static ConeChartProof Certify(double slope,double h0,double h1,double chord,
        IReadOnlyList<ConePoint> vertices,IReadOnlyList<int> indices)
    {
        Scope(vertices.Count<=MaxVertices&&indices.Count<=3*MaxTriangles,"CONE_SLICE_RESOURCE_SCOPE");
        Require(vertices.Count>=3&&indices.Count>=3&&indices.Count%3==0,"CONE_SLICE_BUFFERS");
        BigInteger k=Exact(slope),low=Exact(h0),high=Exact(h1),budget=Exact(chord);
        Scope(k>0&&low>0&&high>low&&budget>0&&(budget<<1074)<k*low,"CONE_SLICE_REFERENCE_SCOPE");
        // h and k each have scale 2^-1074; compare squared product with
        // radial squared after aligning exact integer scales.
        P[] p=vertices.Select(Convert).ToArray();
        Require(p.Distinct().Count()==p.Length,"CONE_SLICE_VERTEX_IDENTITY");
        foreach(P v in p)
        {
            Require(v.X>=0&&v.Y>=0&&v.Z>=low&&v.Z<=high&&v.X+v.Y>0,"CONE_SLICE_DOMAIN");
            Scope(((v.X*v.X+v.Y*v.Y)<<2148)==k*k*v.Z*v.Z,"CONE_SLICE_SUPPORT_SCOPE");
        }
        // Affine wedge/height/axis separation valid over every filled triangle.
        // det d(phi,h)/d(s,t) = (Nx*x+Ny*y)/(x²+y²).
        // Numerator affine; strictly positive at all vertices is sufficient
        // everywhere. This is the actual radial map, not linear interpolation
        // of transformed corner coordinates.
        var triangles=new List<Triangle>();var edges=new Dictionary<Key,List<Directed>>();
        var links=Enumerable.Range(0,p.Length).Select(_=>new List<Key>()).ToArray();
        void AddEdge(int a,int b,int ti)
        {
            var key=Key.Of(a,b);
            if(!edges.TryGetValue(key,out var uses)){uses=[];edges.Add(key,uses);}
            uses.Add(new(a,b,ti));
        }
        for(int i=0;i<indices.Count;i+=3)
        {
            int a=indices[i],b=indices[i+1],c=indices[i+2];
            Require(a>=0&&a<p.Length&&b>=0&&b<p.Length&&c>=0&&c<p.Length&&a!=b&&b!=c&&a!=c,"CONE_SLICE_INDEX");
            P n=Cross(p[b]-p[a],p[c]-p[a]);
            Require(RadialDot(n,p[a])>0&&RadialDot(n,p[b])>0&&RadialDot(n,p[c])>0,"CONE_SLICE_JACOBIAN");
            int ti=triangles.Count;triangles.Add(new(a,b,c));
            AddEdge(a,b,ti);AddEdge(b,c,ti);AddEdge(c,a,ti);
            links[a].Add(Key.Of(b,c));links[b].Add(Key.Of(c,a));links[c].Add(Key.Of(a,b));
        }

        // One manifold disk, with oriented boundary correspondence to the
        // independent reference. No requirement of paired rings or cap fans.
        var next=new Dictionary<int,int>();var prev=new Dictionary<int,int>();
        var adjacent=triangles.Select(_=>new List<int>()).ToArray();
        int arcEdges=0,horizontalInterior=0;
        foreach(var uses in edges.Values)
        {
            Require(uses.Count is 1 or 2,"CONE_SLICE_EDGE_INCIDENCE");
            Directed a=uses[0];
            if(uses.Count==2)
            {
                Directed b=uses[1];
                Require(a.A==b.B&&a.B==b.A,"CONE_SLICE_EDGE_ORIENTATION");
                adjacent[a.Triangle].Add(b.Triangle);adjacent[b.Triangle].Add(a.Triangle);
                if(p[a.A].Z==p[a.B].Z)horizontalInterior++;
                continue;
            }
            Require(next.TryAdd(a.A,a.B)&&prev.TryAdd(a.B,a.A),"CONE_SLICE_BOUNDARY_BRANCH");
            P u=p[a.A],v=p[a.B];
            bool bottom=u.Z==low&&v.Z==low,top=u.Z==high&&v.Z==high;
            bool seam0=u.Y.IsZero&&v.Y.IsZero,seam90=u.X.IsZero&&v.X.IsZero;
            Require((bottom?1:0)+(top?1:0)+(seam0?1:0)+(seam90?1:0)==1,"CONE_SLICE_BOUNDARY");
            if(bottom||top)
            {
                BigInteger turn=u.X*v.Y-u.Y*v.X;
                Require(bottom?turn>0:turn<0,"CONE_SLICE_BOUNDARY_ORDER");
                BigInteger r=k*u.Z,b=budget<<1074;
                BigInteger sx=u.X+v.X,sy=u.Y+v.Y;
                Require(((sx*sx+sy*sy)<<2148)>=4*(r-b)*(r-b),"CONE_SLICE_CHORD");
                arcEdges++;
            }
            else Require(seam0?u.Z>v.Z:u.Z<v.Z,"CONE_SLICE_BOUNDARY_ORDER");
        }
        Require(next.Count>=4&&prev.Count==next.Count&&next.Keys.All(prev.ContainsKey),"CONE_SLICE_BOUNDARY");
        int first=next.Keys.First(),cur=first;var cycle=new HashSet<int>();
        do
        {
            Require(cycle.Add(cur)&&next.ContainsKey(cur),"CONE_SLICE_BOUNDARY");
            cur=next[cur];
        }while(cur!=first);
        Require(cycle.Count==next.Count&&p.Length-edges.Count+triangles.Count==1,"CONE_SLICE_DISK");
        Require(Reach(0,i=>adjacent[i]).Count==triangles.Count,"CONE_SLICE_DISCONNECTED");
        for(int v=0;v<p.Length;v++)
        {
            Require(links[v].Count>0&&links[v].Distinct().Count()==links[v].Count,"CONE_SLICE_VERTEX_LINK");
            var graph=new Dictionary<int,List<int>>();
            void Link(int a,int b)
            {
                if(!graph.TryGetValue(a,out var list)){list=[];graph.Add(a,list);}
                list.Add(b);
            }
            foreach(var e in links[v]){Link(e.A,e.B);Link(e.B,e.A);}
            Require(graph.Values.All(x=>x.Count is 1 or 2)&&
                graph.Values.Count(x=>x.Count==1)==(next.ContainsKey(v)?2:0)&&
                Reach(graph.Keys.First(),i=>graph[i]).Count==graph.Count,"CONE_SLICE_VERTEX_LINK");
        }

        // Exhaustive finite height partition. Slice topology is constant on
        // each OPEN slab between vertex heights. Test its combinatorial path
        // at the rational midpoint. Strict Jacobian means every segment's
        // angular order cannot reverse anywhere in that slab; a continuous
        // strictly monotone chain between the two seams covers the full range.
        // Critical slices are checked individually, including shared horizontal
        // edges (one geometric segment) and vertices where the chain changes.
        // No finite angular sampling assumption and no omitted exceptional set.
        BigInteger[] heights=p.Select(x=>x.Z).Distinct().OrderBy(x=>x).ToArray();
        Require(heights[0]==low&&heights[^1]==high,"CONE_SLICE_HEIGHT_COVERAGE");
        for(int i=0;i<heights.Length;i++)
        {
            CheckSlice(2*heights[i],p,triangles,edges);
            if(i+1<heights.Length)CheckSlice(heights[i]+heights[i+1],p,triangles,edges);
        }
        return new(VerificationOutcome.Certified,"CONE_SLICE_CERTIFIED",p.Length,triangles.Count,
            next.Count,arcEdges,heights.Length,heights.Length-1,2*heights.Length-1,horizontalInterior);
    }

    private static void CheckSlice(BigInteger twiceHeight,P[] p,List<Triangle> triangles,
        Dictionary<Key,List<Directed>> edges)
    {
        var nodes=new Dictionary<Key,Ray>();
        var segments=new Dictionary<SliceSegment,int>();
        foreach(var t in triangles)
        {
            var hit=new HashSet<Key>();
            void AddVertex(int i)
            {
                var key=new Key(i,i);nodes.TryAdd(key,new(p[i].X,p[i].Y));hit.Add(key);
            }
            void Hit(int i,int j)
            {
                P a=p[i],b=p[j];
                BigInteger az=2*a.Z,bz=2*b.Z;
                if(twiceHeight==az)AddVertex(i);
                if(twiceHeight==bz)AddVertex(j);
                if((twiceHeight>az&&twiceHeight<bz)||(twiceHeight>bz&&twiceHeight<az))
                {
                    // Positive rational denominator; store homogeneous ray
                    // numerator since angle is invariant under that scale.
                    if(az>bz){(a,b)=(b,a);(az,bz)=(bz,az);}
                    BigInteger d=bz-az,n=twiceHeight-az;
                    var key=Key.Of(i,j);
                    nodes.TryAdd(key,new(a.X*d+(b.X-a.X)*n,a.Y*d+(b.Y-a.Y)*n));
                    hit.Add(key);
                }
            }
            Hit(t.A,t.B);Hit(t.B,t.C);Hit(t.C,t.A);
            Require(hit.Count<=2,"CONE_SLICE_HORIZONTAL_TRIANGLE");
            if(hit.Count<2)continue;
            var ends=hit.ToArray();
            int sign=RayCross(nodes[ends[0]],nodes[ends[1]]).Sign;
            Require(sign!=0,"CONE_SLICE_ZERO_INTERVAL");
            var segment=sign>0?new SliceSegment(ends[0],ends[1]):new SliceSegment(ends[1],ends[0]);
            if(segments.TryGetValue(segment,out int count))
            {
                // At critical heights only, two incident triangles can
                // contribute the SAME horizontal topological edge.
                Require(count==1&&segment.A.A==segment.A.B&&segment.B.A==segment.B.B&&
                    edges.TryGetValue(Key.Of(segment.A.A,segment.B.A),out var uses)&&uses.Count==2,
                    "CONE_SLICE_DUPLICATE_INTERVAL");
                segments[segment]=2;
            }
            else segments.Add(segment,1);
        }
        Require(nodes.Count>=2,"CONE_SLICE_EMPTY");
        Key[] order=nodes.Keys.ToArray();
        Array.Sort(order,(a,b)=>-RayCross(nodes[a],nodes[b]).Sign);
        Require(nodes[order[0]].Y.IsZero&&nodes[order[^1]].X.IsZero,"CONE_SLICE_SEAM_COVERAGE");
        for(int i=1;i<order.Length;i++)
        {
            Require(!SameRay(nodes[order[i-1]],nodes[order[i]])&&
                segments.ContainsKey(new(order[i-1],order[i])),"CONE_SLICE_GAP_OR_OVERLAP");
        }
        Require(segments.Count==order.Length-1,"CONE_SLICE_GAP_OR_OVERLAP");
    }
    private static HashSet<int> Reach(int start,Func<int,IEnumerable<int>> adjacent)
    {
        var seen=new HashSet<int>{start};var queue=new Queue<int>();queue.Enqueue(start);
        while(queue.TryDequeue(out int i))foreach(int n in adjacent(i))if(seen.Add(n))queue.Enqueue(n);
        return seen;
    }
}
