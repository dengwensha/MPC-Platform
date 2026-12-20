using MPC.Geometry.Primitives;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

public sealed record OrthogonalShellAuditResult(int Patches, int GridEdges, double Area, double SignedVolume);

// Independent geometric cell decomposition for already individually validated
// orthogonal planar faces. No tessellator, renderer, snapping or healing.
// Exact coordinate levels; near-coincident distinct levels are unsupported.
// Not a general planar/curved B-Rep validity proof.
public static class OrthogonalShellIntersectionAudit
{
    public const int MaxLevelsPerAxis=24;
    public const int MaxPatches=4096;
    private const double MinLevelSeparation=1e-8;
    private sealed record Region(int Axis,int Sign,double Level,Point3D[][] Loops);

    public static OrthogonalShellAuditResult CheckAfterFaceValidation(IReadOnlyList<Face> faces,
        CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(faces);
        cancellationToken.ThrowIfCancellationRequested();
        Require(faces.Count is >=4 and <=64,"ORTHO_FACE_CAP");
        var regions=new List<Region>(faces.Count);
        var levels=new SortedSet<double>[] {new(),new(),new()};
        foreach(var face in faces)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if(face.Surface is not Plane3D plane)throw new ArgumentException("ORTHO_SURFACE");
            double[] normal=[plane.Normal.X,plane.Normal.Y,plane.Normal.Z];
            int axis=Array.FindIndex(normal,n=>Math.Abs(n)==1);
            Require(axis>=0 && normal.Where((_,i)=>i!=axis).All(n=>n==0),"ORTHO_AXIS");
            Require(Enum.IsDefined(face.Orientation)&&face.InnerLoopUses.Count<=BoundedContourTriangulator.MaxHoles,"ORTHO_FACE_SCOPE");
            int sign=(normal[axis]>0?1:-1)*(face.Orientation==FaceOrientation.Forward?1:-1);
            double level=Coordinate(plane.Origin,axis);
            var loops=new List<Point3D[]>();
            int count=0;
            foreach(var loop in new[]{face.OuterLoopUse}.Concat(face.InnerLoopUses))
            {
                var uses=loop.Loop.EdgeUses;
                Require(uses.Count>=4 && uses.Count<=BoundedContourTriangulator.MaxVertices-count,"ORTHO_VERTEX_CAP");
                count+=uses.Count;
                var points=uses.Select(use=>use.StartVertex.Position).ToArray();
                for(int i=0;i<points.Length;i++)
                {
                    var a=points[i];var b=points[(i+1)%points.Length];
                    Require(uses[i].Edge.Curve is Line3D && Coordinate(a,axis)==level &&
                        Coordinate(b,axis)==level,"ORTHO_BOUNDARY");
                    Require(Enumerable.Range(0,3).Count(k=>Coordinate(a,k)!=Coordinate(b,k))==1,"ORTHO_EDGE_AXIS");
                    for(int k=0;k<3;k++)
                    {
                        double x=Coordinate(a,k);
                        Require(double.IsFinite(x)&&Math.Abs(x)<=1e6,"ORTHO_COORDINATE");
                        levels[k].Add(x);
                        Require(levels[k].Count<=MaxLevelsPerAxis,"ORTHO_GRID_CAP");
                    }
                }
                loops.Add(points);
            }
            regions.Add(new(axis,sign,level,loops.ToArray()));
        }
        var grid=levels.Select(s=>s.ToArray()).ToArray();
        foreach(var g in grid)
        {
            Require(g.Length>=2,"ORTHO_GRID_DIMENSION");
            for(int k=1;k<g.Length;k++)
                Require(g[k]-g[k-1]>MinLevelSeparation,"ORTHO_LEVEL_SEPARATION");
        }

