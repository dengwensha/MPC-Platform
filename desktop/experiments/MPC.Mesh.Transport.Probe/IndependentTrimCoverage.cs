using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;

// Parent-side, fixture-bounded trim/coverage check. No tessellator calls,
// sampling density assumptions, mesh repair or manufacturing admission.
internal static class IndependentTrimCoverage
{
    private const double Eps=1e-8; // coordinate comparison, not machining tolerance
    private const double AreaRelativeEps=1e-9; // accumulation reserve, not a profile angle
    private enum Kind { Sphere,Side,Cap }
    private sealed record Trim(Kind Family,MeshPoint Center,double Radius,double Low,double High,
        MeshPoint U,MeshPoint V,int Sign)
    {
        public double ExpectedArea=>Family switch
        {
            Kind.Sphere=>2*Math.PI*Radius*Radius,
            Kind.Side=>Math.PI*Radius*(High-Low),
            _=>Math.PI*Radius*Radius
        };
        public MeshPoint Local(MeshPoint p)=>Sub(p,Center);
        public double Theta(MeshPoint p)
        {
            var q=Local(p);
            return Math.Atan2(Math.Max(0,Dot(q,V)),Dot(q,U));
        }
        public void Vertex(MeshPoint p)
        {
            var q=Local(p);double rr=Math.Sqrt(q.X*q.X+q.Y*q.Y);
            bool valid=Family switch
            {
                Kind.Sphere=>Math.Abs(Length(q)-Radius)<=Eps&&Sign*Dot(q,U)>=-Eps,
                Kind.Side=>Math.Abs(rr-Radius)<=Eps&&Dot(q,V)>=-Eps&&p.Z>=Low-Eps&&p.Z<=High+Eps,
                _=>rr<=Radius+Eps&&Math.Abs(q.Z)<=Eps
            };
            Check(valid,"V2_TRIM_VERTEX");
        }
        public double Area(MeshPoint a,MeshPoint b,MeshPoint c)
        {
            double result;
            if(Family==Kind.Sphere)
            {
                var x=Unit(Local(a));var y=Unit(Local(b));var z=Unit(Local(c));
                result=2*Math.Atan2(Dot(x,Cross(y,z)),1+Dot(x,y)+Dot(y,z)+Dot(z,x))*Radius*Radius;
            }
            else if(Family==Kind.Side)
            {
                double ta=Theta(a),tb=Theta(b),tc=Theta(c);
                result=Sign*Radius*((tb-ta)*(c.Z-a.Z)-(tc-ta)*(b.Z-a.Z))/2;
            }
            else result=Sign*Cross(Sub(b,a),Sub(c,a)).Z/2;
            Check(double.IsFinite(result)&&result>0,"V2_TRIM_ORIENTATION");
            return result;
        }
        // A cross-face welded edge must belong to the analytic trim boundary.
        public void Boundary(MeshPoint a,MeshPoint b,double chord)
        {
            var x=Local(a);var y=Local(b);
            bool circle=false;
            if(Family==Kind.Sphere)
            {
                Check(Math.Abs(Dot(x,U))<=Eps&&Math.Abs(Dot(y,U))<=Eps,"V2_TRIM_BOUNDARY");circle=true;
            }
            else if(Family==Kind.Cap)
            {
                Check(Math.Abs(Length(x)-Radius)<=Eps&&Math.Abs(Length(y)-Radius)<=Eps,"V2_TRIM_BOUNDARY");circle=true;
            }
            else
            {
                bool bottom=Math.Abs(a.Z-Low)<=Eps&&Math.Abs(b.Z-Low)<=Eps;
                bool top=Math.Abs(a.Z-High)<=Eps&&Math.Abs(b.Z-High)<=Eps;
                bool seam=Math.Abs(Dot(x,V))<=Eps&&Math.Abs(Dot(y,V))<=Eps&&Dot(x,U)*Dot(y,U)>0;
                Check(bottom||top||seam,"V2_TRIM_BOUNDARY");circle=bottom||top;
            }
            if(circle)
            {
                // Both endpoints are on the same circle. The chord midpoint
                // is the minimum radial distance along the segment.
                if(Family==Kind.Sphere)
                {
                    // Project to the independently known equator plane. Using
                    // the axis projection avoids a world-Z chart assumption.
                    x=Sub(x,Scale(U,Dot(x,U)));y=Sub(y,Scale(U,Dot(y,U)));
                    Check(Radius-Length(Scale(Add(x,y),0.5))<=chord+Eps&&Dot(x,y)>-Radius*Radius+Eps,
                        "V2_TRIM_BOUNDARY_CHORD");
                }
                else
                {
                    double mx=(x.X+y.X)/2,my=(x.Y+y.Y)/2;
                    Check(Radius-Math.Sqrt(mx*mx+my*my)<=chord+Eps&&x.X*y.X+x.Y*y.Y> -Radius*Radius+Eps,
                        "V2_TRIM_BOUNDARY_CHORD");
                }
            }
        }
    }

