using System.Buffers.Binary;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using Oracle=MPC.StepMesh.Probe.Tests.IndependentGeometricDeviationOracle;

internal static class ParametricSpherePayloadAssertions
{
    public static void Verify(string path)
    {
        using var file=File.OpenRead(path);
        Check(file.Length is >0 and <=MeshResultEnvelope.MaxSourceBytes);
        byte[] source=new byte[checked((int)file.Length)];file.ReadExactly(source);Check(file.ReadByte()==-1);
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry
            ??throw new InvalidOperationException("V2_SPHERE_IMPORT");
        Check(reference.Fingerprint==StepMeshPreviewService.ReviewedSphereSourceFingerprint);
        string[] ids=reference.SourceFaces.Keys.ToArray();
        int positive=0,negative=0;
        foreach(var profile in new ParametricMeshProfile[]{new(2,0.01),new(2,0.01,1.05*Math.PI/180)})
        {
            var expected=ExpectedParametricMeshRequest.CreateSphere(Guid.NewGuid(),source,BoundedMeshPayload.MaxBytes,profile);
            var request=ParametricMeshEnvelopes.EncodeRequest(expected);
            using var req=new MemoryStream(request,false);
            using var src=new MemoryStream(source,false);
            var captured=ParametricMeshEnvelopes.ReadRequest(req,src,expected);
            var producerReference=StepCanonicalGeometryPreviewService.ImportCaptured(captured.SourceBytes).Geometry
                ??throw new InvalidOperationException("V2_SPHERE_IMPORT");
            Check(producerReference.Fingerprint==expected.SourceSha256);
            var result=CanonicalSphereSolidTessellator.CreateParametric(producerReference.Assembly.Solid,
                Guid.NewGuid(),new ParametricGeometryTolerance(captured.Request.Profile),default);
            var raw=result.Result.Mesh;
            Check(raw.Unit==MeshLengthUnit.UnitlessSynthetic&&raw.Provenance is null);
            var mesh=MeshSnapshot.CreateDensePrototype(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
                raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
            var reverse=producerReference.SourceFaces.ToDictionary(x=>x.Value.Id,x=>x.Key);
            var links=result.Result.CanonicalFaceIds.Select((id,i)=>new StepMeshFaceLink(i,id,reverse[id])).ToArray();
            var declaration=ParametricMeshProvenance.CreateSphere(ParametricMeshProvenance.SpherePrototypeProducerId,
                ParametricMeshProvenance.PrototypeProducerVersion,profile,result.Tolerance.LocalChordBudgetMillimetres);
            byte[] payload=ParametricCylinderPayload.EncodeSphere(expected,mesh,declaration,producerReference.Root,links,producerReference);
            VerifiedParametricOpaquePayload Wrap(byte[] bytes)
            {
                using var h=new MemoryStream(ParametricMeshEnvelopes.EncodeSuccess(expected,bytes),false);
                using var p=new MemoryStream(bytes,false);
                return ParametricMeshEnvelopes.ReadResult(h,p,expected,0,true,true,false);
            }
            DecodedParametricSphere Read(byte[] bytes)=>ParametricCylinderPayload.DecodeSphere(Wrap(bytes),expected,reference.Root,ids);
            var decoded=Read(payload);
            Check(decoded.Mesh.Revision==mesh.Revision&&decoded.Mesh.Unit==mesh.Unit&&decoded.Mesh.Frame==mesh.Frame&&
                decoded.Mesh.Provenance is null&&decoded.MeshContentSha256==StepMeshContentFingerprint.Compute(mesh)&&
                decoded.Mesh.Positions.SequenceEqual(mesh.Positions)&&decoded.Mesh.Normals.SequenceEqual(mesh.Normals)&&
                decoded.Mesh.TriangleIndices.SequenceEqual(mesh.TriangleIndices)&&decoded.Mesh.FaceIndices.SequenceEqual(mesh.FaceIndices)&&
                decoded.Faces.SequenceEqual(links)&&decoded.SourceRoot==reference.Root);
            var (radial,angle)=Audit(decoded,reference,reportTrim:true);
            Check(decoded.Mesh.TriangleCount==(profile.MaximumFacetNormalDeviationRadians.HasValue?117648:99224));
            Console.WriteLine(FormattableString.Invariant($"MESH_V2_SPHERE_SAMPLE_PASS explicit={(profile.MaximumFacetNormalDeviationRadians.HasValue?1:0)} triangles={decoded.Mesh.TriangleCount} bytes={payload.Length} radial_mm={radial:R} facet_rad={angle:R}"));
            positive++;
            if(profile.MaximumFacetNormalDeviationRadians.HasValue)continue;
            void Reject(string reason,Action action)
            {
                try{action();}
                catch(InvalidDataException ex) when(ex.Message==reason)
                {
                    negative++;Console.WriteLine($"MESH_V2_SPHERE_REJECTION_PASS case={negative} code={reason}");return;
                }
                throw new InvalidOperationException("V2_SPHERE_EXPECTED_REJECTION_"+reason);
            }
            // Cross-family headers, decoders and provenance must fail even with otherwise valid bytes.
            var cylinder=ExpectedParametricMeshRequest.Create(expected.Id,source,BoundedMeshPayload.MaxBytes,profile);
            Reject("V2_REQUEST_OPERATION",()=>ParametricMeshEnvelopes.ReadRequest(new MemoryStream(request),new MemoryStream(source),cylinder));
            Reject("V2_RESULT_OPERATION",()=>ParametricMeshEnvelopes.ReadResult(new MemoryStream(ParametricMeshEnvelopes.EncodeSuccess(expected,payload)),new MemoryStream(payload),cylinder,0,true,true,false));
            Reject("V2_MESH_OPERATION",()=>ParametricCylinderPayload.Decode(Wrap(payload),expected,reference.Root,ids));
            Reject("V2_MESH_PROVENANCE",()=>ParametricCylinderPayload.EncodeSphere(expected,mesh,
                new(ParametricMeshProvenance.PrototypeProducerId,"1",profile,0.01),reference.Root,links,reference));
            byte[] changedSource=source.ToArray();changedSource[0]^=1;
            var wrongSource=ExpectedParametricMeshRequest.CreateSphere(expected.Id,changedSource,BoundedMeshPayload.MaxBytes,profile);
            Reject("V2_MESH_SPHERE_SOURCE",()=>ParametricCylinderPayload.DecodeSphere(new(wrongSource,payload),wrongSource,reference.Root,ids));
            byte[] enc=profile.EncodeCanonical();int offset=payload.AsSpan().IndexOf(enc);
            Check(offset>=4);
            byte[] count=payload.ToArray();BinaryPrimitives.WriteInt32LittleEndian(count.AsSpan(offset+enc.Length),MeshSnapshot.DensePrototypeMaxPositions+1);
            Reject("V2_MESH_COUNTS",()=>Read(count));
            var mismatch=payload.ToArray();new ParametricMeshProfile(60,0.01).EncodeCanonical().CopyTo(mismatch,offset);
            Reject("V2_MESH_PROFILE_MISMATCH",()=>Read(mismatch));
            Reject("V2_MESH_TRAILING",()=>Read(payload.Concat(new byte[]{0}).ToArray()));
            int curvedOrdinal=Array.FindIndex(decoded.Inspection.ToArray(),x=>x.ActualRadiusMillimetres.HasValue);
            Check(curvedOrdinal>=0);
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
            Check(sourceOrdinals.Length==2);
            var indices=mesh.TriangleIndices.ToArray();
            var associations=mesh.FaceIndices.ToArray();
            var positions=mesh.Positions.ToArray();
            var normals=mesh.Normals.ToArray();
            DecodedParametricSphere Geometry(MeshPoint[] p,int[] ix,int[] f)
            {
                var changed=MeshSnapshot.CreateDensePrototype(mesh.Revision,mesh.Unit,mesh.Frame,p,ix,normals,f);
                return Read(ParametricCylinderPayload.EncodeSphere(expected,changed,declaration,producerReference.Root,links,producerReference));
            }
            var swapped=associations.Select(f=>f==sourceOrdinals[0]?sourceOrdinals[1]:f==sourceOrdinals[1]?sourceOrdinals[0]:f).ToArray();
            Reject("V2_TRIM_VERTEX",()=>Audit(Geometry(positions,indices,swapped),reference));
            Reject("V2_TRIM_TOPOLOGY",()=>Audit(Geometry(positions,indices[3..],associations[1..]),reference));
            Reject("V2_TRIM_TOPOLOGY",()=>Audit(Geometry(positions,indices.Concat(indices.Take(3)).ToArray(),
                associations.Append(associations[0]).ToArray()),reference));
            var reversed=indices.ToArray();(reversed[1],reversed[2])=(reversed[2],reversed[1]);
            Reject("V2_TRIM_ORIENTATION",()=>Audit(Geometry(positions,reversed,associations),reference));
            var cap=ExpectedParametricMeshRequest.CreateSphere(expected.Id,source,1,profile);
            Reject("V2_RESULT_LENGTH",()=>ParametricMeshEnvelopes.EncodeSuccess(cap,payload));
            // Existing cylinder staging remains incapable of dispatching operation 3.
            string dir=Directory.CreateTempSubdirectory("mpc-sphere-op-").FullName;
            try
            {
                File.WriteAllBytes(Path.Combine(dir,ParametricWorkerStaging.HeaderName),request);
                File.WriteAllBytes(Path.Combine(dir,ParametricWorkerStaging.SourceName),source);
                Reject("V2_STAGE_VERSION",()=>ParametricWorkerStaging.Read(dir));
            }
            finally{Directory.Delete(dir,true);}
        }
        Check(positive==2&&negative==16);
        Console.WriteLine($"MESH_V2_SPHERE_PAYLOAD_PASS positive={positive} negative={negative}");
    }

    internal static (double Radial,double Angle) Audit(DecodedParametricSphere decoded,StepCanonicalGeometryPreview reference,bool reportTrim=false)
    {
        ParametricCylinderPayload.VerifyInspection(reference,decoded.Faces,decoded.Declaration.RequestedProfile,decoded.Inspection);
        IndependentTrimCoverage.Verify(decoded.Mesh,reference,decoded.Faces,decoded.Declaration.MaximumChordalDeviationMillimetres,reportTrim);
        var radius=reference.SourceFaces.Values.Select(f=>f.Surface).OfType<Sphere3D>().First().Radius;
        var profile=decoded.Declaration.RequestedProfile;
        var plan=new ParametricGeometryTolerance(profile).PlanCircularSection(radius);
        Check(decoded.Declaration.MaximumChordalDeviationMillimetres==plan.LocalChordBudgetMillimetres);
        double radial=0,angle=0;
        for(int i=0;i<decoded.Mesh.TriangleCount;i++)
        {
            var m=decoded.Mesh;
            var face=reference.SourceFaces[decoded.Faces[m.FaceIndices[i]].SourceFaceId];
            if(face.Surface is not Sphere3D sphere)throw new InvalidOperationException("V2_SPHERE_FACE");
            var center=new MeshPoint(sphere.Center.X,sphere.Center.Y,sphere.Center.Z);
            int ai=m.TriangleIndices[3*i],bi=m.TriangleIndices[3*i+1],ci=m.TriangleIndices[3*i+2];
            var a=m.Positions[ai];var b=m.Positions[bi];var c=m.Positions[ci];
            var facet=Unit(Cross(Sub(b,a),Sub(c,a)));
            radial=Math.Max(radial,Oracle.Sphere(a,b,c,center,sphere.Radius).Maximum);
            Vertex(ai);Vertex(bi);Vertex(ci);
            void Vertex(int ix)
            {
                var analytic=Unit(Sub(m.Positions[ix],center));var normal=m.Normals[ix];
                Check(Dot(facet,analytic)>0&&Between(normal,analytic)<=1e-6&&Math.Abs(Dot(normal,normal)-1)<1e-10);
                angle=Math.Max(angle,Between(facet,analytic));
            }
        }
        Check(radial<=plan.LocalChordBudgetMillimetres);
        if(profile.MaximumFacetNormalDeviationRadians is double limit)Check(angle<=limit);
        return (radial,angle);
    }

    private static void Check(bool condition){if(!condition)throw new InvalidOperationException("V2_SPHERE_ASSERTION");}
    private static double Dot(MeshPoint a,MeshPoint b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static MeshPoint Sub(MeshPoint a,MeshPoint b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a,MeshPoint b)=>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Length(MeshPoint p)=>Math.Sqrt(Dot(p,p));
    private static MeshPoint Unit(MeshPoint p){double n=Length(p);Check(n>0&&double.IsFinite(n));return new(p.X/n,p.Y/n,p.Z/n);}
    private static double Between(MeshPoint a,MeshPoint b)=>Math.Atan2(Length(Cross(a,b)),Dot(a,b));
}
