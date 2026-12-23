using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.Mesh.Contract;

// Isolated in-memory v2 envelope experiment. No Worker dispatch, file staging,
// mesh decoder, evidence publication or authentication claim.
internal sealed class ExpectedParametricMeshRequest
{
    public Guid Id { get; }
    public int Operation { get; }
    public string SourceSha256 { get; }
    public int SourceBytes { get; }
    public int MaxPayloadBytes { get; }
    public ParametricMeshProfile Profile { get; }

    private ExpectedParametricMeshRequest(Guid id,string hash,int size,int max,ParametricMeshProfile profile,int operation)
    {
        Operation=operation;Id=id;SourceSha256=hash;SourceBytes=size;MaxPayloadBytes=max;Profile=profile;
    }

    // The parent owns this expectation, derived from captured source bytes.
    public static ExpectedParametricMeshRequest Create(Guid id,ReadOnlySpan<byte> source,
        int maxPayloadBytes,ParametricMeshProfile profile)
        => CreateCore(id,source,maxPayloadBytes,profile,2);

    public static ExpectedParametricMeshRequest CreateSphere(Guid id,ReadOnlySpan<byte> source,
        int maxPayloadBytes,ParametricMeshProfile profile)
        => CreateCore(id,source,maxPayloadBytes,profile,3);

    public static ExpectedParametricMeshRequest CreateCone(Guid id,ReadOnlySpan<byte> source,
        int maxPayloadBytes,ParametricMeshProfile profile)
        => CreateCore(id,source,maxPayloadBytes,profile,4);

    private static ExpectedParametricMeshRequest CreateCore(Guid id,ReadOnlySpan<byte> source,
        int maxPayloadBytes,ParametricMeshProfile profile,int operation)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if(id==Guid.Empty)throw new ArgumentException("V2_EXPECTED_ID");
        if(source.Length is <=0 or >MeshResultEnvelope.MaxSourceBytes)
            throw new ArgumentException("V2_EXPECTED_SOURCE_SIZE");
        if(maxPayloadBytes is <=0 or >BoundedMeshPayload.MaxBytes)
            throw new ArgumentException("V2_EXPECTED_LIMIT");
        return new(id,Convert.ToHexString(SHA256.HashData(source)),source.Length,maxPayloadBytes,profile,operation);
    }
}

internal sealed record VerifiedParametricSource(ExpectedParametricMeshRequest Request,byte[] SourceBytes);
internal sealed record VerifiedParametricOpaquePayload(ExpectedParametricMeshRequest Request,byte[] Bytes);

internal static class ParametricMeshEnvelopes
{
    private const int RequestMagic=0x3251504D; // MPQ2
    private const int ResultMagic=0x3252504D; // MPR2
    private const int Version=2;
    private const int Success=1;
    public const int RequestPrefixSize=72;
    public const int ResultSize=100;

    // Request: magic/version/op, id, source SHA256, source size, payload cap,
    // profile byte count, exact schema-2 canonical profile (25 or 33 bytes).
    public static byte[] EncodeRequest(ExpectedParametricMeshRequest expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        byte[] profile=expected.Profile.EncodeCanonical();
        byte[] h=new byte[RequestPrefixSize+profile.Length];
        Put(h,0,RequestMagic);Put(h,4,Version);Put(h,8,expected.Operation);
        expected.Id.ToByteArray().CopyTo(h,12);
        Convert.FromHexString(expected.SourceSha256).CopyTo(h,28);
        Put(h,60,expected.SourceBytes);Put(h,64,expected.MaxPayloadBytes);Put(h,68,profile.Length);
        profile.CopyTo(h,RequestPrefixSize);
        return h;
    }

