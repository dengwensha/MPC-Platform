using System.Security.Cryptography;
using System.Text;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.Topology;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

// Parent/test-only, reviewed finite cylinder family. The historical source
// filename and evidence domain are retained for compatibility; the reference
// values and dispatch now come from the embedded, independently reviewed registry.
internal static class IndependentCylinderReferenceAudit
{

    internal sealed record Evidence(string SourceSha256,string ProfileSha256,string ContentSha256,
        string BindingSha256,bool BelowSelectedMinimum,double Chord,double Radial,double Plane,
        double Normal,double Facet,IndependentTrimCoverage.FaceCoverage[] Coverage);

    internal static Evidence Verify(string expectedSourceSha256,StepCanonicalGeometryPreview reference,MeshSnapshot mesh,
        IReadOnlyList<string> sourceByOrdinal,ParametricMeshProfile profile,string claimedContentSha256)
    {
        var reviewed=ReviewedCylinderReferences.Find(expectedSourceSha256)
            ??throw new InvalidDataException("OBLIQUE_AUDIT_REFERENCE");
        double R=reviewed.RadiusMm,H=reviewed.HeightMm;
        var O=reviewed.Origin;var N=reviewed.Axis;var U=reviewed.Seam;
        var Top=new MeshPoint(O.X+H*N.X,O.Y+H*N.Y,O.Z+H*N.Z);
        string[] SourceIds=reviewed.Faces.Select(f=>f.SourceId).ToArray();
        Check(reference.Fingerprint==reviewed.SourceSha256&&reference.Root==reviewed.Root&&reference.SourceFaces.Count==4&&
            SourceIds.All(reference.SourceFaces.ContainsKey),"OBLIQUE_AUDIT_REFERENCE");
        Check(sourceByOrdinal.Count==4&&sourceByOrdinal.Distinct(StringComparer.Ordinal).Count()==4&&
            SourceIds.All(id=>sourceByOrdinal.Contains(id,StringComparer.Ordinal)),"OBLIQUE_AUDIT_ASSOCIATION");
        Check(mesh.Unit==MeshLengthUnit.Millimetre&&mesh.Frame==MeshCoordinateFrame.RightHandedZUp&&
            mesh.Normals.Count==mesh.Positions.Count&&mesh.FaceIndices.Count==mesh.TriangleCount&&
            mesh.FaceIndices.All(f=>f>=0&&f<4),"OBLIQUE_AUDIT_MESH");
        string content=StepMeshContentFingerprint.Compute(mesh);
        Check(content==claimedContentSha256,"OBLIQUE_AUDIT_CONTENT");

        // Reconcile independently imported reference against the analytic
        // pose. Do not trust a producer radius, cap normal or axis claim.
        foreach(var role in reviewed.Faces)
        {
            var face=reference.SourceFaces[role.SourceId];
            if(role.Role is "half0" or "half1")
            {
                if(face.Surface is not Cylinder3D c)throw new InvalidDataException("OBLIQUE_AUDIT_REFERENCE");
                double a=Oracle.CompareNormal(new(c.AxisDirection.X,c.AxisDirection.Y,c.AxisDirection.Z),N).AngleRadians;
                var axisOrigin=new MeshPoint(c.AxisOrigin.X,c.AxisOrigin.Y,c.AxisOrigin.Z);
                var q=Sub(axisOrigin,O);
                Check(Math.Min(a,Math.PI-a)<=1e-10&&Length(Cross(q,N))<=1e-8&&
                    Math.Abs(c.Radius-R)<=1e-8&&face.Orientation==FaceOrientation.Forward,"OBLIQUE_AUDIT_REFERENCE");
            }
            else
            {
                if(face.Surface is not Plane3D p)throw new InvalidDataException("OBLIQUE_AUDIT_REFERENCE");
                var center=new MeshPoint(p.Origin.X,p.Origin.Y,p.Origin.Z);
                var normal=Oracle.PlaneNormal(new(p.Normal.X,p.Normal.Y,p.Normal.Z),face.Orientation==FaceOrientation.Forward);
                bool top=role.Role=="top";
                Check(Length(Sub(center,top?Top:O))<=1e-8&&
                    Oracle.CompareNormal(normal,Oracle.PlaneNormal(N,top)).AngleRadians<=1e-10,"OBLIQUE_AUDIT_REFERENCE");
            }
        }
        // Analytic tolerance reconciliation, not producer claims.
        double budget=profile.MaximumFacetNormalDeviationRadians is double limit?
            Math.Min(profile.MaximumChordDeviationMillimetres,R*(1-Math.Cos(limit))):
            profile.MaximumChordDeviationMillimetres;
        Check(double.IsFinite(budget)&&budget>0,"OBLIQUE_AUDIT_PROFILE");
        var mapped=mesh.FaceIndices.Select(i=>Array.IndexOf(SourceIds,sourceByOrdinal[i])).ToArray();
        double radial=0,plane=0,normalAngle=0,facetAngle=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            int ordinal=mapped[i];
            int ai=mesh.TriangleIndices[3*i],bi=mesh.TriangleIndices[3*i+1],ci=mesh.TriangleIndices[3*i+2];
            var a=mesh.Positions[ai];var b=mesh.Positions[bi];var c=mesh.Positions[ci];
            var facet=Oracle.FacetNormal(a,b,c);
            if(ordinal<2)
            {
                double deviation=Oracle.Cylinder(a,b,c,O,N,R).Maximum;
                Check(deviation<=budget,"OBLIQUE_AUDIT_RADIAL");
                radial=Math.Max(radial,deviation);
                foreach(int ix in new[]{ai,bi,ci})
                    CheckNormal(ix,Oracle.CylinderNormal(mesh.Positions[ix],O,N,true),facet);
            }
            else
            {
                double deviation=Oracle.Plane(a,b,c,ordinal==3?Top:O,N,ordinal==3).Maximum;
                Check(deviation<=1e-8,"OBLIQUE_AUDIT_PLANE");
                plane=Math.Max(plane,deviation);
                var n=Oracle.PlaneNormal(N,ordinal==3);
                foreach(int ix in new[]{ai,bi,ci})CheckNormal(ix,n,facet);
            }
        }
        void CheckNormal(int ix,MeshPoint n,MeshPoint facet)
        {
            var supplied=Oracle.CompareNormal(mesh.Normals[ix],n);
            Check(supplied.AngleRadians<=1e-8&&supplied.LengthSquaredError<=1e-10,"OBLIQUE_AUDIT_NORMAL");
            normalAngle=Math.Max(normalAngle,supplied.AngleRadians);
            double a=Oracle.CompareNormal(facet,n).AngleRadians;
            Check(a<Math.PI/2,"OBLIQUE_AUDIT_WINDING");
            if(profile.MaximumFacetNormalDeviationRadians is double requested)Check(a<=requested,"OBLIQUE_AUDIT_ANGLE");
            facetAngle=Math.Max(facetAngle,a);
        }
        // Source-map ordinal translation only; positions, normals, indices and
        // exact world-coordinate weld identity are untouched.
        var forTrim=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,mesh.Positions.ToArray(),
            mesh.TriangleIndices.ToArray(),mesh.Normals.ToArray(),mapped);
        var coverage=IndependentTrimCoverage.VerifyAnalyticCylinder(forTrim,O,N,U,R,H,budget);
        Check(coverage.Length==reviewed.Faces.Count&&coverage.Select((face,i)=>
            Math.Abs(face.ExpectedArea-reviewed.Faces[i].AnalyticAreaMm2)<=1e-12*reviewed.Faces[i].AnalyticAreaMm2).All(x=>x),
            "OBLIQUE_AUDIT_AREA");
        // Deterministic in-process evidence identity, not authentication,
        // transport schema, general shape equivalence or a product provenance tag.
        using var stream=new MemoryStream();
        using(var writer=new BinaryWriter(stream,Encoding.UTF8,true))
        {
            writer.Write("MPC.ObliqueCylinderAudit.V1");writer.Write(reference.Fingerprint);
            writer.Write(reference.Root);writer.Write(profile.ProfileSha256);writer.Write(content);
            writer.Write(sourceByOrdinal.Count);foreach(var id in sourceByOrdinal)writer.Write(id);
        }
        string binding=Convert.ToHexString(SHA256.HashData(stream.ToArray()));
        return new(reference.Fingerprint,profile.ProfileSha256,content,binding,R<profile.MinimumMachinableRadiusMillimetres,
            budget,radial,plane,normalAngle,facetAngle,coverage);
    }

    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z);
}
