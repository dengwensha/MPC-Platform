using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using MPC.Topology.Primitives;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentConicalDeviationOracle;
using PlaneOracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;
using TrimOracle=MPC.StepMesh.Probe.Tests.IndependentConicalTrimOracle;

// Parent-side independent certificate. Neither production nor transport
// admission, and no inference of tool accessibility from circular sections.
internal static class IndependentConicalReferenceAudit
{
    internal enum SectionThresholdRelation { NoneBelow,PartBelow,AllBelow }
    internal sealed record SectionRange(double MinimumMm,double MaximumMm,double SelectedMinimumMm,SectionThresholdRelation Relation);
    internal sealed record Evidence(string SourceSha256,string ProfileSha256,string ContentSha256,string BindingSha256,
        SectionRange SectionRadii,double LowerMm,double UpperMm,double MinFacetDot,TrimOracle.Coverage[] Coverage);
    private const double Eps=1e-8;

    // Strict geometric comparison only: equality is not "below".
    internal static SectionRange Classify(double minimum,double maximum,double selected)
    {
        Check(double.IsFinite(minimum)&&double.IsFinite(maximum)&&double.IsFinite(selected)&&
            minimum>0&&maximum>minimum&&selected>0,"CONE_AUDIT_RANGE");
        return new(minimum,maximum,selected,selected<=minimum?SectionThresholdRelation.NoneBelow:
            selected>maximum?SectionThresholdRelation.AllBelow:SectionThresholdRelation.PartBelow);
    }

