using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Exact narrow right-cylinder experiment: two semicylinder faces, two
// circular caps, two axial line edges, Z-aligned, no holes. All four arc
// samples are owned once per canonical edge, shared across the two faces.
internal static class CanonicalCylinderSolidTessellator
{
    internal const double ChordTolerance=0.01;
    private const double Epsilon=1e-8;

    internal static SolidMeshResult Create(Solid solid,Guid revision,CancellationToken token)
        => CreateCore(solid,revision,token,null,out _);

    // Internal headless experiment only: no published provenance/Viewer admission.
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
        Require(solid.InnerShells.Count==0&&solid.OuterShell.IsClosed&&solid.OuterShell.Count==4,"CYL_SCOPE");
        var faces=solid.OuterShell.Faces.ToArray();
        Require(faces.Select(f=>f.Id).Distinct().Count()==4&&faces.All(f=>f.InnerLoopUses.Count==0),"CYL_SCOPE");
        var sides=faces.Where(f=>f.Surface is Cylinder3D).ToArray();
        var caps=faces.Where(f=>f.Surface is Plane3D).OrderBy(f=>((Plane3D)f.Surface).Origin.Z).ToArray();
        Require(sides.Length==2&&caps.Length==2,"CYL_SURFACE");
        var cylinder=(Cylinder3D)sides[0].Surface;
        double cx=cylinder.AxisOrigin.X,cy=cylinder.AxisOrigin.Y,r=cylinder.Radius;
        tolerance=profile?.PlanCircularSection(r);
        double low=((Plane3D)caps[0].Surface).Origin.Z,high=((Plane3D)caps[1].Surface).Origin.Z;
        Require(high-low>Epsilon,"CYL_HEIGHT");
        foreach(var side in sides)
        {
            var s=(Cylinder3D)side.Surface;
            Require(Axial(s.AxisDirection)&&s.AxisOrigin.X==cx&&s.AxisOrigin.Y==cy&&s.Radius==r&&
                side.Orientation==FaceOrientation.Forward,"CYL_AXIS");
        }
        for(int i=0;i<2;i++)
        {
            var cap=caps[i];var plane=(Plane3D)cap.Surface;
            double sign=cap.Orientation==FaceOrientation.Forward?1:-1;
            Require(Enum.IsDefined(cap.Orientation)&&Axial(plane.Normal)&&sign*plane.Normal.Z==(i==0?-1:1),
                "CYL_CAP_NORMAL");
        }

