using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;
using static MeshPayloadWriter;

// Separate controlled headless prototype. No supervisor or graphics reference.
internal static class WorkerProgram
{
    private const string ResultName = MeshResultEnvelope.ResultName;
    private const string PayloadName = MeshResultEnvelope.PayloadName;
    private static int Main(string[] args)
    {
        if (args.Length != 1 && args.Length != 2) return 4;
        string directory = args[0];
        try
        {
            if (!Environment.Is64BitProcess || !OperatingSystem.IsWindows()) return 4;
            if (args.Length == 2 && args[1] == ParametricWorkerStaging.Mode)
                return ParametricWorkerProgram.Run(directory);
            if (args.Length == 2 && args[1] == ParametricWorkerStaging.SphereMode)
                return ParametricWorkerProgram.RunSphere(directory);
            if (args.Length == 2 && args[1] == ParametricWorkerStaging.ConeMode)
                return ConicalWorkerProgram.Run(directory);
#if MPC_LIFECYCLE_FAULT_PROBE
            if (args.Length == 2 && args[1] == WorkerGeometryFaultProbe.Mode)
                return ParametricWorkerProgram.Run(directory, incorrectGeometry: true);
#endif
            var input = MeshRequestStaging.Read(directory);
#if MPC_LIFECYCLE_FAULT_PROBE
            if (args.Length == 2 && WorkerLifecycleFaultProbe.IsMode(args[1]))
                return WorkerLifecycleFaultProbe.Run(args[1], directory);
#endif
            // Explicit test-only CLI modes; never selected by STEP content.
            if (args.Length == 2) return WorkerMemoryFaultProbe.Run(args[1], directory);
            using var source = new MemoryStream(input.SourceBytes, writable: false);
            var result = StepMeshPreviewService.CreateViewerFromStream(source);
            byte[]? payload = null;
            MeshResultStatus status;
            if (result.Preview is { } preview)
            {
                if (preview.SourceSha256 != input.Request.SourceSha256) return 4;
                var sample = CreateSample(preview, input.Request.Id, StepMeshContentFingerprint.Compute(preview.Mesh));
                payload = WriteBinary(sample);
                if (payload.Length > input.Request.MaxPayloadBytes) return 3;
                status = MeshResultStatus.Success;
            }
            else
            {
                if (result.DiagnosticCode != "MESH_UNSUPPORTED_PLANAR_SOLID") return 4;
                status = MeshResultStatus.UnsupportedGeometry;
            }
            // Header is written last. Anything incomplete/nonzero must be rejected by parent.
            if (payload is not null) WriteNew(directory, PayloadName, payload);
            WriteNew(directory, ResultName, MeshResultEnvelope.Encode(input.Request, status, payload));
            return 0;
        }
        catch (OutOfMemoryException) when (args.Length == 1) { return WorkerMemoryFaultProbe.ManagedDenied; }
        catch (InvalidDataException) { return 2; }
        catch (Exception) { return 4; } // no raw paths or exception details in the protocol
    }

    private static void WriteNew(string dir, string name, byte[] bytes)
    {
        using var stream = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
    }

}