    // Strict check against independently retained expectation before reading
    // source. The returned captured bytes (not a reopened file) are the input.
    public static VerifiedParametricSource ReadRequest(Stream header,Stream source,
        ExpectedParametricMeshRequest expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        byte[] h=ReadExact(header,RequestPrefixSize,"V2_REQUEST_TRUNCATED");
        Check(Int(h,0)==RequestMagic&&Int(h,4)==Version,"V2_REQUEST_VERSION");
        Check(Int(h,8)==expected.Operation,"V2_REQUEST_OPERATION");
        Check(new Guid(h.AsSpan(12,16))==expected.Id,"V2_REQUEST_ID");
        Check(Convert.ToHexString(h.AsSpan(28,32))==expected.SourceSha256,"V2_REQUEST_SOURCE");
        Check(Int(h,60)==expected.SourceBytes&&Int(h,64)==expected.MaxPayloadBytes,"V2_REQUEST_LIMITS");
        int n=Int(h,68);
        Check(n is 25 or 33,"V2_REQUEST_PROFILE_LENGTH");
        byte[] profileBytes=ReadExact(header,n,"V2_REQUEST_TRUNCATED");
        Check(header.ReadByte()==-1,"V2_REQUEST_TRAILING");
        ParametricMeshProfile profile;
        try{profile=ParametricMeshProfile.DecodeCanonical(profileBytes);}
        catch(ArgumentException){throw new InvalidDataException("V2_REQUEST_PROFILE");}
        Check(profile.Matches(expected.Profile),"V2_REQUEST_PROFILE_MISMATCH");
        byte[] captured=ReadExact(source,expected.SourceBytes,"V2_SOURCE_TRUNCATED");
        Check(source.ReadByte()==-1,"V2_SOURCE_TRAILING");
        Check(Convert.ToHexString(SHA256.HashData(captured))==expected.SourceSha256,"V2_SOURCE_HASH");
        return new(expected,captured);
    }

    // Result: magic/version/op, id, SHA256 of full canonical request,
    // success-only status, opaque payload length and SHA256.
    // Failure-only MPD1 sidecar is parsed separately; never accepted by this success reader.
    public static byte[] EncodeSuccess(ExpectedParametricMeshRequest request,ReadOnlySpan<byte> payload)
    {
        ArgumentNullException.ThrowIfNull(request);
        Check(payload.Length>0&&payload.Length<=request.MaxPayloadBytes,"V2_RESULT_LENGTH");
        byte[] h=new byte[ResultSize];
        Put(h,0,ResultMagic);Put(h,4,Version);Put(h,8,request.Operation);
        request.Id.ToByteArray().CopyTo(h,12);
        SHA256.HashData(EncodeRequest(request)).CopyTo(h,28);
        Put(h,60,Success);Put(h,64,payload.Length);
        SHA256.HashData(payload).CopyTo(h,68);
        return h;
    }

    // Observations come from the parent, never from the packet.
    // Opaque bytes are not a valid mesh; no publish/admit path consumes this.
    public static VerifiedParametricOpaquePayload ReadResult(Stream header,Stream payload,
        ExpectedParametricMeshRequest expected,int exitCode,bool terminalConfirmed,bool current,bool cancelled)
    {
        ArgumentNullException.ThrowIfNull(expected);
        Check(current&&!cancelled,"V2_RESULT_STALE");
        Check(terminalConfirmed,"V2_RESULT_TERMINAL");
        Check(exitCode==0,"V2_RESULT_EXIT");
        byte[] h=ReadExact(header,ResultSize,"V2_RESULT_TRUNCATED");
        Check(header.ReadByte()==-1,"V2_RESULT_TRAILING");
        Check(Int(h,0)==ResultMagic&&Int(h,4)==Version,"V2_RESULT_VERSION");
        Check(Int(h,8)==expected.Operation,"V2_RESULT_OPERATION");
        Check(new Guid(h.AsSpan(12,16))==expected.Id,"V2_RESULT_ID");
        Check(h.AsSpan(28,32).SequenceEqual(SHA256.HashData(EncodeRequest(expected))),"V2_RESULT_REQUEST_BINDING");
        Check(Int(h,60)==Success,"V2_RESULT_STATUS");
        int length=Int(h,64);
        Check(length>0&&length<=expected.MaxPayloadBytes,"V2_RESULT_LENGTH");
        byte[] bytes=ReadExact(payload,length,"V2_PAYLOAD_TRUNCATED");
        Check(payload.ReadByte()==-1,"V2_PAYLOAD_TRAILING");
        Check(h.AsSpan(68,32).SequenceEqual(SHA256.HashData(bytes)),"V2_PAYLOAD_HASH");
        return new(expected,bytes);
    }

    private static byte[] ReadExact(Stream stream,int count,string error)
    {
        byte[] bytes=new byte[count];
        try{stream.ReadExactly(bytes);}
        catch(EndOfStreamException){throw new InvalidDataException(error);}
        return bytes;
    }
    private static int Int(byte[] b,int at)=>BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    private static void Put(byte[] b,int at,int value)=>BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at),value);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