        var incidence=new Dictionary<Edge,List<(Face Face,int Sign)>>(ReferenceEqualityComparer.Instance);
        var vertices=new HashSet<Vertex>(ReferenceEqualityComparer.Instance);
        foreach(var face in faces)
        {
            token.ThrowIfCancellationRequested();
            var loop=face.OuterLoopUse;
            var uses=loop.Loop.EdgeUses;
            bool cap=face.Surface is Plane3D;
            Require(uses.Count==(cap?2:4)&&uses.Count(u=>u.Edge.Curve is Circle3D)==2&&
                uses.Count(u=>u.Edge.Curve is Line3D)==(cap?0:2),"CYL_BOUNDARY");
            foreach(var use in uses)
            {
                int sign=(use.Direction==EdgeUseDirection.Forward?1:-1)*
                    (loop.Direction==LoopUseDirection.Forward?1:-1);
                if(!incidence.TryGetValue(use.Edge,out var list))incidence.Add(use.Edge,list=[]);
                list.Add((face,sign));
                vertices.Add(use.StartVertex);vertices.Add(use.EndVertex);
            }
        }
        Require(incidence.Count==6&&vertices.Count==4&&vertices.Select(v=>v.Position).Distinct().Count()==4,
            "CYL_TOPOLOGY");
        var samples=new Dictionary<Edge,CircularEdgePolyline>(ReferenceEqualityComparer.Instance);
        foreach(var pair in incidence)
        {
            token.ThrowIfCancellationRequested();
            var edge=pair.Key;var uses=pair.Value;
            Require(uses.Count==2&&!ReferenceEquals(uses[0].Face,uses[1].Face)&&uses[0].Sign+uses[1].Sign==0,
                "CYL_TOPOLOGY");
            var a=Point(edge.StartVertex.Position);var b=Point(edge.EndVertex.Position);
            if(edge.Curve is Circle3D circle)
            {
                Require(uses.Count(u=>u.Face.Surface is Plane3D)==1&&Axial(circle.Normal)&&circle.Radius==r&&
                    circle.Center.X==cx&&circle.Center.Y==cy&&a.Z==circle.Center.Z&&b.Z==a.Z&&
                    (a.Z==low||a.Z==high),"CYL_CIRCLE");
                var cap=uses.Single(u=>u.Face.Surface is Plane3D).Face;
                Require(((Plane3D)cap.Surface).Origin.Z==a.Z,"CYL_CIRCLE");
                if(profile is null)
                    samples.Add(edge,CanonicalCircularEdgeSampler.SampleHalfCircle(edge,ChordTolerance,token));
                else
                {
                    var sampled=CanonicalCircularEdgeSampler.SampleParametricHalfCircle(edge,profile,token);
                    Require(sampled.Tolerance==tolerance,"CYL_SAMPLING");
                    samples.Add(edge,sampled.Polyline);
                }
            }
            else if(edge.Curve is Line3D line)
            {
                Require(uses.All(u=>u.Face.Surface is Cylinder3D)&&Axial(line.Direction)&&
                    a.X==b.X&&a.Y==b.Y&&line.Origin.X==a.X&&line.Origin.Y==a.Y&&
                    Math.Min(a.Z,b.Z)==low&&Math.Max(a.Z,b.Z)==high,"CYL_LINE");
            }
            else throw new ArgumentException("CYL_BOUNDARY");
        }
        Require(samples.Count==4&&samples.Values.Select(s=>s.Segments).Distinct().Count()==1,"CYL_SAMPLING");
        int half=samples.Values.First().Segments,n=2*half;
        var positions=new List<MeshPoint>();var normals=new List<MeshPoint>();
        var ix=new List<int>();var associations=new List<int>();
        MeshPoint[] Directed(Face face,EdgeUse use)=>samples[use.Edge].ForUse(use,face.OuterLoopUse.Direction);
        EdgeUse[] Ordered(Face face)=>face.OuterLoopUse.Direction==LoopUseDirection.Forward
            ?face.OuterLoopUse.Loop.EdgeUses.ToArray():face.OuterLoopUse.Loop.EdgeUses.Reverse().ToArray();
        MeshPoint Radial(MeshPoint p)
        {
            double x=p.X-cx,y=p.Y-cy,length=Math.Sqrt(x*x+y*y);
            Require(Math.Abs(length-r)<=Epsilon,"CYL_RADIUS");
            return new(x/length,y/length,0);
        }
        int Add(MeshPoint p,MeshPoint normal)
        {
            positions.Add(p);normals.Add(normal);return positions.Count-1;
        }
        void Triangle(int a,int b,int cc,int ordinal)
        {
            token.ThrowIfCancellationRequested();
            var cross=Cross(Sub(positions[b],positions[a]),Sub(positions[cc],positions[a]));
            Require(Dot(cross,normals[a])>0&&Dot(cross,normals[b])>0&&Dot(cross,normals[cc])>0,"CYL_WINDING");
            ix.AddRange([a,b,cc]);associations.Add(ordinal);
        }
        for(int ordinal=0;ordinal<faces.Length;ordinal++)
        {
            token.ThrowIfCancellationRequested();
            var face=faces[ordinal];
            if(face.Surface is Plane3D plane)
            {
                var arcs=Ordered(face).Select(u=>Directed(face,u)).ToArray();
                Require(arcs[0][^1]==arcs[1][0]&&arcs[1][^1]==arcs[0][0],"CYL_RING");
                var ring=arcs.SelectMany(a=>a.Take(a.Length-1)).ToArray();
                double sign=plane.Origin.Z==low?-1:1;
                Require(ring.Length==n&&ring.Distinct().Count()==n,"CYL_RING");
                double sweep=0;
                for(int i=0;i<n;i++)
                {
                    var a=Radial(ring[i]);var b=Radial(ring[(i+1)%n]);
                    double turn=Math.Atan2(sign*Cross(a,b).Z,Dot(a,b));
                    Require(turn>0&&turn<Math.PI,"CYL_RING");
                    sweep+=turn;
                }
                Require(Math.Abs(sweep-2*Math.PI)<=Epsilon,"CYL_RING");
                var normal=new MeshPoint(0,0,sign);
                int center=Add(new(cx,cy,plane.Origin.Z),normal);
                int start=positions.Count;
                foreach(var point in ring)Add(point,normal);
                for(int i=0;i<n;i++)Triangle(center,start+i,start+(i+1)%n,ordinal);
            }
            else
            {
                var uses=Ordered(face);
                var arcs=uses.Where(u=>u.Edge.Curve is Circle3D).ToArray();
                Require(arcs.Count(u=>((Circle3D)u.Edge.Curve).Center.Z==low)==1,"CYL_BOUNDARY");
                var bottom=Directed(face,arcs.Single(u=>((Circle3D)u.Edge.Curve).Center.Z==low));
                var top=Directed(face,arcs.Single(u=>((Circle3D)u.Edge.Curve).Center.Z==high)).Reverse().ToArray();
                Require(bottom.Length==half+1&&top.Length==bottom.Length,"CYL_SAMPLING");
                var lines=uses.Where(u=>u.Edge.Curve is Line3D).Select(u=>u.Edge).ToArray();
                bool Joins(Edge e,MeshPoint a,MeshPoint b)
                {
                    var x=Point(e.StartVertex.Position);var y=Point(e.EndVertex.Position);
                    return(x==a&&y==b)||(x==b&&y==a);
                }
                Require(lines.Count(e=>Joins(e,bottom[0],top[0]))==1&&
                    lines.Count(e=>Joins(e,bottom[^1],top[^1]))==1,"CYL_LINE");
                int start=positions.Count;
                for(int i=0;i<bottom.Length;i++)
                {
                    // Exact sample correspondence; reject twist/near matches.
                    Require(bottom[i].X==top[i].X&&bottom[i].Y==top[i].Y&&
                        bottom[i].Z==low&&top[i].Z==high,"CYL_RING_ALIGNMENT");
                    Add(bottom[i],Radial(bottom[i]));Add(top[i],Radial(top[i]));
                }
                for(int i=0;i<half;i++)
                {
                    int a=start+2*i,b=a+2;
                    Triangle(a,b,b+1,ordinal);Triangle(a,b+1,a+1,ordinal);
                }
            }
        }

