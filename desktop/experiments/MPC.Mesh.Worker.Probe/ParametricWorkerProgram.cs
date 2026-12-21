using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;

// Separate opt-in headless mode, exact reviewed golden cylinder only.
// Failure is a nonzero process exit with no success publication.
internal static class ParametricWorkerProgram
{
    public static int Run(string directory)
    {
        try
        {
            var input=ParametricWorkerStaging.Read(directory);
            if(input.Request.SourceSha256!=StepMeshPreviewService.ReviewedCylinderSourceFingerprint)return 4;
            var reference=StepCanonicalGeometryPreviewService.ImportCaptured(input.SourceBytes).Geometry;
            if(reference is null||reference.Fingerprint!=input.Request.SourceSha256)return 4;
            var produced=CanonicalCylinderSolidTessellator.CreateParametric(reference.Assembly.Solid,
                Guid.NewGuid(),new ParametricGeometryTolerance(input.Request.Profile),default);
            var raw=produced.Result.Mesh;
            if(raw.Unit!=MeshLengthUnit.UnitlessSynthetic||raw.Provenance is not null)return 4;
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
        catch(ArgumentException ex) when(ex.Message=="ARC_SEGMENT_CAP"){return 3;}
        catch(InvalidDataException ex) when(ex.Message=="V2_MESH_LENGTH"){return 3;}
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
        // Outer WorkerProgram retains existing error mapping.
    }
    // Separate explicit operation 3; existing cylinder route is unchanged.
    public static int RunSphere(string directory)
    {
        try
        {
            var input=ParametricWorkerStaging.ReadSphere(directory);
            if(input.Request.SourceSha256!=StepMeshPreviewService.ReviewedSphereSourceFingerprint)return 4;
            var reference=StepCanonicalGeometryPreviewService.ImportCaptured(input.SourceBytes).Geometry;
            if(reference is null||reference.Fingerprint!=input.Request.SourceSha256)return 4;
            var produced=CanonicalSphereSolidTessellator.CreateParametric(reference.Assembly.Solid,
                Guid.NewGuid(),new ParametricGeometryTolerance(input.Request.Profile),default);
            var raw=produced.Result.Mesh;
            if(raw.Unit!=MeshLengthUnit.UnitlessSynthetic||raw.Provenance is not null)return 4;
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
        catch(ArgumentException ex) when(ex.Message is "ARC_SEGMENT_CAP" or "SPHERE_SOLID_CAP"){return 3;}
        catch(InvalidDataException ex) when(ex.Message=="V2_MESH_LENGTH"){return 3;}
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
    }

}
