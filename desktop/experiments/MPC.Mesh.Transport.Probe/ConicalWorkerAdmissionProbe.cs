using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;

internal static partial class Program
{
    // Guard the real, normally built Worker before adding any conical producer/admission.
    private static void ConicalWorkerAdmissionSmoke()
    {
        Require(OperatingSystem.IsWindows()&&Environment.Is64BitProcess,"V2_CONE_WORKER_PLATFORM");
        string executable=Path.Combine(AppContext.BaseDirectory,"worker","MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable),"V2_CONE_WORKER_APPHOST");
        const string hash="56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2";
        byte[] source=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","RU-QuarterCone.step"));
        Require(source.Length==4005&&Convert.ToHexString(SHA256.HashData(source))==hash,"V2_CONE_SOURCE");
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry
            ??throw new InvalidOperationException("V2_CONE_REFERENCE");
        Require(reference.Fingerprint==hash&&reference.Root=="#1000"&&reference.SourceFaces.Count==5&&
            reference.SourceFaces.TryGetValue("#805",out var face)&&face.Surface is Cone3D&&
            ReviewedCylinderReferences.Find(hash) is null,"V2_CONE_REFERENCE");
        foreach(bool sphere in new[]{false,true})
        {
            int operation=sphere?3:2;
            string dir=Directory.CreateTempSubdirectory("mpc-v2-cone-refusal-").FullName;
            bool cleanupAllowed=true;
            try
            {
                var profile=new ParametricMeshProfile(2,0.01);
                var expected=sphere
                    ?ParametricWorkerStaging.StageSphere(dir,source,Guid.NewGuid(),BoundedMeshPayload.MaxBytes,profile)
                    :ParametricWorkerStaging.Stage(dir,source,Guid.NewGuid(),BoundedMeshPayload.MaxBytes,profile);
                Require(expected.Operation==operation&&expected.SourceSha256==hash,"V2_CONE_REQUEST");
                Require(!dir.Contains('"')&&!dir.EndsWith('\\'),"V2_CONE_ARGUMENT");
                string mode=sphere?ParametricWorkerStaging.SphereMode:ParametricWorkerStaging.Mode;
                cleanupAllowed=false;
                var observed=WorkerLifecycle.Run(AdmissionKey,executable,"\""+dir+"\" "+mode,
                    TimeSpan.FromSeconds(30),CancellationToken.None,captureResources:true);
                cleanupAllowed=true;
                Require(observed.Outcome==WorkerOutcome.Completed&&observed.Pid.HasValue&&
                    observed.Pid.Value!=Environment.ProcessId&&observed.ExitCode==4,"V2_CONE_TERMINAL");
                WorkerMemoryPolicy.RequireAccepted(observed.Resources??throw new InvalidOperationException("V2_CONE_RESOURCE"));
                string header=Path.Combine(dir,ParametricWorkerStaging.ResultName);
                string payload=Path.Combine(dir,ParametricWorkerStaging.PayloadName);
                Require(!File.Exists(header)&&!File.Exists(payload),"V2_CONE_PUBLICATION");
                using(var d=File.OpenRead(Path.Combine(dir,ParametricFailureEnvelope.FileName)))
                {
                    var code=ParametricFailureEnvelope.Read(d,expected,observed.ExitCode.GetValueOrDefault(),
                        observed.Outcome==WorkerOutcome.Completed,true,false,File.Exists(header),File.Exists(payload));
                    Require(code==ParametricDiagnosticCode.UnsupportedGeometry,"V2_CONE_DIAGNOSTIC");
                }
                ProveReadmission();
            }
            finally
            {
                // Preserve staging if process terminal cleanup has not qualified.
                if(cleanupAllowed)
                {
                    foreach(string name in new[]{ParametricWorkerStaging.HeaderName,ParametricWorkerStaging.SourceName,
                        ParametricWorkerStaging.ResultName,ParametricWorkerStaging.PayloadName,ParametricFailureEnvelope.FileName})
                        File.Delete(Path.Combine(dir,name));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir),"V2_CONE_STAGING_LEAK");
                }
            }
            // Published only after request-bound refusal, terminal proof, readmission and cleanup.
            Console.WriteLine($"MESH_V2_CONICAL_ADMISSION_REJECT_PASS operation={operation} source_sha256={hash} exit=4 diagnostic=UnsupportedGeometry unpublished=1 terminal=1 readmission=1 cleanup=1");
        }
    }
}