        // Check actual triangle edges, not only canonical shell flags. Positions
        // remain face-local for normal discontinuities; equality is exact.
        var directed=new Dictionary<(MeshPoint,MeshPoint),int>();
        double area=0,volume=0;
        var anchor=positions[0];
        void Use(MeshPoint a,MeshPoint b)=>directed[(a,b)]=directed.GetValueOrDefault((a,b))+1;
        for(int i=0;i<ix.Count;i+=3)
        {
            token.ThrowIfCancellationRequested();
            var a=positions[ix[i]];var b=positions[ix[i+1]];var cc=positions[ix[i+2]];
            var cross=Cross(Sub(b,a),Sub(cc,a));
            area+=Math.Sqrt(Dot(cross,cross))/2;
            volume+=Dot(Sub(a,anchor),Cross(Sub(b,anchor),Sub(cc,anchor)))/6;
            Use(a,b);Use(b,cc);Use(cc,a);
        }
        Require(directed.All(e=>e.Value==1&&directed.GetValueOrDefault((e.Key.Item2,e.Key.Item1))==1)&&
            positions.Distinct().Count()-directed.Count/2+ix.Count/3==2,"CYL_MESH_CLOSURE");
        double polygonArea=n*r*r*Math.Sin(2*Math.PI/n)/2;
        double expectedArea=2*polygonArea+n*2*r*Math.Sin(Math.PI/n)*(high-low);
        double expectedVolume=polygonArea*(high-low);
        static bool Agrees(double a,double b)=>double.IsFinite(a)&&Math.Abs(a-b)<=Math.Max(1e-6,Math.Abs(b)*1e-8);
        Require(volume>0&&Agrees(area,expectedArea)&&Agrees(volume,expectedVolume),"CYL_MEASURE");
        token.ThrowIfCancellationRequested();
        return new SolidMeshResult(new MeshSnapshot(revision,MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp,positions.ToArray(),ix.ToArray(),normals.ToArray(),associations.ToArray()),
            Array.AsReadOnly(faces.Select(f=>f.Id).ToArray()));
    }

    private static bool Axial(Vector3D v)=>v.X==0&&v.Y==0&&Math.Abs(v.Z)==1;
    private static void Require(bool ok,string code){if(!ok)throw new ArgumentException(code);}
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
