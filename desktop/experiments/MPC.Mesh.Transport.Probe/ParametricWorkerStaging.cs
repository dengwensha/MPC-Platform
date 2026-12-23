using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.Mesh.Contract;

// Fixed names, caller-owned exclusive staging directory, explicit v2 route.
// No filesystem sandbox/ACL claim. Worker reconstructs its input from the
// header and actual source; the parent retains its own expected request.
internal static class ParametricWorkerStaging
{
    public const string HeaderName="request-v2.bin";
    public const string SourceName="source-v2.step";
    public const string ResultName="result-v2.bin";
    public const string PayloadName="mesh-v2.bin";
    public const string Mode="--probe-parametric-cylinder";
    public const string SphereMode="--probe-parametric-sphere";
    public const string ConeMode="--probe-parametric-cone";

    public static ExpectedParametricMeshRequest Stage(string dir,byte[] source,Guid id,int max,ParametricMeshProfile profile)
        => StageCore(dir,source,id,max,profile,2);

    public static ExpectedParametricMeshRequest StageSphere(string dir,byte[] source,Guid id,int max,ParametricMeshProfile profile)
        => StageCore(dir,source,id,max,profile,3);

    public static ExpectedParametricMeshRequest StageCone(string dir,byte[] source,Guid id,int max,ParametricMeshProfile profile)
        => StageCore(dir,source,id,max,profile,4);

    private static ExpectedParametricMeshRequest StageCore(string dir,byte[] source,Guid id,int max,
        ParametricMeshProfile profile,int operation)
    {
        var expected=CreateExpected(id,source,max,profile,operation);
        WriteNew(dir,SourceName,source);WriteNew(dir,HeaderName,ParametricMeshEnvelopes.EncodeRequest(expected));
        return expected;
    }

    public static VerifiedParametricSource Read(string dir)=>ReadCore(dir,2,out _);
    public static VerifiedParametricSource ReadSphere(string dir)=>ReadCore(dir,3,out _);
    public static VerifiedParametricSource ReadDiagnosed(string dir,bool sphere,out ParametricDiagnosticBinding? binding)
        =>ReadCore(dir,sphere?3:2,out binding);
    public static VerifiedParametricSource ReadConeDiagnosed(string dir,out ParametricDiagnosticBinding? binding)
        =>ReadCore(dir,4,out binding);

    private static ExpectedParametricMeshRequest CreateExpected(Guid id,byte[] source,int cap,ParametricMeshProfile profile,int operation)
        =>operation switch {2=>ExpectedParametricMeshRequest.Create(id,source,cap,profile),
            3=>ExpectedParametricMeshRequest.CreateSphere(id,source,cap,profile),
            4=>ExpectedParametricMeshRequest.CreateCone(id,source,cap,profile),_=>throw new InvalidDataException("V2_STAGE_VERSION")};

    private static VerifiedParametricSource ReadCore(string dir,int operation,out ParametricDiagnosticBinding? binding)
    {
        binding=null;
        byte[] h=ReadBounded(dir,HeaderName,105);
        Check(h.Length is 97 or 105,"V2_STAGE_HEADER");
        Check(Int(h,0)==0x3251504D&&Int(h,4)==2&&(Int(h,8) is 2 or 3 or 4),"V2_STAGE_VERSION");
        Guid id=new(h.AsSpan(12,16));int size=Int(h,60),cap=Int(h,64),n=Int(h,68);
        Check(id!=Guid.Empty&&size is >0 and <=MeshResultEnvelope.MaxSourceBytes&&
            cap is >0 and <=BoundedMeshPayload.MaxBytes&&n is 25 or 33&&h.Length==72+n,"V2_STAGE_LIMITS");
        ParametricMeshProfile profile;
        try{profile=ParametricMeshProfile.DecodeCanonical(h.AsSpan(72,n));}
        catch(ArgumentException){throw new InvalidDataException("V2_STAGE_PROFILE");}
        // Bind the exact structurally valid canonical header before reading source.
        // Only the parent's independently retained request can qualify this digest.
        binding=new(Int(h,8),id,SHA256.HashData(h));
        Check(binding.Operation==operation,"V2_STAGE_VERSION");
        byte[] source=ReadBounded(dir,SourceName,size);
        Check(source.Length==size,"V2_STAGE_SOURCE_SIZE");
        var reconstructed=CreateExpected(id,source,cap,profile,operation);
        // Re-use exact header/source comparison. Only the parent-owned
        // independent expectation can authorize the eventual result.
        using var header=new MemoryStream(h,false);
        using var input=new MemoryStream(source,false);
        return ParametricMeshEnvelopes.ReadRequest(header,input,reconstructed);
    }

    public static void WriteSuccess(string dir,ExpectedParametricMeshRequest request,byte[] payload)
    {
        Check(!File.Exists(Path.Combine(dir,ParametricFailureEnvelope.FileName)),"V2_DIAG_CONFLICT");
        byte[] header=ParametricMeshEnvelopes.EncodeSuccess(request,payload);
        WriteNew(dir,PayloadName,payload);WriteNew(dir,ResultName,header); // header last
    }
    public static void WriteFailure(string dir,ParametricDiagnosticBinding binding,ParametricDiagnosticCode code)
    {
        if(File.Exists(Path.Combine(dir,ResultName))||File.Exists(Path.Combine(dir,PayloadName)))return;
        WriteNew(dir,ParametricFailureEnvelope.FileName,ParametricFailureEnvelope.Encode(binding,code));
    }
    private static byte[] ReadBounded(string dir,string name,int max)
    {
        using var stream=new FileStream(Path.Combine(dir,name),FileMode.Open,FileAccess.Read,FileShare.Read);
        Check(stream.Length>0&&stream.Length<=max,"V2_STAGE_SIZE");
        byte[] bytes=new byte[checked((int)stream.Length)];
        try{stream.ReadExactly(bytes);}
        catch(EndOfStreamException){throw new InvalidDataException("V2_STAGE_TRUNCATED");}
        Check(stream.ReadByte()==-1,"V2_STAGE_TRAILING");return bytes;
    }
    private static void WriteNew(string dir,string name,byte[] bytes)
    {
        using var stream=new FileStream(Path.Combine(dir,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        stream.Write(bytes);
    }
    private static int Int(byte[] b,int at)=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
