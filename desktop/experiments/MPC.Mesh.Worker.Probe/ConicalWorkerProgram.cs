using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;

// Explicit operation 4 only. The parent, not this process, certifies geometric quality.
internal static class ConicalWorkerProgram
{
    internal static int Run(string directory)
    {
        ParametricDiagnosticBinding? binding=null;
        bool reading=true;
        try
        {
            var input=ParametricWorkerStaging.ReadConeDiagnosed(directory,out binding);
            reading=false;
            var r=ReviewedConicalReferences.Find(input.Request.SourceSha256);
            if(r is null)return Fail(ParametricDiagnosticCode.UnsupportedGeometry);
            var g=StepCanonicalGeometryPreviewService.ImportCaptured(input.SourceBytes).Geometry;
            if(g is null||g.Fingerprint!=r.SourceSha256||g.Root!=r.Root||g.SourceFaces.Count!=5||
                !r.Faces.All(f=>g.SourceFaces.ContainsKey(f.SourceId)))return Fail(ParametricDiagnosticCode.ImportRejected);
            var produced=CanonicalConicalSolidTessellator.Create(g.Assembly.Solid,Guid.NewGuid(),input.Request.Profile,default);
            var raw=produced.Mesh;
            if(raw.Unit!=MeshLengthUnit.UnitlessSynthetic||raw.Provenance is not null)return Fail(ParametricDiagnosticCode.InternalFailure);
            var ids=r.Faces.Select(x=>g.SourceFaces[x.SourceId].Id).ToArray();
            int[] role=produced.CanonicalFaceIds.Select(id=>Array.IndexOf(ids,id)).ToArray();
            if(role.Length!=5||role.Any(i=>i<0)||role.Distinct().Count()!=5)return Fail(ParametricDiagnosticCode.ImportRejected);
            var mesh=new MeshSnapshot(raw.Revision,MeshLengthUnit.Millimetre,raw.Frame,raw.Positions.ToArray(),
                raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.Select(i=>role[i]).ToArray());
            ParametricWorkerStaging.WriteSuccess(directory,input.Request,ConicalMeshPayload.Encode(input.Request,mesh));
            return 0;
        }
        catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
        catch(InvalidDataException) when(reading){return Fail(binding is not null&&binding.Operation!=4?ParametricDiagnosticCode.ModeMismatch:ParametricDiagnosticCode.InvalidSource);}
        catch(IOException) when(reading){return Fail(ParametricDiagnosticCode.InvalidSource);}
        catch(ArgumentException ex) when(ex.Message=="CONE_SEGMENT_LIMIT"){return Fail(ParametricDiagnosticCode.SegmentLimit);}
        catch(ArgumentException){return Fail(ParametricDiagnosticCode.QualityRejected);}
        catch(InvalidDataException ex) when(ex.Message=="CONE_WIRE_LENGTH"){return Fail(ParametricDiagnosticCode.PayloadLimit);}
        catch(Exception){return Fail(ParametricDiagnosticCode.InternalFailure);}

        int Fail(ParametricDiagnosticCode code)
        {
            if(binding is not null)
            {
                try{ParametricWorkerStaging.WriteFailure(directory,binding,code);}
                catch(OutOfMemoryException){return WorkerMemoryFaultProbe.ManagedDenied;}
                catch(IOException){}
                catch(UnauthorizedAccessException){}
            }
            return ParametricFailureEnvelope.ExitFor(code);
        }
    }
}