        // Every open rectangular grid cell is entirely inside or outside an
        // orthogonal face (no edge can cut its interior). Duplicate cells expose
        // coplanar overlaps; perimeter incidence exposes perpendicular crossings.
        var cells=new HashSet<(int Axis,int Level,int U,int V)>();
        var edges=new Dictionary<((int,int,int) A,(int,int,int) B),List<(int Patch,int Sign)>>();
        var vertices=new Dictionary<(int,int,int),HashSet<int>>();
        double area=0,volume=0;
        foreach(var region in regions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int a=region.Axis,u=(a+1)%3,v=(a+2)%3;
            int level=Array.BinarySearch(grid[a],region.Level);
            Require(level>=0,"ORTHO_GRID_INVARIANT");
            double covered=0;
            for(int i=0;i<grid[u].Length-1;i++)
                for(int j=0;j<grid[v].Length-1;j++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    double x=(grid[u][i]+grid[u][i+1])/2;
                    double y=(grid[v][j]+grid[v][j+1])/2;
                    if(!Inside(region.Loops[0],u,v,x,y)||
                        region.Loops.Skip(1).Any(loop=>Inside(loop,u,v,x,y)))continue;
                    Require(cells.Count<MaxPatches,"ORTHO_PATCH_CAP");
                    int id=cells.Count;
                    Require(cells.Add((a,level,i,j)),"ORTHO_COPLANAR_OVERLAP");
                    (int,int,int) VertexAt(int ui,int vi)
                    {
                        int[] q=new int[3];q[a]=level;q[u]=ui;q[v]=vi;
                        return(q[0],q[1],q[2]);
                    }
                    var corners=new[]{VertexAt(i,j),VertexAt(i+1,j),VertexAt(i+1,j+1),VertexAt(i,j+1)};
                    if(region.Sign<0)Array.Reverse(corners);
                    for(int k=0;k<4;k++)
                    {
                        var from=corners[k];var to=corners[(k+1)%4];
                        bool forward=from.CompareTo(to)<0;
                        var key=forward?(from,to):(to,from);
                        if(!edges.TryGetValue(key,out var uses))edges.Add(key,uses=[]);
                        uses.Add((id,forward?1:-1));
                        if(!vertices.TryGetValue(from,out var at))vertices.Add(from,at=[]);
                        at.Add(id);
                    }
                    double cellArea=(grid[u][i+1]-grid[u][i])*(grid[v][j+1]-grid[v][j]);
                    covered+=cellArea;
                    volume+=cellArea*region.Sign*(region.Level-grid[a][0])/3;
                }
            double expected=Area(region.Loops[0],u,v)-
                region.Loops.Skip(1).Sum(loop=>Area(loop,u,v));
            Require(expected>0 && Math.Abs(covered-expected)<=Math.Max(1e-8,expected*1e-10),"ORTHO_FACE_COVERAGE");
            area+=covered;
        }
        Require(cells.Count>0,"ORTHO_EMPTY_GRID");
        var adjacency=Enumerable.Range(0,cells.Count).Select(_=>new List<int>()).ToArray();
        var links=new Dictionary<(int,int,int),List<(int A,int B)>>();
        foreach(var pair in edges)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uses=pair.Value;
            // A transverse crossing produces four incident patches, an open
            // seam one, and inconsistent orientation two with equal signs.
            Require(uses.Count==2&&uses[0].Patch!=uses[1].Patch&&uses[0].Sign+uses[1].Sign==0,
                "ORTHO_GRID_EDGE_INCIDENCE");
            int a=uses[0].Patch,b=uses[1].Patch;
            adjacency[a].Add(b);adjacency[b].Add(a);
            foreach(var vertex in new[]{pair.Key.A,pair.Key.B})
            {
                if(!links.TryGetValue(vertex,out var local))links.Add(vertex,local=[]);
                local.Add((a,b));
            }
        }
        foreach(var pair in vertices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var local=pair.Value.ToDictionary(i=>i,_=>new List<int>());
            foreach(var(a,b) in links[pair.Key])
            {
                local[a].Add(b);local[b].Add(a);
            }
            // A point-only self-contact creates disconnected cycles.
            Require(local.Count>=3&&local.Values.All(l=>l.Count==2)&&
                Reach(local.Keys.First(),i=>local[i])==local.Count,"ORTHO_GRID_VERTEX_LINK");
        }
        Require(Reach(0,i=>adjacency[i])==cells.Count,"ORTHO_GRID_DISCONNECTED");
        Require(double.IsFinite(volume)&&volume>1e-8,"ORTHO_OUTWARD");
        cancellationToken.ThrowIfCancellationRequested();
        return new(cells.Count,edges.Count,area,volume);
    }

    private static int Reach(int start,Func<int,IEnumerable<int>> next)
    {
        var seen=new HashSet<int>{start};var queue=new Queue<int>();queue.Enqueue(start);
        while(queue.TryDequeue(out int current))
            foreach(int i in next(current))if(seen.Add(i))queue.Enqueue(i);
        return seen.Count;
    }
    private static double Coordinate(Point3D p,int axis)=>axis==0?p.X:axis==1?p.Y:p.Z;
    private static bool Inside(Point3D[] p,int u,int v,double x,double y)
    {
        bool inside=false;
        for(int i=0;i<p.Length;i++)
        {
            var a=p[i];var b=p[(i+1)%p.Length];
            double ay=Coordinate(a,v),by=Coordinate(b,v);
            // Horizontal edges never cross a midpoint scanline. Vertical edges
            // have constant U, so no floating division or extrapolation.
            if((ay>y)!=(by>y)&&Coordinate(a,u)>x)inside=!inside;
        }
        return inside;
    }
    private static double Area(Point3D[] p,int u,int v)
    {
        double x=Coordinate(p[0],u),y=Coordinate(p[0],v),sum=0;
        for(int i=0;i<p.Length;i++)
        {
            var a=p[i];var b=p[(i+1)%p.Length];
            sum+=(Coordinate(a,u)-x)*(Coordinate(b,v)-y)-(Coordinate(a,v)-y)*(Coordinate(b,u)-x);
        }
        return Math.Abs(sum)/2;
    }
    private static void Require(bool condition,string code)
    {
        if(!condition)throw new ArgumentException(code);
    }
}
