using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;

// Separate opt-in headless mode, exact embedded reviewed cylinder references only.
// Failure is a nonzero process exit, optional bound diagnostic, and no success publication.
internal static class ParametricWorkerProgram
{
    public static int Run(string directory)
    {
        ParametricDiagnosticBinding? binding=null;
        bool reading=true;
        try
        {
            var input=ParametricWorkerStaging.ReadDiagnosed(directory,false,out binding);
            reading=false;
            // ReadDiagnosed already binds the exact captured bytes to the request SHA.
            // Only the assembly-embedded reviewed registry may select a producer;
            // no source/staging path or caller-provided manifest is consulted.
            var reviewed=ReviewedCylinderReferences.Find(input.Request.SourceSha256);
            if(reviewed is null)return Fail(directory,binding,ParametricDiagnosticCode.UnsupportedGeometry);
            var reference=StepCanonicalGeometryPreviewService.ImportCaptured(input.SourceBytes).Geometry;
            if(reference is null||reference.Fingerprint!=reviewed.SourceSha256||reference.Root!=reviewed.Root||
                reference.SourceFaces.Count!=reviewed.Faces.Count||reviewed.Faces.Any(f=>!reference.SourceFaces.ContainsKey(f.SourceId)))
                return Fail(directory,binding,ParametricDiagnosticCode.ImportRejected);
            var tolerance=new ParametricGeometryTolerance(input.Request.Profile);
            var produced=reviewed.Producer switch
            {
                "oriented"=>CanonicalCylinderSolidTessellator.CreateOrientedParametric(reference.Assembly.Solid,Guid.NewGuid(),tolerance,default),
                "legacy-z"=>CanonicalCylinderSolidTessellator.CreateParametric(reference.Assembly.Solid,Guid.NewGuid(),tolerance,default),
                _=>throw new InvalidDataException("REFERENCE_MANIFEST_PRODUCER")
            };
            var raw=produced.Result.Mesh;
            if(raw.Unit!=MeshLengthUnit.UnitlessSynthetic||raw.Provenance is not null)return Fail(directory,binding,ParametricDiagnosticCode.InternalFailure);
            var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
                raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
            var reverse=reference.SourceFaces.ToDictionary(x=>x.Value.Id,x=>x.Key);
            var links=produced.Result.CanonicalFaceIds.Select((id,i)=>new StepMeshFaceLink(i,id,reverse[id])).ToArray();
            var declaration=new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,
                ParametricMeshProvenance.PrototypeProducerVersion,input.Request.Profile,produced.Tolerance.LocalChordBudgetMillimetres);
            byte[] payload=ParametricCylinderPayload.Encode(input.Request,mesh,declaration,reference.Root,links,reference);
            ParametricWorkerStaging.WriteSuccess(directory,input.Request,payload);
            return 0;
        }
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
        catch(InvalidDataException) when(reading)
        {return Fail(directory,binding,binding is not null&&binding.Operation!=2?ParametricDiagnosticCode.ModeMismatch:ParametricDiagnosticCode.InvalidSource);}
        catch(IOException) when(reading){return Fail(directory,binding,ParametricDiagnosticCode.InvalidSource);}
        catch(ArgumentException ex) when(ex.Message=="ARC_SEGMENT_CAP")
        {return Fail(directory,binding,ParametricDiagnosticCode.SegmentLimit);}
        catch(ArgumentException ex) when(ex.Message is "ARC_ANGULAR_TOLERANCE" or "SPHERE_SOLID_ANGLE" or "SPHERE_SOLID_DEVIATION")
        {return Fail(directory,binding,ParametricDiagnosticCode.QualityRejected);}
        catch(InvalidDataException ex) when(ex.Message=="V2_MESH_LENGTH")
        {return Fail(directory,binding,ParametricDiagnosticCode.PayloadLimit);}
        catch(Exception){return Fail(directory,binding,ParametricDiagnosticCode.InternalFailure);}
    }
    // Separate explicit operation 3; existing cylinder route is unchanged.
    public static int RunSphere(string directory)
    {
        ParametricDiagnosticBinding? binding=null;
        bool reading=true;
        try
        {
            var input=ParametricWorkerStaging.ReadDiagnosed(directory,true,out binding);
            reading=false;
            if(input.Request.SourceSha256!=StepMeshPreviewService.ReviewedSphereSourceFingerprint)return Fail(directory,binding,ParametricDiagnosticCode.UnsupportedGeometry);
            var reference=StepCanonicalGeometryPreviewService.ImportCaptured(input.SourceBytes).Geometry;
            if(reference is null||reference.Fingerprint!=input.Request.SourceSha256)return Fail(directory,binding,ParametricDiagnosticCode.ImportRejected);
            var produced=CanonicalSphereSolidTessellator.CreateParametric(reference.Assembly.Solid,
                Guid.NewGuid(),new ParametricGeometryTolerance(input.Request.Profile),default);
            var raw=produced.Result.Mesh;
            if(raw.Unit!=MeshLengthUnit.UnitlessSynthetic||raw.Provenance is not null)return Fail(directory,binding,ParametricDiagnosticCode.InternalFailure);
            var mesh=MeshSnapshot.CreateDensePrototype(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,
                raw.Positions.ToArray(),raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
            var reverse=reference.SourceFaces.ToDictionary(x=>x.Value.Id,x=>x.Key);
            var links=produced.Result.CanonicalFaceIds.Select((id,i)=>new StepMeshFaceLink(i,id,reverse[id])).ToArray();
            var declaration=ParametricMeshProvenance.CreateSphere(ParametricMeshProvenance.SpherePrototypeProducerId,
                ParametricMeshProvenance.PrototypeProducerVersion,input.Request.Profile,produced.Tolerance.LocalChordBudgetMillimetres);
            byte[] payload=ParametricCylinderPayload.EncodeSphere(input.Request,mesh,declaration,reference.Root,links,reference);
            ParametricWorkerStaging.WriteSuccess(directory,input.Request,payload);
            return 0;
        }
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
        catch(InvalidDataException) when(reading)
        {return Fail(directory,binding,binding is not null&&binding.Operation!=3?ParametricDiagnosticCode.ModeMismatch:ParametricDiagnosticCode.InvalidSource);}
        catch(IOException) when(reading){return Fail(directory,binding,ParametricDiagnosticCode.InvalidSource);}
        catch(ArgumentException ex) when(ex.Message=="ARC_SEGMENT_CAP")
        {return Fail(directory,binding,ParametricDiagnosticCode.SegmentLimit);}
        catch(ArgumentException ex) when(ex.Message=="SPHERE_SOLID_CAP")
        {return Fail(directory,binding,ParametricDiagnosticCode.DenseLimit);}
        catch(ArgumentException ex) when(ex.Message is "ARC_ANGULAR_TOLERANCE" or "SPHERE_SOLID_ANGLE" or "SPHERE_SOLID_DEVIATION")
        {return Fail(directory,binding,ParametricDiagnosticCode.QualityRejected);}
        catch(InvalidDataException ex) when(ex.Message=="V2_MESH_LENGTH")
        {return Fail(directory,binding,ParametricDiagnosticCode.PayloadLimit);}
        catch(Exception){return Fail(directory,binding,ParametricDiagnosticCode.InternalFailure);}
    }

    // OOM never attempts diagnostic allocation. Other diagnostic I/O failures
    // preserve the nonzero exit; the parent will report an unbound failure.
    private static int Fail(string directory,ParametricDiagnosticBinding? binding,ParametricDiagnosticCode code)
    {
        int exit=ParametricFailureEnvelope.ExitFor(code);
        if(binding is null)return exit;
        try{ParametricWorkerStaging.WriteFailure(directory,binding,code);}
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
        catch(IOException){}
        catch(UnauthorizedAccessException){}
        return exit;
    }
}
