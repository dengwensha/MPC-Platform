using System.Buffers.Binary;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

internal static class ParametricCylinderPayloadAssertions
{
    public static void Verify(string path)
    {
        using var file=File.OpenRead(path);
        Require(file.Length is >0 and <=MeshResultEnvelope.MaxSourceBytes);
        var source=new byte[checked((int)file.Length)];file.ReadExactly(source);
        Require(file.ReadByte()==-1);
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry
            ??throw new InvalidOperationException("V2_T003_IMPORT");
        Require(reference.Fingerprint==StepMeshPreviewService.ReviewedCylinderSourceFingerprint);
        string[] sourceIds=reference.SourceFaces.Keys.ToArray();
        int positive=0,negative=0;
        foreach(var profile in new ParametricMeshProfile[]{new(2,0.01),new(2,0.01,Math.PI/360)})
        {
            var expected=ExpectedParametricMeshRequest.Create(Guid.NewGuid(),source,BoundedMeshPayload.MaxBytes,profile);
            using var req=new MemoryStream(ParametricMeshEnvelopes.EncodeRequest(expected),false);
            using var input=new MemoryStream(source,false);
            var captured=ParametricMeshEnvelopes.ReadRequest(req,input,expected);
            var producerReference=StepCanonicalGeometryPreviewService.ImportCaptured(captured.SourceBytes).Geometry
                ??throw new InvalidOperationException("V2_T003_IMPORT");
            Require(producerReference.Fingerprint==expected.SourceSha256);
            var produced=CanonicalCylinderSolidTessellator.CreateParametric(producerReference.Assembly.Solid,
                Guid.NewGuid(),new ParametricGeometryTolerance(captured.Request.Profile),default);
            var raw=produced.Result.Mesh;
            Require(raw.Unit==MeshLengthUnit.UnitlessSynthetic&&raw.Provenance is null);
            // Exact golden STEP guard above; coordinate values already in mm.
            var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
                raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
            var reverse=producerReference.SourceFaces.ToDictionary(x=>x.Value.Id,x=>x.Key);
            var links=produced.Result.CanonicalFaceIds.Select((id,i)=>new StepMeshFaceLink(i,id,reverse[id])).ToArray();
            var declaration=new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,
                ParametricMeshProvenance.PrototypeProducerVersion,profile,produced.Tolerance.LocalChordBudgetMillimetres);
            byte[] payload=ParametricCylinderPayload.Encode(expected,mesh,declaration,producerReference.Root,links,producerReference);
            var decoded=Repack(payload,expected,reference.Root,sourceIds);
            Require(decoded.Mesh.Revision==mesh.Revision&&decoded.Mesh.Unit==mesh.Unit&&decoded.Mesh.Frame==mesh.Frame&&
                decoded.Mesh.Provenance is null&&decoded.MeshContentSha256==StepMeshContentFingerprint.Compute(mesh)&&
                decoded.Mesh.Positions.SequenceEqual(mesh.Positions)&&decoded.Mesh.Normals.SequenceEqual(mesh.Normals)&&
                decoded.Mesh.TriangleIndices.SequenceEqual(mesh.TriangleIndices)&&decoded.Mesh.FaceIndices.SequenceEqual(mesh.FaceIndices)&&
                decoded.Faces.SequenceEqual(links)&&decoded.SourceRoot==reference.Root);
            decoded.Declaration.VerifyExpectedProfile(profile);
            Require(decoded.Declaration.MaximumChordalDeviationMillimetres==produced.Tolerance.LocalChordBudgetMillimetres);
            var (radial,angle)=Audit(decoded,reference,reportTrim:true);
            int triangles=profile.MaximumFacetNormalDeviationRadians.HasValue?1448:632;
            Require(decoded.Mesh.TriangleCount==triangles);
            Console.WriteLine(FormattableString.Invariant($"MESH_V2_CYLINDER_SAMPLE_PASS explicit={(profile.MaximumFacetNormalDeviationRadians.HasValue?1:0)} triangles={triangles} bytes={payload.Length} radial_mm={radial:R} facet_rad={angle:R}"));
            positive++;
            if(profile.MaximumFacetNormalDeviationRadians.HasValue)continue;

            // All mutations are deliberately wrapped in a freshly computed
            // outer digest; envelope integrity alone must not admit them.
            void Reject(string code,Action action)
            {
                try{action();}
                catch(InvalidDataException ex) when(ex.Message==code)
                {
                    negative++;Console.WriteLine($"MESH_V2_CYLINDER_REJECTION_PASS case={negative} code={code}");return;
                }
                throw new InvalidOperationException("V2_EXPECTED_MESH_REJECTION_"+code);
            }
            DecodedParametricCylinder Read(byte[] b)=>Repack(b,expected,reference.Root,sourceIds);
            Reject("V2_MESH_VERSION",()=>Read(Put(payload,4,1)));
            Reject("V2_MESH_REQUEST",()=>Read(Flip(payload,16)));
            Reject("V2_MESH_REVISION",()=>Read(Zero(payload,48,16)));
            Reject("V2_MESH_CONTENT_HASH",()=>Read(Flip(payload,64)));
            Reject("V2_MESH_UNIT",()=>Read(Put(payload,96,1)));
            Reject("V2_MESH_ROOT",()=>Repack(payload,expected,reference.Root+"X",sourceIds));
            Reject("V2_MESH_SOURCE_FACES",()=>Repack(payload,expected,reference.Root,new[]{"#x","#y","#z","#w"}));
            // Exact canonical profile bytes locate the bounded profile block.
            byte[] enc=profile.EncodeCanonical();int offset=payload.AsSpan().IndexOf(enc);
            Require(offset>=4&&payload.AsSpan(offset+enc.Length).IndexOf(enc)<0);
            byte[] mismatch=payload.ToArray();
            new ParametricMeshProfile(60,0.01).EncodeCanonical().CopyTo(mismatch,offset);
            Reject("V2_MESH_PROFILE_MISMATCH",()=>Read(mismatch));
            Reject("V2_MESH_PROFILE_LENGTH",()=>Read(Put(payload,offset-4,int.MaxValue)));
            Reject("V2_MESH_PROVENANCE",()=>Read(Flip(payload,offset)));
            Reject("V2_MESH_COUNTS",()=>Read(Put(payload,offset+enc.Length,int.MaxValue)));
            Reject("V2_MESH_TRUNCATED",()=>Read(payload[..^1]));
            Reject("V2_MESH_TRAILING",()=>Read(payload.Concat(new byte[]{0}).ToArray()));
            int curvedOrdinal=Array.FindIndex(decoded.Inspection.ToArray(),x=>x.ActualRadiusMillimetres.HasValue);
            Require(curvedOrdinal>=0);
            int inspectionOffset=payload.Length-12*decoded.Faces.Count+12*curvedOrdinal;
            byte[] wrongFlag=payload.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(wrongFlag.AsSpan(inspectionOffset+8),1);
            Reject("V2_MESH_INSPECTION",()=>Read(wrongFlag));
            byte[] wrongRadius=payload.ToArray();
            BinaryPrimitives.WriteInt64LittleEndian(wrongRadius.AsSpan(inspectionOffset),BitConverter.DoubleToInt64Bits(49d));
            Reject("V2_MESH_INSPECTION_REFERENCE",()=>Audit(Read(wrongRadius),reference));
            // Rebuild a valid envelope and content digest for every geometric mutation.
            // Neither a correct hash nor a complete source-ID set proves trim coverage.
            var sourceOrdinals=decoded.Inspection.Select((x,i)=>(x,i)).Where(p=>p.x.ActualRadiusMillimetres.HasValue).Select(p=>p.i).ToArray();
            Require(sourceOrdinals.Length==2);
            var indices=mesh.TriangleIndices.ToArray();
            var associations=mesh.FaceIndices.ToArray();
            var positions=mesh.Positions.ToArray();
            var normals=mesh.Normals.ToArray();
            DecodedParametricCylinder Geometry(MeshPoint[] p,int[] ix,int[] f)
            {
                var changed=new MeshSnapshot(mesh.Revision,mesh.Unit,mesh.Frame,p,ix,normals,f);
                return Read(ParametricCylinderPayload.Encode(expected,changed,declaration,producerReference.Root,links,producerReference));
            }
            var swapped=associations.Select(f=>f==sourceOrdinals[0]?sourceOrdinals[1]:f==sourceOrdinals[1]?sourceOrdinals[0]:f).ToArray();
            Reject("V2_TRIM_VERTEX",()=>Audit(Geometry(positions,indices,swapped),reference));
            Reject("V2_TRIM_TOPOLOGY",()=>Audit(Geometry(positions,indices[3..],associations[1..]),reference));
            Reject("V2_TRIM_TOPOLOGY",()=>Audit(Geometry(positions,indices.Concat(indices.Take(3)).ToArray(),
                associations.Append(associations[0]).ToArray()),reference));
            var reversed=indices.ToArray();(reversed[1],reversed[2])=(reversed[2],reversed[1]);
            Reject("V2_TRIM_ORIENTATION",()=>Audit(Geometry(positions,reversed,associations),reference));
            var extended=positions.ToArray();
            double top=positions.Max(p=>p.Z);
            int sideVertex=Enumerable.Range(0,indices.Length).Where(i=>associations[i/3]==sourceOrdinals[0])
                .Select(i=>indices[i]).First(i=>positions[i].Z==top);
            extended[sideVertex]=extended[sideVertex] with { Z=top+1 };
            Reject("V2_TRIM_VERTEX",()=>Audit(Geometry(extended,indices,associations),reference));
            int capOrdinal=Enumerable.Range(0,decoded.Inspection.Count).First(i=>decoded.Inspection[i].ActualRadiusMillimetres is null);
            int capVertex=Enumerable.Range(0,indices.Length).Where(i=>associations[i/3]==capOrdinal)
                .Select(i=>indices[i]).First(i=>Math.Abs(positions[i].X)+Math.Abs(positions[i].Y)>1);
            var outside=positions.ToArray();
            outside[capVertex]=outside[capVertex] with { X=outside[capVertex].X*1.1,Y=outside[capVertex].Y*1.1 };
            Reject("V2_TRIM_VERTEX",()=>Audit(Geometry(outside,indices,associations),reference));
        }
        Require(positive==2&&negative==21);
        Console.WriteLine($"MESH_V2_CYLINDER_PAYLOAD_PASS positive={positive} negative={negative}");
    }

    private static DecodedParametricCylinder Repack(byte[] payload,ExpectedParametricMeshRequest expected,
        string root,IReadOnlyCollection<string> ids)
    {
        using var header=new MemoryStream(ParametricMeshEnvelopes.EncodeSuccess(expected,payload),false);
        using var input=new MemoryStream(payload,false);
        var opaque=ParametricMeshEnvelopes.ReadResult(header,input,expected,0,true,true,false);
        return ParametricCylinderPayload.Decode(opaque,expected,root,ids);
    }

    internal static (double Radial,double Angle) Audit(DecodedParametricCylinder decoded,StepCanonicalGeometryPreview reference,bool reportTrim=false)
    {
        ParametricCylinderPayload.VerifyInspection(reference,decoded.Faces,decoded.Declaration.RequestedProfile,decoded.Inspection);
        var reviewed=ReviewedCylinderReferences.Find(reference.Fingerprint)
            ??throw new InvalidDataException("OBLIQUE_AUDIT_REFERENCE");
        if(reviewed.Producer=="oriented")
        {
            var profile=decoded.Declaration.RequestedProfile;
            var audit=IndependentCylinderReferenceAudit.Verify(reviewed.SourceSha256,reference,decoded.Mesh,
                decoded.Faces.Select(f=>f.SourceFaceId).ToArray(),profile,decoded.MeshContentSha256);
            // Analytic 1-cos and stable sin-squared budgets may differ by roundoff.
            Require(Math.Abs(audit.Chord-decoded.Declaration.MaximumChordalDeviationMillimetres)<=1e-12);
            Require(decoded.Inspection.Count(x=>x.ActualRadiusMillimetres==reviewed.RadiusMm&&
                x.BelowSelectedMachinableRadius==audit.BelowSelectedMinimum)==2&&
                decoded.Inspection.Count(x=>x.ActualRadiusMillimetres is null&&!x.BelowSelectedMachinableRadius)==2);
            if(reportTrim)
            {
                Console.WriteLine(FormattableString.Invariant($"MESH_V2_OBLIQUE_AUDIT_PASS source_sha256={audit.SourceSha256} profile_sha256={audit.ProfileSha256} content_sha256={audit.ContentSha256} binding_sha256={audit.BindingSha256} triangles={decoded.Mesh.TriangleCount} below={(audit.BelowSelectedMinimum?1:0)} radial_mm={audit.Radial:R} plane_mm={audit.Plane:R} normal_rad={audit.Normal:R} facet_rad={audit.Facet:R}"));
                foreach(var face in audit.Coverage.Select((x,i)=>(x,i)))
                    Console.WriteLine(FormattableString.Invariant($"MESH_V2_OBLIQUE_TRIM_PASS profile_sha256={audit.ProfileSha256} face={face.i} projected_mm2={face.x.ProjectedArea:R} analytic_mm2={face.x.ExpectedArea:R} boundary_edges={face.x.BoundaryEdges}"));
            }
            return(audit.Radial,audit.Facet);
        }
        IndependentTrimCoverage.Verify(decoded.Mesh,reference,decoded.Faces,decoded.Declaration.MaximumChordalDeviationMillimetres,reportTrim);
        var mesh=decoded.Mesh;double radial=0,angle=0;int curved=0,flat=0;
        for(int i=0;i<mesh.TriangleCount;i++)
        {
            var face=reference.SourceFaces[decoded.Faces[mesh.FaceIndices[i]].SourceFaceId];
            var a=mesh.Positions[mesh.TriangleIndices[3*i]];
            var b=mesh.Positions[mesh.TriangleIndices[3*i+1]];
            var c=mesh.Positions[mesh.TriangleIndices[3*i+2]];
            var facet=Unit(Cross(Sub(b,a),Sub(c,a)));
            if(face.Surface is Cylinder3D cylinder)
            {
                curved++;
                var origin=new MeshPoint(cylinder.AxisOrigin.X,cylinder.AxisOrigin.Y,cylinder.AxisOrigin.Z);
                radial=Math.Max(radial,Oracle.ZCylinder(a,b,c,origin,cylinder.Radius).Maximum);
                for(int k=0;k<3;k++)
                {
                    int index=mesh.TriangleIndices[3*i+k];var p=mesh.Positions[index];
                    var analytic=Unit(new(p.X-origin.X,p.Y-origin.Y,0));
                    var normal=mesh.Normals[index];
                    Require(Dot(facet,analytic)>0&&Angle(normal,analytic)<=1e-6&&Math.Abs(Dot(normal,normal)-1)<1e-10);
                    angle=Math.Max(angle,Angle(facet,analytic));
                }
            }
            else
            {
                flat++;Require(face.Surface is Plane3D);
                var plane=(Plane3D)face.Surface;
                Require(a.Z==plane.Origin.Z&&b.Z==plane.Origin.Z&&c.Z==plane.Origin.Z);
            }
        }
        Require(curved==flat&&curved>0&&radial<=decoded.Declaration.MaximumChordalDeviationMillimetres);
        if(decoded.Declaration.RequestedProfile.MaximumFacetNormalDeviationRadians is double limit)Require(angle<=limit);
        // Preserve all historical Z checks, diagnostics and reported metrics.
        // Successful legacy payloads must ALSO satisfy the reviewed generic audit.
        var qualified=IndependentCylinderReferenceAudit.Verify(reviewed.SourceSha256,reference,mesh,
            decoded.Faces.Select(f=>f.SourceFaceId).ToArray(),decoded.Declaration.RequestedProfile,decoded.MeshContentSha256);
        Require(Math.Abs(qualified.Chord-decoded.Declaration.MaximumChordalDeviationMillimetres)<=1e-12);
        return(radial,angle);
    }

    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static MeshPoint Unit(MeshPoint p){double n=Math.Sqrt(Dot(p,p));Require(n>0&&double.IsFinite(n));return new(p.X/n,p.Y/n,p.Z/n);}
    private static double Angle(MeshPoint a,MeshPoint b){var cross=Cross(a,b);return Math.Atan2(Math.Sqrt(Dot(cross,cross)),Dot(a,b));}
    private static byte[] Flip(byte[] bytes,int at){var copy=bytes.ToArray();copy[at]^=1;return copy;}
    private static byte[] Zero(byte[] bytes,int at,int len){var copy=bytes.ToArray();Array.Clear(copy,at,len);return copy;}
    private static byte[] Put(byte[] bytes,int at,int value){var copy=bytes.ToArray();BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(at),value);return copy;}
    private static void Require(bool ok){if(!ok)throw new InvalidOperationException("V2_CYLINDER_ASSERTION");}
}
