using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;

internal static partial class Program
{
    private static void ParametricSphereWorkerSmoke(string spherePath,string prismPath)
    {
        Require(OperatingSystem.IsWindows()&&Environment.Is64BitProcess,"V2_SPHERE_WORKER_PLATFORM");
        string executable=Path.Combine(AppContext.BaseDirectory,"worker","MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable),"V2_SPHERE_WORKER_APPHOST");
        byte[] sphere=Capture(spherePath),prism=Capture(prismPath);
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(sphere).Geometry
            ??throw new InvalidOperationException("V2_SPHERE_WORKER_REFERENCE");
        Require(reference.Fingerprint==StepMeshPreviewService.ReviewedSphereSourceFingerprint,"V2_SPHERE_WORKER_SOURCE");
        string[] sourceIds=reference.SourceFaces.Keys.ToArray();
        Case("absent",sphere,new(2,0.01),99224,0);
        Case("explicit",sphere,new(2,0.01,1.05*Math.PI/180),117648,0);
        Case("corrupt",sphere,new(2,0.01),0,2,corrupt:true);
        Case("payload-cap",sphere,new(2,0.01),0,3,budget:1);
        Case("dense-cap",sphere,new(2,0.01,0.9*Math.PI/180),0,3);
        Case("segment-cap",sphere,new(2,0.01,Math.PI/360),0,3);
        Case("unsupported",prism,new(2,0.01),0,4);
        Case("wrong-mode",sphere,new(2,0.01),0,2,wrongMode:true);
        Console.WriteLine("MESH_V2_SPHERE_WORKER_PASS success=2 failed=6 terminal=8 cleanup=8 readmission=8");

        void Case(string label,byte[] source,ParametricMeshProfile profile,int triangles,uint expectedExit,
            bool corrupt=false,int budget=BoundedMeshPayload.MaxBytes,bool wrongMode=false)
        {
            string dir=Directory.CreateTempSubdirectory("mpc-v2-sphere-worker-").FullName;
            bool cleanupAllowed=true;
            try
            {
                var expected=ParametricWorkerStaging.StageSphere(dir,source,Guid.NewGuid(),budget,profile);
                if(corrupt)
                {
                    byte[] changed=source.ToArray();changed[0]^=1;
                    File.WriteAllBytes(Path.Combine(dir,ParametricWorkerStaging.SourceName),changed);
                }
                Require(!dir.Contains('"')&&!dir.EndsWith('\\'),"V2_SPHERE_WORKER_ARGUMENT");
                cleanupAllowed=false;
                string mode=wrongMode?ParametricWorkerStaging.Mode:ParametricWorkerStaging.SphereMode;
                var observed=WorkerLifecycle.Run(AdmissionKey,executable,"\""+dir+"\" "+mode,
                    TimeSpan.FromSeconds(30),CancellationToken.None,captureResources:true);
                cleanupAllowed=true;
                Require(observed.Outcome==WorkerOutcome.Completed&&observed.Pid.HasValue&&
                    observed.Pid.Value!=Environment.ProcessId&&observed.ExitCode==expectedExit,"V2_SPHERE_WORKER_TERMINAL");
                var resources=observed.Resources??throw new InvalidOperationException("V2_SPHERE_WORKER_RESOURCE");
                WorkerMemoryPolicy.RequireAccepted(resources);
                string header=Path.Combine(dir,ParametricWorkerStaging.ResultName);
                string payload=Path.Combine(dir,ParametricWorkerStaging.PayloadName);
                string diagnostic=Path.Combine(dir,ParametricFailureEnvelope.FileName);
                if(expectedExit!=0)
                {
                    Require(!File.Exists(header)&&!File.Exists(payload),"V2_WORKER_FAILED_PUBLICATION");
                    {
                        using var d=File.OpenRead(diagnostic);
                        var code=ParametricFailureEnvelope.Read(d,expected,observed.ExitCode.GetValueOrDefault(),
                            observed.Outcome==WorkerOutcome.Completed,true,false,File.Exists(header),File.Exists(payload));
                        var wanted=label switch
                        {
                            "corrupt"=>ParametricDiagnosticCode.InvalidSource,
                            "payload-cap"=>ParametricDiagnosticCode.PayloadLimit,
                            "segment-cap"=>ParametricDiagnosticCode.SegmentLimit,
                            "dense-cap"=>ParametricDiagnosticCode.DenseLimit,
                            "wrong-mode"=>ParametricDiagnosticCode.ModeMismatch,
                            "unsupported"=>ParametricDiagnosticCode.UnsupportedGeometry,
                            _=>throw new InvalidOperationException("V2_DIAG_CASE")
                        };
                        Require(code==wanted,"V2_DIAG_WORKER_CODE");
                        Console.WriteLine($"MESH_V2_WORKER_DIAGNOSTIC_PASS operation={expected.Operation} case={label} code={code} exit={observed.ExitCode}");
                    }
                }
                else
                {
                    Require(!File.Exists(diagnostic),"V2_DIAG_SUCCESS_CONFLICT");
                    using var h=File.OpenRead(header);
                    using var p=File.OpenRead(payload);
                    var opaque=ParametricMeshEnvelopes.ReadResult(h,p,expected,0,true,true,false);
                    var decoded=ParametricCylinderPayload.DecodeSphere(opaque,expected,reference.Root,sourceIds);
                    Require(decoded.Mesh.TriangleCount==triangles,"V2_SPHERE_WORKER_TRIANGLES");
                    var (radial,angle)=ParametricSpherePayloadAssertions.Audit(decoded,reference);
                    h.Position=0;
                    byte[] resultHeader=new byte[ParametricMeshEnvelopes.ResultSize];
                    h.ReadExactly(resultHeader);
                    byte[] requestHeader=ParametricMeshEnvelopes.EncodeRequest(expected);
                    ParametricEvidenceBundle.VerifyAndPersistSphere(label,expected,source,requestHeader,resultHeader,
                        opaque.Bytes,decoded,radial,angle,observed.ElapsedMilliseconds,resources);
                    string payloadHash=Convert.ToHexString(SHA256.HashData(opaque.Bytes));
                    string requestHash=Convert.ToHexString(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(expected)));
                    Console.WriteLine(FormattableString.Invariant($"MESH_V2_SPHERE_WORKER_EVIDENCE case={label} request={expected.Id:N} request_sha256={requestHash} source_sha256={expected.SourceSha256} profile_sha256={profile.ProfileSha256} payload_sha256={payloadHash} content_sha256={decoded.MeshContentSha256} revision={decoded.Mesh.Revision:N} triangles={triangles} bytes={opaque.Bytes.Length} radial_mm={radial:R} facet_rad={angle:R} elapsed_ms={observed.ElapsedMilliseconds} resident_peak={resources.ResidentPeakBytes} process_commit_peak={resources.ProcessCommitPeakBytes} job_commit_peak={resources.JobCommitPeakBytes} commit_limit={resources.JobCommitLimitBytes}"));
                }
                ProveReadmission();
                Console.WriteLine($"MESH_V2_SPHERE_WORKER_CASE_PASS case={label} exit={expectedExit} triangles={triangles} terminal=1 readmission=1");
            }
            finally
            {
                // Never touch staging before terminal proof has returned.
                if(cleanupAllowed)
                {
                    foreach(string name in new[]{ParametricWorkerStaging.HeaderName,ParametricWorkerStaging.SourceName,
                        ParametricWorkerStaging.ResultName,ParametricWorkerStaging.PayloadName,ParametricFailureEnvelope.FileName})
                        File.Delete(Path.Combine(dir,name));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir),"V2_SPHERE_WORKER_STAGING_LEAK");
                }
            }
        }

        static byte[] Capture(string path)
        {
            using var file=File.OpenRead(path);
            Require(file.Length is >0 and <=MeshResultEnvelope.MaxSourceBytes,"V2_SPHERE_WORKER_SOURCE_SIZE");
            byte[] bytes=new byte[checked((int)file.Length)];file.ReadExactly(bytes);
            Require(file.ReadByte()==-1,"V2_SPHERE_WORKER_SOURCE_TRAILING");
            return bytes;
        }
    }
}
