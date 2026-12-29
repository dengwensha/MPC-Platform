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
        byte[] oblique=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","T003_OBLIQUE_R50.step"));
        Require(ReviewedCylinderReferences.Find(Convert.ToHexString(SHA256.HashData(oblique)))?.Producer=="oriented","V2_OBLIQUE_SOURCE");
        string? baselineContent=null,obliqueBaselineContent=null;
        Case("absent",cylinder,new(2,0.01),632,0);
        Case("below",cylinder,new(60,0.01),632,0);
        Case("explicit",cylinder,new(2,0.01,Math.PI/360),1448,0);
        Case("corrupt",cylinder,new(2,0.01),0,2,corrupt:true);
        Case("malformed-header",cylinder,new(2,0.01),0,2,malformed:true);
        Case("payload-cap",cylinder,new(2,0.01),0,3,budget:1);
        Case("segment-cap",cylinder,new(2,0.01,Math.PI/1800),0,3);
        Case("unsupported",prism,new(2,0.01),0,4);
        Case("oblique-absent",oblique,new(2,0.01),632,0);
        Case("oblique-below",oblique,new(60,0.01),632,0);
        Case("oblique-explicit",oblique,new(2,0.01,Math.PI/360),1448,0);
        Case("oblique-payload-cap",oblique,new(2,0.01),0,3,budget:1);
        Case("oblique-segment-cap",oblique,new(2,0.01,Math.PI/1800),0,3);
        // Syntactically identical STEP with a trailing LF is not the reviewed byte identity.
        byte[] unreviewed=oblique.Concat(new byte[]{10}).ToArray();
        Case("unsupported-oblique-unreviewed",unreviewed,new(2,0.01),0,4);
        // A valid but unauthorized sidecar would admit these same bytes if trusted.
        // The real Worker must ignore the sidecar and reject the unreviewed source.
        Case("unsupported-external-manifest",unreviewed,new(2,0.01),0,4,externalManifest:true);
        Console.WriteLine("MESH_V2_MANAGED_WORKER_PASS success=6 failed=9 terminal=15 cleanup=15 readmission=15");

        void Case(string label,byte[] source,ParametricMeshProfile profile,int triangles,uint expectedExit,
            bool corrupt=false,int budget=BoundedMeshPayload.MaxBytes,bool malformed=false,bool externalManifest=false)
        {
            string dir=Directory.CreateTempSubdirectory("mpc-v2-managed-worker-").FullName;
            bool cleanupAllowed=true;
            try
            {
                var expected=ParametricWorkerStaging.Stage(dir,source,Guid.NewGuid(),budget,profile);
                if(externalManifest)
                {
                    using var resource=typeof(ReviewedCylinderReferences).Assembly.GetManifestResourceStream(ReviewedCylinderReferences.ResourceName)
                        ??throw new InvalidOperationException("V2_REFERENCE_RESOURCE");
                    using var reader=new StreamReader(resource);
                    string original=Convert.ToHexString(SHA256.HashData(oblique));
                    byte[] fake=System.Text.Encoding.UTF8.GetBytes(reader.ReadToEnd().Replace(original,expected.SourceSha256,StringComparison.Ordinal));
                    Require(ReviewedCylinderReferences.Read(fake).TryGetValue(expected.SourceSha256,out var entry)&&
                        entry.Producer=="oriented"&&ReviewedCylinderReferences.Find(expected.SourceSha256) is null,
                        "V2_EXTERNAL_MANIFEST_CONTROL");
                    File.WriteAllBytes(Path.Combine(dir,"cylinders.v1.json"),fake);
                }
                if(corrupt)
                {
                    byte[] changed=source.ToArray();changed[0]^=1;
                    File.WriteAllBytes(Path.Combine(dir,ParametricWorkerStaging.SourceName),changed);
                }
                if(malformed)
                {
                    string requestPath=Path.Combine(dir,ParametricWorkerStaging.HeaderName);
                    byte[] altered=File.ReadAllBytes(requestPath);altered[0]^=1;File.WriteAllBytes(requestPath,altered);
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
                string diagnostic=Path.Combine(dir,ParametricFailureEnvelope.FileName);
                if(expectedExit!=0)
                {
                    Require(!File.Exists(header)&&!File.Exists(payload),"V2_WORKER_FAILED_PUBLICATION");
                    if(malformed)
                    {
                        Require(!File.Exists(diagnostic)&&ParametricFailureEnvelope.ClassifyMissing(
                            observed.ExitCode.GetValueOrDefault(),true,true,false,false,false)==MissingDiagnosticCode.UnboundFailure,
                            "V2_DIAG_UNBOUND");
                        Console.WriteLine("MESH_V2_WORKER_UNBOUND_PASS case=malformed-header");
                    }
                    else
                    {
                        using var d=File.OpenRead(diagnostic);
                        var code=ParametricFailureEnvelope.Read(d,expected,observed.ExitCode.GetValueOrDefault(),
                            observed.Outcome==WorkerOutcome.Completed,true,false,File.Exists(header),File.Exists(payload));
                        var wanted=label switch
                        {
                            "corrupt"=>ParametricDiagnosticCode.InvalidSource,
                            "payload-cap" or "oblique-payload-cap"=>ParametricDiagnosticCode.PayloadLimit,
                            "segment-cap" or "oblique-segment-cap"=>ParametricDiagnosticCode.SegmentLimit,
                            "unsupported" or "unsupported-oblique-unreviewed" or "unsupported-external-manifest"=>ParametricDiagnosticCode.UnsupportedGeometry,
                            _=>throw new InvalidOperationException("V2_DIAG_CASE")
                        };
                        Require(code==wanted,"V2_DIAG_WORKER_CODE");
                        Console.WriteLine($"MESH_V2_WORKER_DIAGNOSTIC_PASS operation={expected.Operation} case={label} code={code} exit={observed.ExitCode}");
                        if(externalManifest)
                            Console.WriteLine($"MESH_V2_EXTERNAL_MANIFEST_REJECT_PASS source_sha256={expected.SourceSha256} valid_sidecar=1 unpublished=1");
                    }
                }
                else
                {
                    Require(!File.Exists(diagnostic),"V2_DIAG_SUCCESS_CONFLICT");
                    using var h=File.OpenRead(header);
                    using var p=File.OpenRead(payload);
                    var opaque=ParametricMeshEnvelopes.ReadResult(h,p,expected,0,true,true,false);
                    bool isOblique=ReviewedCylinderReferences.Find(expected.SourceSha256)?.Producer=="oriented";
                    // Caller-owned separate import of the exact staged bytes; never use the Worker's canonical GUIDs.
                    var caseReference=isOblique?
                        StepCanonicalGeometryPreviewService.ImportCaptured(source).Geometry??throw new InvalidOperationException("V2_OBLIQUE_REFERENCE"):
                        reference;
                    var decoded=ParametricCylinderPayload.Decode(opaque,expected,caseReference.Root,
                        isOblique?caseReference.SourceFaces.Keys.ToArray():sourceIds);
                    Require(decoded.Mesh.TriangleCount==triangles,"V2_WORKER_TRIANGLES");
                    // Independently compare the declared plan against caller-owned reference.
                    var cylinderSurface=caseReference.SourceFaces.Values.Select(f=>f.Surface).OfType<Cylinder3D>().First();
                    var plan=new ParametricGeometryTolerance(profile).PlanCircularSection(cylinderSurface.Radius);
                    Require(decoded.Declaration.MaximumChordalDeviationMillimetres==plan.LocalChordBudgetMillimetres,"V2_WORKER_CHORD_PLAN");
                    var (radial,angle)=ParametricCylinderPayloadAssertions.Audit(decoded,caseReference,reportTrim:isOblique);
                    if(label=="oblique-absent")obliqueBaselineContent=decoded.MeshContentSha256;
                    if(label=="oblique-below")
                    {
                        Require(decoded.MeshContentSha256==obliqueBaselineContent&&
                            decoded.Inspection.Count(x=>x.ActualRadiusMillimetres==50&&x.BelowSelectedMachinableRadius)==2&&
                            decoded.Inspection.Count(x=>x.ActualRadiusMillimetres is null&&!x.BelowSelectedMachinableRadius)==2,
                            "V2_OBLIQUE_INSPECTION_THRESHOLD");
                        Console.WriteLine("MESH_V2_OBLIQUE_RADIUS_INSPECTION_PASS threshold_mm=60 actual_mm=50 below=2 planar_na=2 unchanged=1");
                    }
                    if(label=="absent")baselineContent=decoded.MeshContentSha256;
                    if(label=="below")
                    {
                        Require(decoded.MeshContentSha256==baselineContent&&decoded.Inspection.Count==4&&
                            decoded.Inspection.Count(x=>x.ActualRadiusMillimetres==50&&x.BelowSelectedMachinableRadius)==2&&
                            decoded.Inspection.Count(x=>x.ActualRadiusMillimetres is null&&!x.BelowSelectedMachinableRadius)==2,
                            "V2_WORKER_INSPECTION_THRESHOLD");
                        Console.WriteLine("MESH_V2_RADIUS_INSPECTION_PASS threshold_mm=60 actual_mm=50 below=2 planar_na=2 unchanged=1");
                    }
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
                        ParametricWorkerStaging.ResultName,ParametricWorkerStaging.PayloadName,ParametricFailureEnvelope.FileName})
                        File.Delete(Path.Combine(dir,name));
                    if(externalManifest)File.Delete(Path.Combine(dir,"cylinders.v1.json"));
                    Directory.Delete(dir);
                    Require(!Directory.Exists(dir),"V2_WORKER_STAGING_LEAK");
                }
            }
        }
    }
}
