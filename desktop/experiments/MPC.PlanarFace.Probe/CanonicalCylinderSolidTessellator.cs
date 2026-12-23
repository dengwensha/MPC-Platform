using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Exact narrow right-cylinder experiment: two semicylinder faces, two
// circular caps, two axial line edges, Z-aligned legacy path; explicit oriented prototype path, no holes. All four arc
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

    // Explicit opt-in for the independently qualified off-axis prototype.
    // The opt-in operation-2 Worker selects this path only through the embedded reviewed registry.
    // The normal in-process Viewer and legacy API do not select it.
    internal static (SolidMeshResult Result,CircularSectionTolerance Tolerance) CreateOrientedParametric(
        Solid solid,Guid revision,ParametricGeometryTolerance profile,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var result=CreateCore(solid,revision,token,profile,out var tolerance,oriented:true);
        return (result,tolerance!);
    }

    private static SolidMeshResult CreateCore(Solid solid,Guid revision,CancellationToken token,
        ParametricGeometryTolerance? profile,out CircularSectionTolerance? tolerance,bool oriented=false)
    {
        tolerance=null;
        token.ThrowIfCancellationRequested();
        Require(solid.InnerShells.Count==0&&solid.OuterShell.IsClosed&&solid.OuterShell.Count==4,"CYL_SCOPE");
        var faces=solid.OuterShell.Faces.ToArray();
        Require(faces.Select(f=>f.Id).Distinct().Count()==4&&faces.All(f=>f.InnerLoopUses.Count==0),"CYL_SCOPE");
        var sides=faces.Where(f=>f.Surface is Cylinder3D).ToArray();
        var capFaces=faces.Where(f=>f.Surface is Plane3D).ToArray();
        Require(sides.Length==2&&capFaces.Length==2,"CYL_SURFACE");
        var cylinder=(Cylinder3D)sides[0].Surface;
        var frame=oriented?CylinderFrame.Create(cylinder):null;
        MeshPoint Local(MeshPoint p)=>frame is null?p:frame.Local(p);
        MeshPoint LocalVector(MeshPoint p)=>frame is null?p:frame.LocalVector(p);
        MeshPoint World(MeshPoint p)=>frame is null?p:frame.World(p);
        MeshPoint WorldVector(MeshPoint p)=>frame is null?p:frame.WorldVector(p);
        bool Same(double a,double b)=>oriented?Math.Abs(a-b)<=Epsilon:a==b;
        bool IsAxial(Vector3D v)
        {
            if(!oriented)return Axial(v);
            var q=LocalVector(new(v.X,v.Y,v.Z));
            return Math.Abs(q.X)<=Epsilon&&Math.Abs(q.Y)<=Epsilon&&Same(Math.Abs(q.Z),1);
        }
        double Height(Plane3D p)=>Local(Point(p.Origin)).Z;
        double CircleHeight(Circle3D c)=>Local(Point(c.Center)).Z;
        var caps=capFaces.OrderBy(f=>Height((Plane3D)f.Surface)).ToArray();
        var axisOrigin=Local(Point(cylinder.AxisOrigin));
        double cx=axisOrigin.X,cy=axisOrigin.Y,r=cylinder.Radius;
        tolerance=profile?.PlanCircularSection(r);
        double low=Height((Plane3D)caps[0].Surface),high=Height((Plane3D)caps[1].Surface);
        Require(high-low>Epsilon,"CYL_HEIGHT");
        foreach(var side in sides)
        {
            var s=(Cylinder3D)side.Surface;
            var p=Local(Point(s.AxisOrigin));
            Require(IsAxial(s.AxisDirection)&&Same(p.X,cx)&&Same(p.Y,cy)&&s.Radius==r&&
                side.Orientation==FaceOrientation.Forward,"CYL_AXIS");
        }
        for(int i=0;i<2;i++)
        {
            var cap=caps[i];var plane=(Plane3D)cap.Surface;
            double sign=cap.Orientation==FaceOrientation.Forward?1:-1;
            var normal=LocalVector(new(plane.Normal.X,plane.Normal.Y,plane.Normal.Z));
            var center=Local(Point(plane.Origin));
            Require(Enum.IsDefined(cap.Orientation)&&IsAxial(plane.Normal)&&Same(sign*normal.Z,(i==0?-1:1))&&
                (!oriented||(Same(center.X,cx)&&Same(center.Y,cy))),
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
            var a=Local(Point(edge.StartVertex.Position));var b=Local(Point(edge.EndVertex.Position));
            if(edge.Curve is Circle3D circle)
            {
                var center=Local(Point(circle.Center));
                Require(uses.Count(u=>u.Face.Surface is Plane3D)==1&&IsAxial(circle.Normal)&&circle.Radius==r&&
                    Same(center.X,cx)&&Same(center.Y,cy)&&Same(a.Z,center.Z)&&Same(b.Z,a.Z)&&
                    (Same(a.Z,low)||Same(a.Z,high)),"CYL_CIRCLE");
                var cap=uses.Single(u=>u.Face.Surface is Plane3D).Face;
                Require(Same(Height((Plane3D)cap.Surface),a.Z),"CYL_CIRCLE");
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
                var p=Local(Point(line.Origin));
                Require(uses.All(u=>u.Face.Surface is Cylinder3D)&&IsAxial(line.Direction)&&
                    Same(a.X,b.X)&&Same(a.Y,b.Y)&&Same(p.X,a.X)&&Same(p.Y,a.Y)&&
                    Same(Math.Min(a.Z,b.Z),low)&&Same(Math.Max(a.Z,b.Z),high),"CYL_LINE");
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
            var q=Local(p);
            double x=q.X-cx,y=q.Y-cy,length=Math.Sqrt(x*x+y*y);
            Require(Math.Abs(length-r)<=Epsilon,"CYL_RADIUS");
            return WorldVector(new(x/length,y/length,0));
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
                double sign=Same(Height(plane),low)?-1:1;
                Require(ring.Length==n&&ring.Distinct().Count()==n,"CYL_RING");
                double sweep=0;
                for(int i=0;i<n;i++)
                {
                    var a=LocalVector(Radial(ring[i]));var b=LocalVector(Radial(ring[(i+1)%n]));
                    double turn=Math.Atan2(sign*Cross(a,b).Z,Dot(a,b));
                    Require(turn>0&&turn<Math.PI,"CYL_RING");
                    sweep+=turn;
                }
                Require(Math.Abs(sweep-2*Math.PI)<=Epsilon,"CYL_RING");
                var normal=WorldVector(new(0,0,sign));
                int center=Add(World(new(cx,cy,Height(plane))),normal);
                int start=positions.Count;
                foreach(var point in ring)Add(point,normal);
                for(int i=0;i<n;i++)Triangle(center,start+i,start+(i+1)%n,ordinal);
            }
            else
            {
                var uses=Ordered(face);
                var arcs=uses.Where(u=>u.Edge.Curve is Circle3D).ToArray();
                Require(arcs.Count(u=>Same(CircleHeight((Circle3D)u.Edge.Curve),low))==1,"CYL_BOUNDARY");
                var bottom=Directed(face,arcs.Single(u=>Same(CircleHeight((Circle3D)u.Edge.Curve),low)));
                var top=Directed(face,arcs.Single(u=>Same(CircleHeight((Circle3D)u.Edge.Curve),high))).Reverse().ToArray();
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
                    // Legacy exact correspondence; oriented path allows only the
                    // arithmetic comparison reserve in the local chart. No welding or snapping.
                    var a=Local(bottom[i]);var b=Local(top[i]);
                    Require(Same(a.X,b.X)&&Same(a.Y,b.Y)&&Same(a.Z,low)&&Same(b.Z,high),"CYL_RING_ALIGNMENT");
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

    private sealed record CylinderFrame(MeshPoint Origin,MeshPoint U,MeshPoint V,MeshPoint N)
    {
        internal static CylinderFrame Create(Cylinder3D c)
        {
            var origin=Point(c.AxisOrigin);
            var n=Normalize(new(c.AxisDirection.X,c.AxisDirection.Y,c.AxisDirection.Z));
            double x=Math.Abs(n.X),y=Math.Abs(n.Y),z=Math.Abs(n.Z);
            MeshPoint seed=x<=y&&x<=z?new(1,0,0):y<=z?new(0,1,0):new(0,0,1);
            var u=Normalize(Cross(n,seed));
            var v=Normalize(Cross(n,u));
            return new(origin,u,v,n);
        }
        internal MeshPoint Local(MeshPoint p)=>LocalVector(Sub(p,Origin));
        internal MeshPoint LocalVector(MeshPoint p)=>new(Dot(p,U),Dot(p,V),Dot(p,N));
        internal MeshPoint WorldVector(MeshPoint p)=>new(
            p.X*U.X+p.Y*V.X+p.Z*N.X,p.X*U.Y+p.Y*V.Y+p.Z*N.Y,p.X*U.Z+p.Y*V.Z+p.Z*N.Z);
        internal MeshPoint World(MeshPoint p)
        {
            var q=WorldVector(p);return new(q.X+Origin.X,q.Y+Origin.Y,q.Z+Origin.Z);
        }
        private static MeshPoint Normalize(MeshPoint p)
        {
            double length=Math.Sqrt(Dot(p,p));Require(double.IsFinite(length)&&length>0,"CYL_AXIS");
            return new(p.X/length,p.Y/length,p.Z/length);
        }
    }

    private static bool Axial(Vector3D v)=>v.X==0&&v.Y==0&&Math.Abs(v.Z)==1;
    private static void Require(bool ok,string code){if(!ok)throw new ArgumentException(code);}
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