    private static Trim[] ReferenceTrims(StepCanonicalGeometryPreview reference,IReadOnlyList<StepMeshFaceLink> links)
    {
        bool sphere=reference.Fingerprint==StepMeshPreviewService.ReviewedSphereSourceFingerprint;
        Check(sphere||reference.Fingerprint==StepMeshPreviewService.ReviewedCylinderSourceFingerprint,"V2_TRIM_SCOPE");
        var result=new Trim[links.Count];
        if(sphere)
        {
            Check(links.Count==2,"V2_TRIM_SCOPE");
            MeshPoint? center=null,axis=null;double radius=0;
            foreach(var link in links)
            {
                var face=reference.SourceFaces[link.SourceFaceId];
                if(face.Surface is not Sphere3D surface)throw new InvalidDataException("V2_TRIM_SCOPE");
                Check(face.Orientation==FaceOrientation.Forward&&face.InnerLoopUses.Count==0,"V2_TRIM_SCOPE");
                if(center is null){center=Point(surface.Center);radius=surface.Radius;}
                Check(center.Value==Point(surface.Center)&&radius==surface.Radius,"V2_TRIM_SCOPE");
                var loop=face.OuterLoopUse;
                Check(loop.Loop.EdgeUses.Count==2,"V2_TRIM_SCOPE");
                int pole=0;
                foreach(var use in loop.Loop.EdgeUses)
                {
                    if(use.Edge.Curve is not Circle3D c)throw new InvalidDataException("V2_TRIM_SCOPE");
                    var normal=new MeshPoint(c.Normal.X,c.Normal.Y,c.Normal.Z);
                    Check(Point(c.Center)==Point(surface.Center)&&c.Radius==surface.Radius&&
                        Math.Abs(Length(normal)-1)<=Eps,"V2_TRIM_SCOPE");
                    axis??=Direction(normal);
                    var n=axis.Value;
                    Check(Length(Cross(normal,n))<=Eps,"V2_TRIM_SCOPE");
                    int sign=Math.Sign(Dot(normal,n))*(use.Direction==EdgeUseDirection.Forward?1:-1)*
                        (loop.Direction==LoopUseDirection.Forward?1:-1);
                    Check(pole==0||pole==sign,"V2_TRIM_SCOPE");pole=sign;
                }
                var equator=axis??throw new InvalidDataException("V2_TRIM_SCOPE");
                result[link.Ordinal]=new(Kind.Sphere,Point(surface.Center),surface.Radius,0,0,equator,default,pole);
            }
            Check(result[0].Sign+result[1].Sign==0,"V2_TRIM_SCOPE");
        }
        else
        {
            var cylinders=reference.SourceFaces.Values.Select(f=>f.Surface).OfType<Cylinder3D>().ToArray();
            var planes=reference.SourceFaces.Values.Select(f=>f.Surface).OfType<Plane3D>().OrderBy(p=>p.Origin.Z).ToArray();
            Check(links.Count==4&&cylinders.Length==2&&planes.Length==2,"V2_TRIM_SCOPE");
            double low=planes[0].Origin.Z,high=planes[1].Origin.Z,r=cylinders[0].Radius;
            double cx=cylinders[0].AxisOrigin.X,cy=cylinders[0].AxisOrigin.Y;
            Check(high>low&&r>0,"V2_TRIM_SCOPE");
            foreach(var link in links)
            {
                var face=reference.SourceFaces[link.SourceFaceId];
                Check(face.InnerLoopUses.Count==0,"V2_TRIM_SCOPE");
                if(face.Surface is Cylinder3D c)
                {
                    Check(c.Radius==r&&c.AxisOrigin.X==cx&&c.AxisOrigin.Y==cy&&
                        c.AxisDirection.X==0&&c.AxisDirection.Y==0&&Math.Abs(c.AxisDirection.Z)==1&&
                        face.Orientation==FaceOrientation.Forward,"V2_TRIM_SCOPE");
                    var bottom=face.OuterLoopUse.Loop.EdgeUses.Where(e=>e.Edge.Curve is Circle3D circle&&circle.Center.Z==low).ToArray();
                    Check(bottom.Length==1,"V2_TRIM_SCOPE");
                    var edge=bottom[0].Edge;var arc=(Circle3D)edge.Curve;
                    Check(arc.Center.X==cx&&arc.Center.Y==cy&&arc.Radius==r&&
                        arc.Normal.X==0&&arc.Normal.Y==0&&Math.Abs(arc.Normal.Z)==1,"V2_TRIM_SCOPE");
                    var center=new MeshPoint(cx,cy,low);
                    var u=Unit(Sub(Point(edge.StartVertex.Position),center));
                    var end=Unit(Sub(Point(edge.EndVertex.Position),center));
                    Check(Math.Abs(u.Z)<=Eps&&Length(Add(u,end))<=Eps,"V2_TRIM_SCOPE");
                    int sign=Math.Sign(arc.Normal.Z);
                    var v=Cross(new MeshPoint(0,0,sign),u);
                    result[link.Ordinal]=new(Kind.Side,center,r,low,high,u,v,sign);
                }
                else if(face.Surface is Plane3D plane)
                {
                    int sign=plane.Origin.Z==low?-1:1;
                    Check(plane.Origin.Z==low||plane.Origin.Z==high,"V2_TRIM_SCOPE");
                    Check(plane.Normal.X==0&&plane.Normal.Y==0&&
                        plane.Normal.Z*(face.Orientation==FaceOrientation.Forward?1:-1)==sign,"V2_TRIM_SCOPE");
                    result[link.Ordinal]=new(Kind.Cap,new(cx,cy,plane.Origin.Z),r,low,high,default,default,sign);
                }
                else throw new InvalidDataException("V2_TRIM_SCOPE");
            }
            var sides=result.Where(t=>t.Family==Kind.Side).ToArray();
            Check(Length(Add(sides[0].V,sides[1].V))<=Eps,"V2_TRIM_SCOPE");
        }
        return result;
    }