    internal static Evidence Verify(string expectedSourceSha256,byte[] captured,MeshSnapshot mesh,
        IReadOnlyList<string> sourceByOrdinal,ParametricMeshProfile profile,string claimedContentSha256)
    {
        var r=ReviewedConicalReferences.Find(expectedSourceSha256)??throw new InvalidDataException("CONE_AUDIT_REFERENCE");
        Check(captured.Length==r.SourceBytes,"CONE_AUDIT_SOURCE");
        byte[] stable=captured.ToArray();
        Check(Convert.ToHexString(SHA256.HashData(stable))==r.SourceSha256,"CONE_AUDIT_SOURCE");
        var imported=StepCanonicalGeometryPreviewService.ImportCaptured(stable);
        var g=imported.Geometry??throw new InvalidDataException("CONE_AUDIT_IMPORT");
        VerifyReference(g,r);
        var ids=r.Faces.Select(x=>x.SourceId).ToArray();
        Check(sourceByOrdinal.Count==5&&sourceByOrdinal.Distinct(StringComparer.Ordinal).Count()==5&&
            ids.All(id=>sourceByOrdinal.Contains(id,StringComparer.Ordinal)),"CONE_AUDIT_ASSOCIATION");
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.Normals.Count==mesh.Positions.Count&&mesh.FaceIndices.Count==mesh.TriangleCount&&mesh.FaceIndices.All(i=>i>=0&&i<5),"CONE_AUDIT_MESH");
        string content=StepMeshContentFingerprint.Compute(mesh);
        Check(content==claimedContentSha256,"CONE_AUDIT_CONTENT");
        var mapped=mesh.FaceIndices.Select(i=>Array.IndexOf(ids,sourceByOrdinal[i])).ToArray();
        var normals=PlaneNormals(r);var corners=Vertices(r);
        double lo=double.PositiveInfinity,hi=double.NegativeInfinity,minDot=1;
        double chord=profile.MaximumChordDeviationMillimetres;
        double? angle=profile.MaximumFacetNormalDeviationRadians;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int role=mapped[i],ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            if(role==0)
            {
                var d=Oracle.Certify(a,b,c,r.Apex,r.Axis,r.SemiAngleRadians,chord);
                Check(d.Status==Oracle.Outcome.Certified,"CONE_AUDIT_DEVIATION");
                lo=Math.Min(lo,d.Lower);hi=Math.Max(hi,d.Upper);
                var n=Oracle.CertifyNormals(a,b,c,mesh.Normals[ai],mesh.Normals[bi],mesh.Normals[ci],
                    r.Apex,r.Axis,r.SemiAngleRadians,true,angle);
                Check(n.Status==Oracle.Outcome.Certified,"CONE_AUDIT_NORMAL");minDot=Math.Min(minDot,n.MinFacetDot);
            }
            else
            {
                var normal=normals[role];var origin=role==2?corners[3]:corners[0];
                var facet=PlaneOracle.FacetNormal(a,b,c);
                Check(Dot(facet,normal)>0&&Math.Abs(1-Dot(facet,normal))<=Eps,"CONE_AUDIT_PLANE_WINDING");
                foreach(int j in new[]{ai,bi,ci})
                {
                    Check(Math.Abs(Dot(Sub(mesh.Positions[j],origin),normal))<=Eps,"CONE_AUDIT_PLANE");
                    Check(Near(mesh.Normals[j],normal)&&Math.Abs(Dot(mesh.Normals[j],mesh.Normals[j])-1)<=1e-10,"CONE_AUDIT_PLANE_NORMAL");
                }
                if(angle is double limit)Check(PlaneOracle.CompareNormal(facet,normal).AngleRadians<=limit,"CONE_AUDIT_ANGLE");
            }
        }
        Check(double.IsFinite(lo)&&double.IsFinite(hi)&&lo>=-chord&&hi<=chord&&minDot>0,"CONE_AUDIT_BOUNDS");
        var remapped=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,mesh.Positions.ToArray(),
            mesh.TriangleIndices.ToArray(),mesh.Normals.ToArray(),mapped);
        var coverage=TrimOracle.Verify(remapped,r.Apex,r.Axis,r.Seam,r.SemiAngleRadians,r.H0Mm,r.H1Mm,chord);
        double low=r.MinimumSectionRadiusMm,high=r.MaximumSectionRadiusMm,h=r.H1Mm-r.H0Mm;
        double[] areas={Math.PI*(low+high)*h/(4*Math.Cos(r.SemiAngleRadians)),Math.PI*low*low/4,
            Math.PI*high*high/4,(low+high)*h/2,(low+high)*h/2};
        Check(coverage.Length==areas.Length&&coverage.Select((x,i)=>Math.Abs(x.AnalyticArea-areas[i])<=Eps).All(x=>x),"CONE_AUDIT_AREA");
        var section=Classify(low,high,profile.MinimumMachinableRadiusMillimetres);
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
        {
            writer.Write("MPC.ConicalReferenceAudit.V1");writer.Write(g.Fingerprint);writer.Write(g.Root);
            writer.Write(profile.ProfileSha256);writer.Write(content);writer.Write(sourceByOrdinal.Count);
            foreach(string id in sourceByOrdinal)writer.Write(id);
            writer.Write(section.MinimumMm);writer.Write(section.MaximumMm);writer.Write(section.SelectedMinimumMm);writer.Write((int)section.Relation);
        }
        return new(g.Fingerprint,profile.ProfileSha256,content,Convert.ToHexString(SHA256.HashData(stream.ToArray())),section,lo,hi,minDot,coverage);
    }

    private static void VerifyReference(StepCanonicalGeometryPreview g,ReviewedConicalReferences.Reference r)
    {
        string[] ids=r.Faces.Select(x=>x.SourceId).ToArray();var t=g.Assembly.Topology;
        Check(g.Fingerprint==r.SourceSha256&&g.Root==r.Root&&g.SourceFaces.Count==5&&ids.All(g.SourceFaces.ContainsKey)&&
            t.Faces.Count==5&&t.Edges.Count==9&&t.Vertices.Count==6&&g.SourceFaces.Values.Select(x=>x.Id).Distinct().Count()==5&&
            g.Assembly.Solid.OuterShell.IsClosed&&g.Assembly.Solid.InnerShells.Count==0,"CONE_AUDIT_REFERENCE");
        var corners=Vertices(r);var normals=PlaneNormals(r);
        int Vertex(Point3D p)
        {
            int[] found=Enumerable.Range(0,corners.Length).Where(i=>Near(P(p),corners[i])).ToArray();
            Check(found.Length==1,"CONE_AUDIT_REFERENCE_VERTEX");return found[0];
        }
        Check(t.Vertices.Select(v=>Vertex(v.Position)).Distinct().Count()==6,"CONE_AUDIT_REFERENCE_VERTEX");
        Check(g.SourceFaces[ids[0]].Surface is Cone3D,"CONE_AUDIT_REFERENCE_SURFACE");
        var cone=(Cone3D)g.SourceFaces[ids[0]].Surface;
        Check(Near(P(cone.Apex),r.Apex)&&Near(V(cone.AxisDirection),r.Axis)&&Math.Abs(cone.SemiAngle-r.SemiAngleRadians)<=Eps,"CONE_AUDIT_REFERENCE_CONE");
        for(int role=1;role<5;role++)
        {
            Check(g.SourceFaces[ids[role]].Surface is Plane3D,"CONE_AUDIT_REFERENCE_SURFACE");
            var plane=(Plane3D)g.SourceFaces[ids[role]].Surface;
            Check(Near(V(plane.Normal),normals[role])&&Near(P(plane.Origin),role==2?corners[3]:corners[0]),"CONE_AUDIT_REFERENCE_PLANE");
        }
        (int,int) Key(int a,int b)=>(Math.Min(a,b),Math.Max(a,b));
        var edges=new HashSet<(int,int)>{(0,1),(1,2),(0,2),(0,3),(3,4),(4,5),(3,5),(1,4),(2,5)};
        foreach(var edge in t.Edges)
        {
            int a=Vertex(edge.StartVertex.Position),b=Vertex(edge.EndVertex.Position);var k=Key(a,b);
            Check(edges.Remove(k),"CONE_AUDIT_REFERENCE_EDGE");
            if(k==(1,2)||k==(4,5))
            {
                Check(edge.Curve is Circle3D,"CONE_AUDIT_REFERENCE_ARC");
                var circle=(Circle3D)edge.Curve;bool bottom=k==(1,2);
                Check(Near(P(circle.Center),bottom?corners[0]:corners[3])&&Near(V(circle.Normal),r.Axis)&&
                    Math.Abs(circle.Radius-(bottom?r.MinimumSectionRadiusMm:r.MaximumSectionRadiusMm))<=Eps,"CONE_AUDIT_REFERENCE_ARC");
            }
            else
            {
                Check(edge.Curve is Line3D,"CONE_AUDIT_REFERENCE_LINE");
                var line=(Line3D)edge.Curve;
                Check(Norm(Cross(Sub(corners[a],corners[b]),V(line.Direction)))<=Eps&&
                    Norm(Cross(Sub(corners[a],P(line.Origin)),V(line.Direction)))<=Eps&&Math.Abs(Norm(V(line.Direction))-1)<=Eps,"CONE_AUDIT_REFERENCE_LINE");
            }
        }
        int[][] loops={new[]{1,2,5,4},new[]{0,2,1},new[]{3,4,5},new[]{0,1,4,3},new[]{0,3,5,2}};
        var directed=new List<(int,int)>();
        for(int role=0;role<5;role++)
        {
            var f=g.SourceFaces[ids[role]];
            Check(f.Orientation==FaceOrientation.Forward&&f.InnerLoopUses.Count==0&&f.OuterLoopUse.Direction==LoopUseDirection.Forward,"CONE_AUDIT_REFERENCE_FACE");
            var uses=f.OuterLoopUse.Loop.EdgeUses.Select(e=>(Vertex(e.StartVertex.Position),Vertex(e.EndVertex.Position))).ToArray();
            var loop=loops[role];
            Check(uses.Length==loop.Length&&Enumerable.Range(0,loop.Length).Any(shift=>
                Enumerable.Range(0,loop.Length).All(i=>uses[(i+shift)%loop.Length]==(loop[i],loop[(i+1)%loop.Length]))),"CONE_AUDIT_REFERENCE_TRIM");
            directed.AddRange(uses);
        }
        var groups=directed.GroupBy(x=>Key(x.Item1,x.Item2)).ToArray();
        Check(groups.Length==9&&groups.All(x=>x.Count()==2&&x.First()==(x.Last().Item2,x.Last().Item1)),"CONE_AUDIT_REFERENCE_INCIDENCE");
    }
    private static MeshPoint[] Vertices(ReviewedConicalReferences.Reference r)
    {
        var v=Cross(r.Axis,r.Seam);double low=r.MinimumSectionRadiusMm,high=r.MaximumSectionRadiusMm;
        MeshPoint Place(double x,double y,double z)=>new(r.Apex.X+x*r.Seam.X+y*v.X+z*r.Axis.X,
            r.Apex.Y+x*r.Seam.Y+y*v.Y+z*r.Axis.Y,r.Apex.Z+x*r.Seam.Z+y*v.Z+z*r.Axis.Z);
        return new[]{Place(0,0,r.H0Mm),Place(low,0,r.H0Mm),Place(0,low,r.H0Mm),
            Place(0,0,r.H1Mm),Place(high,0,r.H1Mm),Place(0,high,r.H1Mm)};
    }
    private static MeshPoint[] PlaneNormals(ReviewedConicalReferences.Reference r)=>new[]{
        default,Neg(r.Axis),r.Axis,Neg(Cross(r.Axis,r.Seam)),Neg(r.Seam)};
    private static MeshPoint Neg(MeshPoint a)=>new(-a.X,-a.Y,-a.Z);
    private static MeshPoint P(Point3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint V(Vector3D p)=>new(p.X,p.Y,p.Z);
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static double Norm(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static bool Near(MeshPoint a,MeshPoint b)=>Norm(Sub(a,b))<=Eps;
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
