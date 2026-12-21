using System.Buffers.Binary;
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

    public static ExpectedParametricMeshRequest Stage(string dir,byte[] source,Guid id,int max,ParametricMeshProfile profile)
        => StageCore(dir,source,id,max,profile,false);

    public static ExpectedParametricMeshRequest StageSphere(string dir,byte[] source,Guid id,int max,ParametricMeshProfile profile)
        => StageCore(dir,source,id,max,profile,true);

    private static ExpectedParametricMeshRequest StageCore(string dir,byte[] source,Guid id,int max,
        ParametricMeshProfile profile,bool sphere)
    {
        var expected=sphere?ExpectedParametricMeshRequest.CreateSphere(id,source,max,profile):
            ExpectedParametricMeshRequest.Create(id,source,max,profile);
        WriteNew(dir,SourceName,source);WriteNew(dir,HeaderName,ParametricMeshEnvelopes.EncodeRequest(expected));
        return expected;
    }

    public static VerifiedParametricSource Read(string dir)=>ReadCore(dir,false);
    public static VerifiedParametricSource ReadSphere(string dir)=>ReadCore(dir,true);

    private static VerifiedParametricSource ReadCore(string dir,bool sphere)
    {
        byte[] h=ReadBounded(dir,HeaderName,105);
        Check(h.Length is 97 or 105,"V2_STAGE_HEADER");
        Check(Int(h,0)==0x3251504D&&Int(h,4)==2&&Int(h,8)==(sphere?3:2),"V2_STAGE_VERSION");
        Guid id=new(h.AsSpan(12,16));int size=Int(h,60),cap=Int(h,64),n=Int(h,68);
        Check(id!=Guid.Empty&&size is >0 and <=MeshResultEnvelope.MaxSourceBytes&&
            cap is >0 and <=BoundedMeshPayload.MaxBytes&&n is 25 or 33&&h.Length==72+n,"V2_STAGE_LIMITS");
        ParametricMeshProfile profile;
        try{profile=ParametricMeshProfile.DecodeCanonical(h.AsSpan(72,n));}
        catch(ArgumentException){throw new InvalidDataException("V2_STAGE_PROFILE");}
        byte[] source=ReadBounded(dir,SourceName,size);
        Check(source.Length==size,"V2_STAGE_SOURCE_SIZE");
        var reconstructed=sphere?ExpectedParametricMeshRequest.CreateSphere(id,source,cap,profile):
            ExpectedParametricMeshRequest.Create(id,source,cap,profile);
        // Re-use exact header/source comparison. Only the parent-owned
        // independent expectation can authorize the eventual result.
        using var header=new MemoryStream(h,false);
        using var input=new MemoryStream(source,false);
        return ParametricMeshEnvelopes.ReadRequest(header,input,reconstructed);
    }

    public static void WriteSuccess(string dir,ExpectedParametricMeshRequest request,byte[] payload)
    {
        byte[] header=ParametricMeshEnvelopes.EncodeSuccess(request,payload);
        WriteNew(dir,PayloadName,payload);WriteNew(dir,ResultName,header); // header last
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
