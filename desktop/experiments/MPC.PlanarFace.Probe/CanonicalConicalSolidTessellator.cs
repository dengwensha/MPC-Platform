using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Headless bounded positive-nappe quarter-frustum only. No admission,
// provenance, manufacturing verdict, repair, or implicit angle tolerance.
internal static class CanonicalConicalSolidTessellator
{
    private const double Eps=1e-8;
    private const int MaxSegments=512;
    private static void Require(bool ok,string code){if(!ok)throw new ArgumentException(code);}
    private static MeshPoint P(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint V(Vector3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Add(MeshPoint a,MeshPoint b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a,double s)=>new(a.X*s,a.Y*s,a.Z*s);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Norm(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static bool Near(MeshPoint a,MeshPoint b)=>Norm(Sub(a,b))<=Eps;
    private static bool Bounded(MeshPoint p)=>Math.Abs(p.X)<=1e6&&Math.Abs(p.Y)<=1e6&&Math.Abs(p.Z)<=1e6;
    private static MeshPoint Unit(MeshPoint p)
    {double l=Norm(p);Require(double.IsFinite(l)&&l>Eps,"CONE_FRAME");return Scale(p,1/l);}

    internal static SolidMeshResult Create(Solid solid,Guid revision,ParametricMeshProfile profile,CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(profile);
        token.ThrowIfCancellationRequested();
        Require(solid.InnerShells.Count==0&&solid.OuterShell.IsClosed&&solid.OuterShell.Count==5,"CONE_SCOPE");
        var faces=solid.OuterShell.Faces.ToArray();
        Require(faces.Select(f=>f.Id).Distinct().Count()==5&&faces.All(f=>f.Orientation==FaceOrientation.Forward&&
            f.InnerLoopUses.Count==0&&f.OuterLoopUse.Direction==LoopUseDirection.Forward),"CONE_SCOPE");
        var coneFaces=faces.Where(f=>f.Surface is Cone3D).ToArray();
        Require(coneFaces.Length==1&&faces.Count(f=>f.Surface is Plane3D)==4,"CONE_SURFACE");
        var cone=(Cone3D)coneFaces[0].Surface;
        MeshPoint apex=P(cone.Apex),n=Unit(V(cone.AxisDirection));
        double alpha=cone.SemiAngle,sin=Math.Sin(alpha),cos=Math.Cos(alpha);
        Require(Bounded(apex)&&alpha>0&&alpha<Math.PI/2&&sin>Eps&&cos>Eps,"CONE_FRAME");
        var incidence=new Dictionary<Edge,List<EdgeUse>>(ReferenceEqualityComparer.Instance);
        var vertexSet=new HashSet<Vertex>(ReferenceEqualityComparer.Instance);
        foreach(var face in faces)
        {
            token.ThrowIfCancellationRequested();
            foreach(var use in face.OuterLoopUse.Loop.EdgeUses)
            {
                if(!incidence.TryGetValue(use.Edge,out var list))incidence.Add(use.Edge,list=[]);
                list.Add(use);vertexSet.Add(use.StartVertex);vertexSet.Add(use.EndVertex);
            }
        }
        Require(incidence.Count==9&&vertexSet.Count==6&&vertexSet.All(v=>Bounded(P(v.Position)))&&
            incidence.Values.All(x=>x.Count==2&&x[0].Direction!=x[1].Direction),"CONE_TOPOLOGY");
        var arcs=incidence.Keys.Where(e=>e.Curve is Circle3D).OrderBy(e=>Dot(Sub(P(((Circle3D)e.Curve).Center),apex),n)).ToArray();
        Require(arcs.Length==2&&incidence.Keys.Count(e=>e.Curve is Line3D)==7,"CONE_EDGE");
        var low=(Circle3D)arcs[0].Curve;var high=(Circle3D)arcs[1].Curve;
        MeshPoint c0=P(low.Center),c1=P(high.Center);
        double h0=Dot(Sub(c0,apex),n),h1=Dot(Sub(c1,apex),n),r0=low.Radius,r1=high.Radius;
        Require(h0>Eps&&h1>h0+Eps&&r0>Eps&&r1>r0&&r1<=1e6&&
            Near(c0,Add(apex,Scale(n,h0)))&&Near(c1,Add(apex,Scale(n,h1)))&&
            Math.Abs(r0-h0*Math.Tan(alpha))<=Eps&&Math.Abs(r1-h1*Math.Tan(alpha))<=Eps&&
            Near(V(low.Normal),n)&&Near(V(high.Normal),n),"CONE_RING");
        // Circle edge orientation fixes the seam and the positive quarter sweep.
        var u=Unit(Sub(P(arcs[0].StartVertex.Position),c0));var v=Unit(Cross(n,u));
        Require(Math.Abs(Dot(u,n))<=Eps,"CONE_FRAME");
        MeshPoint[] corners={c0,Add(c0,Scale(u,r0)),Add(c0,Scale(v,r0)),
            c1,Add(c1,Scale(u,r1)),Add(c1,Scale(v,r1))};
        Vertex[] canonical=new Vertex[6];
        for(int i=0;i<6;i++)
        {
            var hits=vertexSet.Where(x=>Near(P(x.Position),corners[i])).ToArray();
            Require(hits.Length==1,"CONE_VERTEX");canonical[i]=hits[0];
            corners[i]=P(hits[0].Position);
        }
        Require(canonical.Distinct(ReferenceEqualityComparer.Instance).Count()==6,"CONE_VERTEX");
        int Index(Vertex x)=>Array.FindIndex(canonical,y=>ReferenceEquals(x,y));
        (int,int) Key(int a,int b)=>(Math.Min(a,b),Math.Max(a,b));
        var expectedEdges=new HashSet<(int,int)>{(0,1),(1,2),(0,2),(0,3),(3,4),(4,5),(3,5),(1,4),(2,5)};
        foreach(var edge in incidence.Keys)
        {
            int a=Index(edge.StartVertex),b=Index(edge.EndVertex);
            Require(expectedEdges.Remove(Key(a,b)),"CONE_EDGE");
            if(edge.Curve is Circle3D)
                Require((ReferenceEquals(edge,arcs[0])&&a==1&&b==2)||(ReferenceEquals(edge,arcs[1])&&a==4&&b==5),"CONE_ARC");
            else
            {
                Require(edge.Curve is Line3D&&Key(a,b)!=(1,2)&&Key(a,b)!=(4,5),"CONE_LINE");
                var line=(Line3D)edge.Curve;var direction=Unit(Sub(corners[b],corners[a]));
                Require(Norm(Cross(direction,V(line.Direction)))<=Eps&&
                    Norm(Cross(Sub(corners[a],P(line.Origin)),direction))<=Eps,"CONE_LINE");
            }
        }
        Require(expectedEdges.Count==0,"CONE_EDGE");
        int[][] cycles={new[]{1,2,5,4},new[]{0,2,1},new[]{3,4,5},new[]{0,1,4,3},new[]{0,3,5,2}};
        MeshPoint[] planeNormals={default,Scale(n,-1),n,Scale(v,-1),Scale(u,-1)};
        Face[] roles=new Face[5];
        for(int role=0;role<5;role++)
        {
            var cycle=cycles[role];
            bool Matches(Face f)
            {
                var uses=f.OuterLoopUse.Loop.EdgeUses.ToArray();
                return uses.Length==cycle.Length&&Enumerable.Range(0,cycle.Length).Any(shift=>
                    Enumerable.Range(0,cycle.Length).All(i=>Index(uses[(i+shift)%cycle.Length].StartVertex)==cycle[i]&&
                        Index(uses[(i+shift)%cycle.Length].EndVertex)==cycle[(i+1)%cycle.Length]));
            }
            var found=faces.Where(Matches).ToArray();Require(found.Length==1,"CONE_TRIM");roles[role]=found[0];
            if(role==0)Require(ReferenceEquals(roles[role],coneFaces[0]),"CONE_FACE");
            else
            {
                Require(roles[role].Surface is Plane3D,"CONE_FACE");
                var plane=(Plane3D)roles[role].Surface;
                Require(Near(V(plane.Normal),planeNormals[role])&&
                    Math.Abs(Dot(Sub(P(plane.Origin),corners[cycle[0]]),planeNormals[role]))<=Eps,"CONE_PLANE");
            }
        }
        Require(roles.Distinct(ReferenceEqualityComparer.Instance).Count()==5,"CONE_FACE");

        // Largest section controls chord sampling; retain half-budget reserve.
        // An explicit angle may refine sampling; absent means no angular budget.
        // Minimum machinable radius is not substituted for a section radius.
        double chord=profile.MaximumChordDeviationMillimetres;
        Require(chord>Eps&&chord<r0,"CONE_CHORD");
        int segments=1;
        bool Fits(int count)
        {
            double delta=Math.PI/(2*count),s=Math.Sin(delta/4);
            return 2*r1*s*s+Eps<=chord/2&&
                (profile.MaximumFacetNormalDeviationRadians is not double angle||delta<=angle/2);
        }
        while(segments<=MaxSegments&&!Fits(segments)){token.ThrowIfCancellationRequested();segments++;}
        Require(segments<=MaxSegments,"CONE_SEGMENT_LIMIT");

        var bottom=new MeshPoint[segments+1];var top=new MeshPoint[segments+1];var normal=new MeshPoint[segments+1];
        for(int i=0;i<=segments;i++)
        {
            token.ThrowIfCancellationRequested();
            double phi=Math.PI*i/(2*segments);
            MeshPoint radial=i==0?u:i==segments?v:Add(Scale(u,Math.Cos(phi)),Scale(v,Math.Sin(phi)));
            bottom[i]=i==0?corners[1]:i==segments?corners[2]:Add(c0,Scale(radial,r0));
            top[i]=i==0?corners[4]:i==segments?corners[5]:Add(c1,Scale(radial,r1));
            normal[i]=Sub(Scale(radial,cos),Scale(n,sin));
        }
        // Face-local normal vertices; the same ring coordinates are shared exactly.
        var positions=new List<MeshPoint>();var normals=new List<MeshPoint>();var ix=new List<int>();var associations=new List<int>();
        int Put(MeshPoint p,MeshPoint normalValue){positions.Add(p);normals.Add(normalValue);return positions.Count-1;}
        void Tri(int role,int a,int b,int c)
        {
            token.ThrowIfCancellationRequested();
            var cross=Cross(Sub(positions[b],positions[a]),Sub(positions[c],positions[a]));
            Require(Dot(cross,normals[a])>0&&Dot(cross,normals[b])>0&&Dot(cross,normals[c])>0,"CONE_WINDING");
            ix.AddRange([a,b,c]);associations.Add(role);
        }
        for(int i=0;i<=segments;i++){Put(bottom[i],normal[i]);Put(top[i],normal[i]);}
        for(int i=0;i<segments;i++){int a=2*i,b=a+2;Tri(0,a,b,b+1);Tri(0,a,b+1,a+1);}
        for(int role=1;role<=2;role++)
        {
            int center=Put(role==1?corners[0]:corners[3],planeNormals[role]);int start=positions.Count;
            foreach(var p in role==1?bottom:top)Put(p,planeNormals[role]);
            for(int i=0;i<segments;i++)
                if(role==1)Tri(role,center,start+i+1,start+i);else Tri(role,center,start+i,start+i+1);
        }
        for(int role=3;role<=4;role++)
        {
            int start=positions.Count;
            foreach(int corner in cycles[role])Put(corners[corner],planeNormals[role]);
            Tri(role,start,start+1,start+2);Tri(role,start,start+2,start+3);
        }
        var directed=new Dictionary<(MeshPoint,MeshPoint),int>();
        void UseDirected(MeshPoint a,MeshPoint b)=>directed[(a,b)]=directed.GetValueOrDefault((a,b))+1;
        for(int i=0;i<ix.Count;i+=3)
        {
            var a=positions[ix[i]];var b=positions[ix[i+1]];var c=positions[ix[i+2]];
            UseDirected(a,b);UseDirected(b,c);UseDirected(c,a);
        }
        Require(directed.All(x=>x.Value==1&&directed.GetValueOrDefault((x.Key.Item2,x.Key.Item1))==1)&&
            positions.Distinct().Count()-directed.Count/2+ix.Count/3==2,"CONE_MESH_CLOSURE");
        token.ThrowIfCancellationRequested();
        return new SolidMeshResult(new MeshSnapshot(revision,MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp,positions.ToArray(),ix.ToArray(),normals.ToArray(),associations.ToArray()),
            Array.AsReadOnly(roles.Select(f=>f.Id).ToArray()));
    }
}
