using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;

internal static partial class Program
{
    private static void ParametricManagedWorkerSmoke(string cylinderPath,string prismPath)
    {
        Require(OperatingSystem.IsWindows()&&Environment.Is64BitProcess,"V2_WORKER_PLATFORM");
        string executable=Path.Combine(AppContext.BaseDirectory,"worker","MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable),"V2_WORKER_APPHOST");
        byte[] cylinder=File.ReadAllBytes(cylinderPath),prism=File.ReadAllBytes(prismPath);
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(cylinder).Geometry
            ??throw new InvalidOperationException("V2_WORKER_REFERENCE");
        Require(reference.Fingerprint==StepMeshPreviewService.ReviewedCylinderSourceFingerprint,"V2_WORKER_SOURCE");
        string[] sourceIds=reference.SourceFaces.Keys.ToArray();
        Case("absent",cylinder,new(2,0.01),632,0);
        Case("explicit",cylinder,new(2,0.01,Math.PI/360),1448,0);
        Case("corrupt",cylinder,new(2,0.01),0,2,corrupt:true);
        Case("payload-cap",cylinder,new(2,0.01),0,3,budget:1);
        Case("segment-cap",cylinder,new(2,0.01,Math.PI/1800),0,3);
        Case("unsupported",prism,new(2,0.01),0,4);
        Console.WriteLine("MESH_V2_MANAGED_WORKER_PASS success=2 failed=4 terminal=6 cleanup=6 readmission=6");

        void Case(string label,byte[] source,ParametricMeshProfile profile,int triangles,uint expectedExit,
            bool corrupt=false,int budget=BoundedMeshPayload.MaxBytes)
        {
            string dir=Directory.CreateTempSubdirectory("mpc-v2-managed-worker-").FullName;
            bool cleanupAllowed=true;
            try
            {
                var expected=ParametricWorkerStaging.Stage(dir,source,Guid.NewGuid(),budget,profile);
                if(corrupt)
                {
                    byte[] changed=source.ToArray();changed[0]^=1;
                    File.WriteAllBytes(Path.Combine(dir,ParametricWorkerStaging.SourceName),changed);
                }
                Require(!dir.Contains('"')&&!dir.EndsWith('\\'),"V2_WORKER_ARGUMENT");
                cleanupAllowed=false;
                var observed=WorkerLifecycle.Run(AdmissionKey,executable,"\""+dir+"\" "+ParametricWorkerStaging.Mode,
                    TimeSpan.FromSeconds(30),CancellationToken.None,captureResources:true);
                cleanupAllowed=true; // only after qualified lease terminal cleanup returns
                Require(observed.Outcome==WorkerOutcome.Completed&&observed.Pid.HasValue&&
                    observed.Pid.Value!=Environment.ProcessId&&observed.ExitCode==expectedExit,"V2_WORKER_TERMINAL");
                var resources=observed.Resources??throw new InvalidOperationException("V2_WORKER_RESOURCE");
                WorkerMemoryPolicy.RequireAccepted(resources);
                string header=Path.Combine(dir,ParametricWorkerStaging.ResultName);
                string payload=Path.Combine(dir,ParametricWorkerStaging.PayloadName);
                if(expectedExit!=0)
                    Require(!File.Exists(header)&&!File.Exists(payload),"V2_WORKER_FAILED_PUBLICATION");
                else
                {
                    using var h=File.OpenRead(header);
                    using var p=File.OpenRead(payload);
                    var opaque=ParametricMeshEnvelopes.ReadResult(h,p,expected,0,true,true,false);
                    var decoded=ParametricCylinderPayload.Decode(opaque,expected,reference.Root,sourceIds);
                    Require(decoded.Mesh.TriangleCount==triangles,"V2_WORKER_TRIANGLES");
                    // Independently compare the declared plan against caller-owned reference.
                    var cylinderSurface=reference.SourceFaces.Values.Select(f=>f.Surface).OfType<Cylinder3D>().First();
                    var plan=new ParametricGeometryTolerance(profile).PlanCircularSection(cylinderSurface.Radius);
                    Require(decoded.Declaration.MaximumChordalDeviationMillimetres==plan.LocalChordBudgetMillimetres,"V2_WORKER_CHORD_PLAN");
                    var (radial,angle)=ParametricCylinderPayloadAssertions.Audit(decoded,reference);
                    h.Position=0;
                    byte[] resultHeader=new byte[ParametricMeshEnvelopes.ResultSize];
                    h.ReadExactly(resultHeader);
                    byte[] requestHeader=ParametricMeshEnvelopes.EncodeRequest(expected);
                    ParametricEvidenceBundle.VerifyAndPersist(label,expected,source,requestHeader,resultHeader,
                        opaque.Bytes,decoded,radial,angle,observed.ElapsedMilliseconds,resources);
                    // Actual captured bytes and parent-owned expectation bind this observation.
                    string payloadHash=Convert.ToHexString(SHA256.HashData(opaque.Bytes));
                    string requestHash=Convert.ToHexString(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(expected)));
                    Console.WriteLine(FormattableString.Invariant($"MESH_V2_WORKER_EVIDENCE case={label} request={expected.Id:N} request_sha256={requestHash} source_sha256={expected.SourceSha256} profile_sha256={profile.ProfileSha256} payload_sha256={payloadHash} content_sha256={decoded.MeshContentSha256} revision={decoded.Mesh.Revision:N} triangles={triangles} bytes={opaque.Bytes.Length} radial_mm={radial:R} facet_rad={angle:R} elapsed_ms={observed.ElapsedMilliseconds} resident_peak={resources.ResidentPeakBytes} process_commit_peak={resources.ProcessCommitPeakBytes} job_commit_peak={resources.JobCommitPeakBytes} commit_limit={resources.JobCommitLimitBytes}"));
                }
                ProveReadmission();
                Console.WriteLine($"MESH_V2_WORKER_CASE_PASS case={label} exit={expectedExit} triangles={triangles} terminal=1 readmission=1");
            }
            finally
            {
                if(cleanupAllowed)
                {
                    foreach(string name in new[]{ParametricWorkerStaging.HeaderName,ParametricWorkerStaging.SourceName,
                        ParametricWorkerStaging.ResultName,ParametricWorkerStaging.PayloadName})
                        File.Delete(Path.Combine(dir,name));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir),"V2_WORKER_STAGING_LEAK");
                }
            }
        }
    }
}
