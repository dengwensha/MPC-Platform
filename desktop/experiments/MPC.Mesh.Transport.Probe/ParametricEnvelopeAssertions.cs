using System.Buffers.Binary;
using MPC.Mesh.Contract;

internal static class ParametricEnvelopeAssertions
{
    public static void Verify()
    {
        byte[] source=[11,22,33,44,55]; // opaque transport fixture, not STEP geometry
        byte[] payload=[0x12,0x34,0x56]; // opaque; never admitted as a mesh
        var id=new Guid("cd76146c-b4f0-4c27-8fa9-4e16d6110677");
        var absent=ExpectedParametricMeshRequest.Create(id,source,64,new(2,0.01));
        var explicitAngle=ExpectedParametricMeshRequest.Create(id,source,64,new(2,0.01,Math.PI/360));
        var other=ExpectedParametricMeshRequest.Create(id,source,64,new(60,0.01));
        var differentCap=ExpectedParametricMeshRequest.Create(id,source,63,new(2,0.01));
        var differentSource=ExpectedParametricMeshRequest.Create(id,[1,2,3,4,5],64,new(2,0.01));
        int positive=0,negative=0;
        foreach(var expected in new[]{absent,explicitAngle})
        {
            var request=ParametricMeshEnvelopes.EncodeRequest(expected);
            Require(request.Length==(expected.Profile.MaximumFacetNormalDeviationRadians is null?97:105));
            var verified=ReadRequest(request,source,expected);
            Require(ReferenceEquals(expected,verified.Request)&&verified.SourceBytes.SequenceEqual(source));
            var header=ParametricMeshEnvelopes.EncodeSuccess(expected,payload);
            Require(header.Length==100);
            var result=ReadResult(header,payload,expected);
            Require(ReferenceEquals(expected,result.Request)&&result.Bytes.SequenceEqual(payload));
            positive++;
        }

        byte[] q=ParametricMeshEnvelopes.EncodeRequest(absent);
        byte[] h=ParametricMeshEnvelopes.EncodeSuccess(absent,payload);
        Require(!q.SequenceEqual(ParametricMeshEnvelopes.EncodeRequest(explicitAngle)));
        Require(!h.SequenceEqual(ParametricMeshEnvelopes.EncodeSuccess(other,payload)));

        void Reject(string code,Action run)
        {
            try{run();}
            catch(InvalidDataException ex) when(ex.Message==code)
            {
                negative++;Console.WriteLine($"MESH_V2_ENVELOPE_REJECTION_PASS case={negative} code={code}");return;
            }
            throw new InvalidOperationException("V2_EXPECTED_REJECTION_"+code);
        }
        Reject("V2_REQUEST_VERSION",()=>ReadRequest(Put(q,0,0x3151504D),source,absent));
        Reject("V2_REQUEST_OPERATION",()=>ReadRequest(Put(q,8,1),source,absent));
        Reject("V2_REQUEST_ID",()=>ReadRequest(Flip(q,12),source,absent));
        Reject("V2_REQUEST_SOURCE",()=>ReadRequest(Flip(q,28),source,absent));
        Reject("V2_REQUEST_LIMITS",()=>ReadRequest(Put(q,64,65),source,absent));
        Reject("V2_REQUEST_PROFILE_LENGTH",()=>ReadRequest(Put(q,68,int.MaxValue),source,absent));
        Reject("V2_REQUEST_PROFILE",()=>ReadRequest(Flip(q,96),source,absent));
        Reject("V2_REQUEST_PROFILE_MISMATCH",()=>ReadRequest(q,source,other));
        Reject("V2_REQUEST_PROFILE_MISMATCH",()=>ReadRequest(q,source,explicitAngle));
        Reject("V2_REQUEST_TRUNCATED",()=>ReadRequest(q[..^1],source,absent));
        Reject("V2_REQUEST_TRAILING",()=>ReadRequest(q.Concat(new byte[]{0}).ToArray(),source,absent));
        Reject("V2_SOURCE_TRUNCATED",()=>ReadRequest(q,source[..^1],absent));
        Reject("V2_SOURCE_TRAILING",()=>ReadRequest(q,source.Concat(new byte[]{0}).ToArray(),absent));
        Reject("V2_SOURCE_HASH",()=>ReadRequest(q,Flip(source,0),absent));

        Reject("V2_RESULT_VERSION",()=>ReadResult(Put(h,0,0x3152504D),payload,absent));
        Reject("V2_RESULT_OPERATION",()=>ReadResult(Put(h,8,1),payload,absent));
        Reject("V2_RESULT_ID",()=>ReadResult(Flip(h,12),payload,absent));
        Reject("V2_RESULT_REQUEST_BINDING",()=>ReadResult(h,payload,other));
        Reject("V2_RESULT_REQUEST_BINDING",()=>ReadResult(h,payload,explicitAngle));
        Reject("V2_RESULT_REQUEST_BINDING",()=>ReadResult(h,payload,differentCap));
        Reject("V2_RESULT_REQUEST_BINDING",()=>ReadResult(h,payload,differentSource));
        Reject("V2_RESULT_STATUS",()=>ReadResult(Put(h,60,2),payload,absent));
        Reject("V2_RESULT_LENGTH",()=>ReadResult(Put(h,64,65),payload,absent));
        Reject("V2_RESULT_TRUNCATED",()=>ReadResult(h[..^1],payload,absent));
        Reject("V2_RESULT_TRAILING",()=>ReadResult(h.Concat(new byte[]{0}).ToArray(),payload,absent));
        Reject("V2_PAYLOAD_TRUNCATED",()=>ReadResult(h,payload[..^1],absent));
        Reject("V2_PAYLOAD_TRAILING",()=>ReadResult(h,payload.Concat(new byte[]{0}).ToArray(),absent));
        Reject("V2_PAYLOAD_HASH",()=>ReadResult(h,Flip(payload,0),absent));
        Reject("V2_RESULT_STALE",()=>ReadResult(h,payload,absent,current:false));
        Reject("V2_RESULT_STALE",()=>ReadResult(h,payload,absent,cancelled:true));
        Reject("V2_RESULT_TERMINAL",()=>ReadResult(h,payload,absent,terminal:false));
        Reject("V2_RESULT_EXIT",()=>ReadResult(h,payload,absent,exit:1));
        Require(positive==2&&negative==32);
        Console.WriteLine($"MESH_V2_ENVELOPE_BINDING_PASS positive={positive} negative={negative}");
    }

    private static VerifiedParametricSource ReadRequest(byte[] q,byte[] source,ExpectedParametricMeshRequest expected)
    {
        using var header=new MemoryStream(q,false);
        using var input=new MemoryStream(source,false);
        return ParametricMeshEnvelopes.ReadRequest(header,input,expected);
    }
    private static VerifiedParametricOpaquePayload ReadResult(byte[] h,byte[] payload,
        ExpectedParametricMeshRequest expected,int exit=0,bool terminal=true,bool current=true,bool cancelled=false)
    {
        using var header=new MemoryStream(h,false);
        using var input=new MemoryStream(payload,false);
        return ParametricMeshEnvelopes.ReadResult(header,input,expected,exit,terminal,current,cancelled);
    }
    private static byte[] Flip(byte[] bytes,int at)
    {
        byte[] copy=bytes.ToArray();copy[at]^=1;return copy;
    }
    private static byte[] Put(byte[] bytes,int at,int value)
    {
        byte[] copy=bytes.ToArray();BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(at),value);return copy;
    }
    private static void Require(bool ok){if(!ok)throw new InvalidOperationException("V2_ENVELOPE_ASSERTION");}
}
