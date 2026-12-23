using System.Security.Cryptography;
using MPC.Mesh.Contract;

internal static partial class Program
{
    private static void ConicalWorkerTransportSmoke()
    {
        string executable=Path.Combine(AppContext.BaseDirectory,"worker","MPC.Mesh.Worker.Probe.exe");
        Require(File.Exists(executable),"CONE_WORKER_APPHOST");
        var references=ReviewedConicalReferences.LoadEmbedded().Values.OrderBy(r=>r.File,StringComparer.Ordinal).ToArray();
        Require(references.Length==4,"CONE_WORKER_REFERENCES");
        foreach(var r in references)
        {
            byte[] source=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData",r.File));
            Require(Convert.ToHexString(SHA256.HashData(source))==r.SourceSha256,"CONE_WORKER_SOURCE");
            bool small=r.SemiAngleRadians<0.1,explicitAngle=r.File.Contains("Oblique",StringComparison.Ordinal);
            var profile=new ParametricMeshProfile(0.1,small?0.005:0.025,explicitAngle?(small?8:10)*Math.PI/180:null);
            Case(r.File,source,profile,0);
        }
        byte[] baseline=File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"TestData","RU-QuarterCone.step"));
        var baselineProfile=new ParametricMeshProfile(0.1,0.025);
        Case("unreviewed",baseline.Append((byte)10).ToArray(),baselineProfile,4,ParametricDiagnosticCode.UnsupportedGeometry);
        Case("payload-cap",baseline,baselineProfile,3,ParametricDiagnosticCode.PayloadLimit,cap:1);
        Case("mode-mismatch",baseline,baselineProfile,2,ParametricDiagnosticCode.ModeMismatch,mode:ParametricWorkerStaging.Mode);
        Console.WriteLine("MESH_CONE_WORKER_TRANSPORT_PASS success=4 refused=3 terminal=7 cleanup=7 readmission=7");

        void Case(string name,byte[] source,ParametricMeshProfile profile,uint exit,ParametricDiagnosticCode? refused=null,
            int cap=BoundedMeshPayload.MaxBytes,string mode=ParametricWorkerStaging.ConeMode)
        {
            string dir=Directory.CreateTempSubdirectory("mpc-cone-worker-").FullName;
            bool cleanup=true;
            try
            {
                var expected=ParametricWorkerStaging.StageCone(dir,source,Guid.NewGuid(),cap,profile);
                Require(!dir.Contains('"')&&!dir.EndsWith('\\'),"CONE_WORKER_ARGUMENT");
                cleanup=false;
                var observed=WorkerLifecycle.Run(AdmissionKey,executable,"\""+dir+"\" "+mode,TimeSpan.FromSeconds(30),
                    CancellationToken.None,captureResources:true);
                cleanup=true;
                Require(observed.Outcome==WorkerOutcome.Completed&&observed.Pid.HasValue&&
                    observed.Pid.Value!=Environment.ProcessId&&observed.ExitCode==exit,"CONE_WORKER_TERMINAL");
                WorkerMemoryPolicy.RequireAccepted(observed.Resources??throw new InvalidOperationException("CONE_WORKER_RESOURCE"));
                string header=Path.Combine(dir,ParametricWorkerStaging.ResultName);
                string payload=Path.Combine(dir,ParametricWorkerStaging.PayloadName);
                string diagnostic=Path.Combine(dir,ParametricFailureEnvelope.FileName);
                if(exit==0)
                {
                    Require(!File.Exists(diagnostic),"CONE_WORKER_CONFLICT");
                    using var h=File.OpenRead(header);using var p=File.OpenRead(payload);
                    var packet=ParametricMeshEnvelopes.ReadResult(h,p,expected,0,true,true,false);
                    var decoded=ConicalMeshPayload.Decode(packet,expected);
                    var a=IndependentConicalReferenceAudit.Verify(expected.SourceSha256,source,decoded.Mesh,decoded.SourceByOrdinal,
                        profile,decoded.ContentSha256);
                    Require(a.Coverage.Length==5&&a.SectionRadii.Relation==(a.SectionRadii.MinimumMm<0.1?
                        IndependentConicalReferenceAudit.SectionThresholdRelation.PartBelow:IndependentConicalReferenceAudit.SectionThresholdRelation.NoneBelow),
                        "CONE_WORKER_AUDIT");
                    // Valid envelope/hash is not geometric evidence. Re-encode a shifted
                    // mesh with fresh payload/content hashes; independently reject it.
                    var raw=decoded.Mesh;
                    var shifted=new MeshSnapshot(raw.Revision,raw.Unit,raw.Frame,
                        raw.Positions.Select(x=>new MeshPoint(x.X+0.1,x.Y+0.1,x.Z+0.1)).ToArray(),
                        raw.TriangleIndices.ToArray(),raw.Normals.ToArray(),raw.FaceIndices.ToArray());
                    byte[] altered=ConicalMeshPayload.Encode(expected,shifted);
                    var changed=ParametricMeshEnvelopes.ReadResult(new MemoryStream(ParametricMeshEnvelopes.EncodeSuccess(expected,altered)),
                        new MemoryStream(altered),expected,0,true,true,false);
                    var bad=ConicalMeshPayload.Decode(changed,expected);
                    Reject(()=>IndependentConicalReferenceAudit.Verify(expected.SourceSha256,source,bad.Mesh,bad.SourceByOrdinal,profile,bad.ContentSha256));
                    Reject(()=>ConicalMeshPayload.Decode(new(expected,packet.Bytes[..^1]),expected));
                    Reject(()=>ConicalMeshPayload.Decode(new(expected,packet.Bytes.Append((byte)0).ToArray()),expected));
                    Console.WriteLine(FormattableString.Invariant($"MESH_CONE_WORKER_AUDIT_PASS source_sha256={a.SourceSha256} profile_sha256={a.ProfileSha256} content_sha256={a.ContentSha256} binding_sha256={a.BindingSha256} min_mm={a.SectionRadii.MinimumMm:R} max_mm={a.SectionRadii.MaximumMm:R} relation={a.SectionRadii.Relation} faces=5 rehashed_wrong_geometry=1 truncated=1 trailing=1"));
                }
                else
                {
                    Require(!File.Exists(header)&&!File.Exists(payload),"CONE_WORKER_PUBLICATION");
                    using var d=File.OpenRead(diagnostic);
                    Require(ParametricFailureEnvelope.Read(d,expected,exit,true,true,false,false,false)==refused,"CONE_WORKER_DIAGNOSTIC");
                    Console.WriteLine($"MESH_CONE_WORKER_REFUSAL_PASS case={name} exit={exit} code={refused}");
                }
                ProveReadmission();
            }
            finally
            {
                if(cleanup)
                {
                    foreach(string fileName in new[]{ParametricWorkerStaging.HeaderName,ParametricWorkerStaging.SourceName,
                        ParametricWorkerStaging.ResultName,ParametricWorkerStaging.PayloadName,ParametricFailureEnvelope.FileName})
                        File.Delete(Path.Combine(dir,fileName));
                    Directory.Delete(dir);Require(!Directory.Exists(dir),"CONE_WORKER_CLEANUP");
                }
            }
        }
        static void Reject(Action test)
        {
            try{test();}catch(InvalidDataException){return;}
            throw new InvalidOperationException("CONE_WORKER_EXPECTED_REJECTION");
        }
    }
}
