using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.PlanarFace.Probe;
using MPC.StepMesh.Preview;

// Schema 5 is an isolated headless evidence experiment, not a v1 manifest,
// signature, publication grant, or proof of a historical OS observation.
internal static class ParametricEvidenceBundle
{
    private const int Schema=5;
    private const int MaxJsonBytes=8192;
    private sealed record Record(int SchemaVersion,string Case,Guid RequestId,string RequestSha256,
        string SourceSha256,string ProfileSha256,string ResultSha256,string PayloadSha256,
        string MeshContentSha256,Guid Revision,string SourceRoot,string ProducerId,string ProducerVersion,
        string Unit,int Triangles,int Positions,int PayloadBytes,double ChordBudgetMm,
        double? RequestedAngleRad,double MeasuredRadialMm,double MeasuredFacetRad,
        long ElapsedMs,ulong ResidentPeak,ulong ProcessCommitPeak,ulong JobCommitPeak,ulong CommitLimit,IReadOnlyList<ParametricFaceInspection> FaceInspection);

    private sealed record EvidenceMesh(MeshSnapshot Mesh,ParametricMeshProvenance Declaration,
        string SourceRoot,string MeshContentSha256,IReadOnlyList<ParametricFaceInspection> Inspection);
    private sealed record Bundle(byte[] Source,byte[] Request,byte[] Result,byte[] Payload,byte[] Json,byte[] Digest);
    private static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    private static byte[] Digest(byte[] bytes)=>Encoding.ASCII.GetBytes(Hash(bytes));
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}

    public static void VerifyAndPersist(string label,ExpectedParametricMeshRequest expected,
        byte[] source,byte[] request,byte[] result,byte[] payload,DecodedParametricCylinder mesh,
        double radial,double angle,long elapsed,WorkerResourceObservation resources)
    {
        Check(expected.Operation==2,"V2_EVIDENCE_OPERATION");
        VerifyAndPersistCore(label,expected,source,request,result,payload,
            new(mesh.Mesh,mesh.Declaration,mesh.SourceRoot,mesh.MeshContentSha256,mesh.Inspection),radial,angle,elapsed,resources);
    }

    public static void VerifyAndPersistSphere(string label,ExpectedParametricMeshRequest expected,
        byte[] source,byte[] request,byte[] result,byte[] payload,DecodedParametricSphere mesh,
        double radial,double angle,long elapsed,WorkerResourceObservation resources)
    {
        Check(expected.Operation==3,"V2_EVIDENCE_OPERATION");
        VerifyAndPersistCore(label,expected,source,request,result,payload,
            new(mesh.Mesh,mesh.Declaration,mesh.SourceRoot,mesh.MeshContentSha256,mesh.Inspection),radial,angle,elapsed,resources);
    }

    private static void VerifyAndPersistCore(string label,ExpectedParametricMeshRequest expected,
        byte[] source,byte[] request,byte[] result,byte[] payload,EvidenceMesh mesh,
        double radial,double angle,long elapsed,WorkerResourceObservation resources)
    {
        bool sphere=expected.Operation==3;
        string marker=sphere?"MESH_V2_SPHERE_EVIDENCE":"MESH_V2_EVIDENCE";
        var record=Describe(label,expected,result,payload,mesh,radial,angle,elapsed,resources);
        var json=JsonSerializer.SerializeToUtf8Bytes(record);
        var bundle=new Bundle(source,request,result,payload,json,Digest(json));
        Verify(bundle,label,expected,elapsed,resources);
        int rejected=0;
        void Reject(string code,Bundle candidate)
        {
            try{Verify(candidate,label,expected,elapsed,resources);}
            catch(InvalidDataException ex) when(ex.Message==code)
            {
                rejected++;
                Console.WriteLine($"{marker}_REJECTION_PASS case={label} code={code}");
                return;
            }
            throw new InvalidOperationException("V2_EVIDENCE_EXPECTED_REJECTION_"+code);
        }
        Bundle Change(Record altered)
        {
            var bytes=JsonSerializer.SerializeToUtf8Bytes(altered);
            return bundle with { Json=bytes,Digest=Digest(bytes) };
        }
        Reject("V2_EVIDENCE_RECORD",Change(record with { SchemaVersion=4 }));
        Reject("V2_EVIDENCE_RECORD",Change(record with { ProfileSha256=new string('0',64) }));
        Reject("V2_EVIDENCE_RECORD",Change(record with { MeasuredRadialMm=radial+0.001 }));
        var changedInspection=record.FaceInspection.Select(x=>x.ActualRadiusMillimetres.HasValue?
            x with { BelowSelectedMachinableRadius=!x.BelowSelectedMachinableRadius }:x).ToArray();
        Reject("V2_EVIDENCE_RECORD",Change(record with { FaceInspection=changedInspection }));
        Reject("RESOURCE_RESIDENT_LIMIT",Change(record with { ResidentPeak=WorkerMemoryPolicy.ResidentLimitBytes+1 }));
        Reject("V2_EVIDENCE_OBSERVATION",Change(record with { ElapsedMs=elapsed+1 }));
        Reject("V2_EVIDENCE_DIGEST",bundle with { Digest=Flip(bundle.Digest) });
        Reject("V2_SOURCE_HASH",bundle with { Source=Flip(source) });
        Reject("V2_PAYLOAD_HASH",bundle with { Payload=Flip(payload) });
        byte[] noncanonical=json.Concat(new byte[]{32}).ToArray();
        Reject("V2_EVIDENCE_CANONICAL",bundle with { Json=noncanonical,Digest=Digest(noncanonical) });
        if(sphere)
        {
            byte[] wrongOperation=request.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(wrongOperation.AsSpan(8),2);
            Reject("V2_REQUEST_OPERATION",bundle with { Request=wrongOperation });
            Reject("V2_EVIDENCE_RECORD",Change(record with { ProducerId=ParametricMeshProvenance.PrototypeProducerId }));
        }
        Check(rejected==(sphere?12:10),"V2_EVIDENCE_REJECTION_COUNT");

        // CI provides a fresh root. No other code consumes this evidence.
        string? root=Environment.GetEnvironmentVariable("MPC_V2_EVIDENCE_DIR");
        if(!string.IsNullOrEmpty(root))
        {
            Check(sphere?label is "absent" or "explicit":
                label is "absent" or "explicit" or "below" or "oblique-absent" or "oblique-explicit" or "oblique-below","V2_EVIDENCE_LABEL");
            string path=Path.Combine(root,sphere?"sphere-"+label:label);
            Check(!Directory.Exists(path),"V2_EVIDENCE_EXISTS");
            Directory.CreateDirectory(path);
            Write("source.step",bundle.Source);Write("request.bin",bundle.Request);
            Write("result.bin",bundle.Result);Write("mesh.bin",bundle.Payload);
            Write("evidence.json",bundle.Json);Write("evidence.sha256",bundle.Digest);
            var persisted=new Bundle(Read("source.step",MeshResultEnvelope.MaxSourceBytes),
                Read("request.bin",ParametricMeshEnvelopes.RequestPrefixSize+33),
                Read("result.bin",ParametricMeshEnvelopes.ResultSize),
                Read("mesh.bin",BoundedMeshPayload.MaxBytes),Read("evidence.json",MaxJsonBytes),
                Read("evidence.sha256",64));
            Verify(persisted,label,expected,elapsed,resources);
            Console.WriteLine($"{marker}_PERSISTED_PASS case={label} files=6");
            void Write(string name,byte[] bytes)
            {
                using var f=new FileStream(Path.Combine(path,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
                f.Write(bytes);
            }
            byte[] Read(string name,int cap)
            {
                using var f=File.OpenRead(Path.Combine(path,name));
                Check(f.Length>0&&f.Length<=cap,"V2_EVIDENCE_FILE_SIZE");
                byte[] bytes=new byte[checked((int)f.Length)];f.ReadExactly(bytes);
                Check(f.ReadByte()==-1,"V2_EVIDENCE_FILE_TRAILING");
                return bytes;
            }
        }
        Console.WriteLine($"{marker}_REPLAY_PASS case={label} schema=5 negative={rejected}");
    }

    private static void Verify(Bundle bundle,string label,ExpectedParametricMeshRequest expected,
        long elapsed,WorkerResourceObservation resources)
    {
        Check(bundle.Json.Length is >0 and <=MaxJsonBytes&&bundle.Digest.AsSpan().SequenceEqual(Digest(bundle.Json)),
            "V2_EVIDENCE_DIGEST");
        Record? record;
        try{record=JsonSerializer.Deserialize<Record>(bundle.Json);}
        catch(JsonException){throw new InvalidDataException("V2_EVIDENCE_JSON");}
        if(record is null)throw new InvalidDataException("V2_EVIDENCE_JSON");
        Check(bundle.Json.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(record)),"V2_EVIDENCE_CANONICAL");
        WorkerMemoryPolicy.RequireAccepted(new(record.ResidentPeak,record.JobCommitPeak,record.ProcessCommitPeak,record.CommitLimit));
        // Compare against same-run parent observations, not values trusted from the file.
        Check(record.ElapsedMs==elapsed&&record.ResidentPeak==resources.ResidentPeakBytes&&
            record.ProcessCommitPeak==resources.ProcessCommitPeakBytes&&record.JobCommitPeak==resources.JobCommitPeakBytes&&
            record.CommitLimit==resources.JobCommitLimitBytes&&elapsed>=0,"V2_EVIDENCE_OBSERVATION");
        using var req=new MemoryStream(bundle.Request,false);
        using var src=new MemoryStream(bundle.Source,false);
        var captured=ParametricMeshEnvelopes.ReadRequest(req,src,expected);
        var reference=StepCanonicalGeometryPreviewService.ImportCaptured(captured.SourceBytes).Geometry
            ??throw new InvalidDataException("V2_EVIDENCE_SOURCE");
        bool sphere=expected.Operation==3;
        Check(expected.Operation is 2 or 3,"V2_EVIDENCE_OPERATION");
        Check(sphere?reference.Fingerprint==StepMeshPreviewService.ReviewedSphereSourceFingerprint:
            reference.Fingerprint==StepMeshPreviewService.ReviewedCylinderSourceFingerprint||
            reference.Fingerprint==IndependentObliqueCylinderAudit.SourceHash,"V2_EVIDENCE_SOURCE");
        using var header=new MemoryStream(bundle.Result,false);
        using var payload=new MemoryStream(bundle.Payload,false);
        // Replay of successful bytes only: terminal/current flags are not historical claims.
        var opaque=ParametricMeshEnvelopes.ReadResult(header,payload,expected,0,true,true,false);
        EvidenceMesh mesh;
        double radial,angle;
        if(sphere)
        {
            var decoded=ParametricCylinderPayload.DecodeSphere(opaque,expected,reference.Root,reference.SourceFaces.Keys.ToArray());
            (radial,angle)=ParametricSpherePayloadAssertions.Audit(decoded,reference);
            mesh=new(decoded.Mesh,decoded.Declaration,decoded.SourceRoot,decoded.MeshContentSha256,decoded.Inspection);
        }
        else
        {
            var decoded=ParametricCylinderPayload.Decode(opaque,expected,reference.Root,reference.SourceFaces.Keys.ToArray());
            var cylinder=reference.SourceFaces.Values.Select(f=>f.Surface).OfType<Cylinder3D>().First();
            var plan=new ParametricGeometryTolerance(expected.Profile).PlanCircularSection(cylinder.Radius);
            Check(decoded.Declaration.MaximumChordalDeviationMillimetres==plan.LocalChordBudgetMillimetres,"V2_EVIDENCE_PLAN");
            (radial,angle)=ParametricCylinderPayloadAssertions.Audit(decoded,reference);
            mesh=new(decoded.Mesh,decoded.Declaration,decoded.SourceRoot,decoded.MeshContentSha256,decoded.Inspection);
        }
        var independentlyDerived=Describe(label,expected,bundle.Result,opaque.Bytes,mesh,radial,angle,elapsed,resources);
        Check(bundle.Json.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(independentlyDerived)),
            "V2_EVIDENCE_RECORD");
    }

    private static Record Describe(string label,ExpectedParametricMeshRequest expected,byte[] result,byte[] payload,
        EvidenceMesh decoded,double radial,double angle,long elapsed,WorkerResourceObservation resources)
        =>new(Schema,label,expected.Id,Hash(ParametricMeshEnvelopes.EncodeRequest(expected)),expected.SourceSha256,
            expected.Profile.ProfileSha256,Hash(result),Hash(payload),decoded.MeshContentSha256,decoded.Mesh.Revision,
            decoded.SourceRoot,decoded.Declaration.ProducerId,decoded.Declaration.ProducerVersion,
            decoded.Mesh.Unit.ToString(),decoded.Mesh.TriangleCount,decoded.Mesh.Positions.Count,payload.Length,
            decoded.Declaration.MaximumChordalDeviationMillimetres,expected.Profile.MaximumFacetNormalDeviationRadians,
            radial,angle,elapsed,resources.ResidentPeakBytes,resources.ProcessCommitPeakBytes,resources.JobCommitPeakBytes,
            resources.JobCommitLimitBytes,decoded.Inspection);

    private static byte[] Flip(byte[] bytes){var copy=bytes.ToArray();copy[0]^=1;return copy;}
}