    // Weld only for audit, by exact coordinate equality. No mutation of payload.
    // Every edge must occur exactly twice with opposing winding, globally.
    // Each face must have one oriented boundary cycle and disk Euler count.
    private readonly record struct Incidence(int From,int To,int Face,int OtherFace);
    public static void Verify(MeshSnapshot mesh,StepCanonicalGeometryPreview reference,
        IReadOnlyList<StepMeshFaceLink> links,double chord,bool report=false)
    {
        var trims=ReferenceTrims(reference,links);
        VerifyTrims(mesh,trims,chord,p=>p,f=>links[f].SourceFaceId,report);
    }

    // Analytic qualification only: two outward semicylinder sides, bottom
    // and top disk, ordered face ordinals 0,1,2,3. No STEP/hash admission.
    // Seam is an independent reference direction, never inferred from mesh.
    internal readonly record struct FaceCoverage(double ProjectedArea,double ExpectedArea,int BoundaryEdges);
    internal static FaceCoverage[] VerifyAnalyticCylinder(MeshSnapshot mesh,MeshPoint origin,
        MeshPoint axis,MeshPoint seam,double radius,double height,double chord)
    {
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.FaceIndices.Count==mesh.TriangleCount&&Bounded(origin)&&
            double.IsFinite(radius)&&radius>Eps&&radius<=1e6&&
            double.IsFinite(height)&&height>Eps&&height<=1e6&&
            double.IsFinite(chord)&&chord>=0&&chord<radius,"V2_TRIM_SCOPE");
        var n=Direction(axis);var u=Direction(seam);
        Check(Math.Abs(Dot(u,n))<=1e-10,"V2_TRIM_SCOPE");
        var v=Unit(Cross(n,u));u=Unit(Cross(v,n));
        MeshPoint Local(MeshPoint p)
        {
            Check(Bounded(p),"V2_TRIM_SCOPE");
            var q=Sub(p,origin);
            return new(Dot(q,u),Dot(q,v),Dot(q,n));
        }
        // The existing independent trim equations apply in this oriented
        // orthonormal chart. Only geometry predicates see chart coordinates;
        // edge identity continues to use the original exact world points.
        Trim[] trims={
            new(Kind.Side,default,radius,0,height,new(1,0,0),new(0,1,0),1),
            new(Kind.Side,default,radius,0,height,new(-1,0,0),new(0,-1,0),1),
            new(Kind.Cap,default,radius,0,height,default,default,-1),
            new(Kind.Cap,new(0,0,height),radius,0,height,default,default,1)
        };
        return VerifyTrims(mesh,trims,chord,Local,f=>f.ToString(System.Globalization.CultureInfo.InvariantCulture),false);
    }

    // Independent analytic two-hemisphere coverage, not full facet/chord
    // supporting-surface qualification and not a STEP admission change.
    // Axis is the reference equator normal; ordinals 0/1 are positive/negative.
    internal static FaceCoverage[] VerifyAnalyticSphere(MeshSnapshot mesh,MeshPoint center,
        MeshPoint axis,double radius,double chord)
    {
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.FaceIndices.Count==mesh.TriangleCount&&Bounded(center)&&
            mesh.Positions.All(Bounded)&&double.IsFinite(radius)&&radius>Eps&&radius<=1e6&&
            double.IsFinite(chord)&&chord>=0&&chord<radius,"V2_TRIM_SCOPE");
        var n=Direction(axis);
        Trim[] trims={
            new(Kind.Sphere,center,radius,0,0,n,default,1),
            new(Kind.Sphere,center,radius,0,0,n,default,-1)
        };
        return VerifyTrims(mesh,trims,chord,p=>p,f=>f.ToString(System.Globalization.CultureInfo.InvariantCulture),false);
    }

    private static bool Bounded(MeshPoint p)=>Math.Abs(p.X)<=1e6&&Math.Abs(p.Y)<=1e6&&Math.Abs(p.Z)<=1e6;
    private static MeshPoint Direction(MeshPoint p)
    {
        double m=Math.Max(Math.Abs(p.X),Math.Max(Math.Abs(p.Y),Math.Abs(p.Z)));
        Check(double.IsFinite(m)&&m>0,"V2_TRIM_SCOPE");
        return Unit(new(p.X/m,p.Y/m,p.Z/m));
    }

    private static FaceCoverage[] VerifyTrims(MeshSnapshot mesh,Trim[] trims,double chord,
        Func<MeshPoint,MeshPoint> local,Func<int,string> faceId,bool report)
    {
        int n=trims.Length;
        var coverage=new FaceCoverage[n];
        var welded=new Dictionary<MeshPoint,int>();var points=new List<MeshPoint>();
        var mapped=new int[mesh.Positions.Count];
        for(int i=0;i<mapped.Length;i++)
        {
            var p=mesh.Positions[i];
            if(!welded.TryGetValue(p,out int id)){id=points.Count;welded.Add(p,id);points.Add(local(p));}
            mapped[i]=id;
        }
        var parent=Enumerable.Range(0,points.Count).ToArray();
        int Root(int a){while(parent[a]!=a){parent[a]=parent[parent[a]];a=parent[a];}return a;}
        void Join(int a,int b){a=Root(a);b=Root(b);if(a!=b)parent[b]=a;}
        var edges=new Dictionary<(int,int),Incidence>();
        var vertices=Enumerable.Range(0,n).Select(_=>new HashSet<int>()).ToArray();
        var boundary=Enumerable.Range(0,n).Select(_=>new Dictionary<int,int>()).ToArray();
        var count=new int[n];var area=new double[n];
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int f=mesh.FaceIndices[i];Check(f>=0&&f<n,"V2_TRIM_SCOPE");
            int a=mapped[mesh.TriangleIndices[3*i]],b=mapped[mesh.TriangleIndices[3*i+1]],c=mapped[mesh.TriangleIndices[3*i+2]];
            Check(a!=b&&b!=c&&c!=a,"V2_TRIM_TOPOLOGY");
            var t=trims[f];t.Vertex(points[a]);t.Vertex(points[b]);t.Vertex(points[c]);
            area[f]+=t.Area(points[a],points[b],points[c]);count[f]++;
            vertices[f].Add(a);vertices[f].Add(b);vertices[f].Add(c);
            Edge(a,b,f);Edge(b,c,f);Edge(c,a,f);Join(a,b);Join(b,c);
        }
        void Edge(int a,int b,int face)
        {
            var key=a<b?(a,b):(b,a);
            if(!edges.TryGetValue(key,out var e)){edges.Add(key,new(a,b,face,-1));return;}
            Check(e.OtherFace<0&&e.From==b&&e.To==a,"V2_TRIM_TOPOLOGY");
            edges[key]=e with { OtherFace=face };
        }
        Check(edges.Values.All(e=>e.OtherFace>=0)&&points.Count-edges.Count+mesh.TriangleCount==2&&
            Enumerable.Range(0,points.Count).All(i=>Root(i)==Root(0)),"V2_TRIM_TOPOLOGY");
        foreach(var e in edges.Values)
        {
            if(e.Face==e.OtherFace)continue;
            trims[e.Face].Boundary(points[e.From],points[e.To],chord);
            trims[e.OtherFace].Boundary(points[e.To],points[e.From],chord);
            Check(boundary[e.Face].TryAdd(e.From,e.To)&&boundary[e.OtherFace].TryAdd(e.To,e.From),"V2_TRIM_TOPOLOGY");
        }
        for(int f=0;f<n;f++)
        {
            var b=boundary[f];var t=trims[f];
            Check(b.Count>=3&&count[f]>0&&vertices[f].Count-(3*count[f]+b.Count)/2+count[f]==1,"V2_TRIM_TOPOLOGY");
            int start=b.Keys.First(),at=start;double turn=0;
            var seen=new HashSet<int>();
            while(seen.Add(at))
            {
                Check(b.ContainsKey(at),"V2_TRIM_TOPOLOGY");int next=b[at];
                if(t.Family!=Kind.Side)
                {
                    var a=t.Local(points[at]);var c=t.Local(points[next]);
                    double orientedCross=t.Family==Kind.Sphere?Dot(Cross(a,c),t.U):Cross(a,c).Z;
                    double step=Math.Atan2(t.Sign*orientedCross,Dot(a,c));
                    Check(step>0&&step<Math.PI,"V2_TRIM_BOUNDARY");turn+=step;
                }
                at=next;
            }
            Check(at==start&&seen.Count==b.Count,"V2_TRIM_TOPOLOGY");
            if(t.Family!=Kind.Side)Check(Math.Abs(turn-2*Math.PI)<=AreaRelativeEps,"V2_TRIM_COVERAGE");
            double expected=t.ExpectedArea,reserve=expected*AreaRelativeEps;
            // Circular cap's polygon may miss the outer chordal annulus.
            double minimum=t.Family==Kind.Cap?Math.PI*Math.Pow(Math.Max(0,t.Radius-chord),2):expected;
            Check(area[f]>=minimum-reserve&&area[f]<=expected+reserve,"V2_TRIM_COVERAGE");
            coverage[f]=new(area[f],expected,b.Count);
            if(report)Console.WriteLine(FormattableString.Invariant($"MESH_V2_TRIM_COVERAGE_PASS family={(t.Family==Kind.Sphere?"sphere":"cylinder")} face={faceId(f)} projected_mm2={area[f]:R} analytic_mm2={expected:R} boundary_edges={b.Count}"));
        }
        return coverage;
    }

    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static MeshPoint Point(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Add(MeshPoint a,MeshPoint b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
    private static MeshPoint Scale(MeshPoint a,double k)=>new(a.X*k,a.Y*k,a.Z*k);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static MeshPoint Unit(MeshPoint p){double r=Length(p);Check(r>0&&double.IsFinite(r),"V2_TRIM_SCOPE");return new(p.X/r,p.Y/r,p.Z/r);}
}
