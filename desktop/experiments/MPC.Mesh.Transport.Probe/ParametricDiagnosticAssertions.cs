using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.Mesh.Contract;

internal static class ParametricDiagnosticAssertions
{
    public static void Verify()
    {
        byte[] source=[1,2,3];
        var expected=ExpectedParametricMeshRequest.CreateSphere(Guid.NewGuid(),source,1024,new(2,0.01));
        var cylinder=ExpectedParametricMeshRequest.Create(expected.Id,source,1024,expected.Profile);
        ParametricDiagnosticBinding Binding(ExpectedParametricMeshRequest e)
            =>new(e.Operation,e.Id,SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(e)));
        ParametricDiagnosticCode Read(byte[] bytes,uint exit=3,bool terminal=true,bool current=true,
            bool cancelled=false,bool result=false,bool mesh=false,ExpectedParametricMeshRequest? request=null)
            =>ParametricFailureEnvelope.Read(new MemoryStream(bytes,false),request??expected,exit,terminal,current,cancelled,result,mesh);
        int positive=0,negative=0;
        // All stable wire codes have a frozen, explicitly asserted exit mapping.
        foreach(var (code,exit) in new (ParametricDiagnosticCode,uint)[]{
            (ParametricDiagnosticCode.InvalidSource,2),(ParametricDiagnosticCode.ModeMismatch,2),
            (ParametricDiagnosticCode.PayloadLimit,3),(ParametricDiagnosticCode.SegmentLimit,3),
            (ParametricDiagnosticCode.DenseLimit,3),(ParametricDiagnosticCode.UnsupportedGeometry,4),
            (ParametricDiagnosticCode.ImportRejected,4),(ParametricDiagnosticCode.QualityRejected,4),
            (ParametricDiagnosticCode.InternalFailure,4)})
        {
            var bytes=ParametricFailureEnvelope.Encode(Binding(expected),code);
            if(bytes.Length!=68||Read(bytes,exit)!=code)throw new InvalidOperationException("V2_DIAG_ROUNDTRIP");
            positive++;
        }
        void Reject(string reason,Action action)
        {
            try{action();}
            catch(InvalidDataException ex) when(ex.Message==reason)
            {negative++;Console.WriteLine($"MESH_V2_DIAGNOSTIC_REJECTION_PASS code={reason} case={negative}");return;}
            throw new InvalidOperationException("V2_DIAG_EXPECTED_"+reason);
        }
        var packet=ParametricFailureEnvelope.Encode(Binding(expected),ParametricDiagnosticCode.PayloadLimit);
        byte[] Put(int offset,int value){var bytes=packet.ToArray();BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(offset),value);return bytes;}
        byte[] Flip(int offset){var bytes=packet.ToArray();bytes[offset]^=1;return bytes;}
        Reject("V2_DIAG_VERSION",()=>Read(Flip(0)));
        Reject("V2_DIAG_VERSION",()=>Read(Put(4,0)));
        Reject("V2_DIAG_OPERATION",()=>Read(Put(8,2)));
        Reject("V2_DIAG_ID",()=>Read(Flip(12)));
        Reject("V2_DIAG_REQUEST",()=>Read(Flip(28)));
        var otherProfile=ExpectedParametricMeshRequest.CreateSphere(expected.Id,source,1024,new(60,0.01));
        Reject("V2_DIAG_REQUEST",()=>Read(packet,request:otherProfile));
        Reject("V2_DIAG_CODE",()=>Read(Put(60,int.MaxValue)));
        Reject("V2_DIAG_EXIT",()=>Read(Put(64,4)));
        Reject("V2_DIAG_EXIT",()=>Read(packet,exit:4));
        Reject("V2_DIAG_EXIT",()=>Read(packet,exit:0));
        Reject("V2_DIAG_TRUNCATED",()=>Read(packet[..^1]));
        Reject("V2_DIAG_TRAILING",()=>Read(packet.Append((byte)0).ToArray()));
        Reject("V2_DIAG_STALE",()=>Read(packet,current:false));
        Reject("V2_DIAG_STALE",()=>Read(packet,cancelled:true));
        Reject("V2_DIAG_TERMINAL",()=>Read(packet,terminal:false));
        Reject("V2_DIAG_CONFLICT",()=>Read(packet,result:true));
        Reject("V2_DIAG_CONFLICT",()=>Read(packet,mesh:true));
        Reject("V2_DIAG_CODE",()=>ParametricFailureEnvelope.Encode(Binding(cylinder),ParametricDiagnosticCode.DenseLimit));
        var wrongFamily=ParametricFailureEnvelope.Encode(Binding(cylinder),ParametricDiagnosticCode.PayloadLimit);
        BinaryPrimitives.WriteInt32LittleEndian(wrongFamily.AsSpan(60),(int)ParametricDiagnosticCode.DenseLimit);
        Reject("V2_DIAG_CODE",()=>Read(wrongFamily,request:cylinder));
        if(ParametricFailureEnvelope.ClassifyMissing(3,true,true,false,false,false)!=MissingDiagnosticCode.UnboundFailure||
           ParametricFailureEnvelope.ClassifyMissing(6,true,true,false,false,false)!=MissingDiagnosticCode.WorkerReportedMemoryDenied)
            throw new InvalidOperationException("V2_DIAG_MISSING");
        Reject("V2_DIAG_EXIT",()=>ParametricFailureEnvelope.ClassifyMissing(0,true,true,false,false,false));
        Reject("V2_DIAG_CONFLICT",()=>ParametricFailureEnvelope.ClassifyMissing(6,true,true,false,true,false));
        if(positive!=9||negative!=21)throw new InvalidOperationException("V2_DIAG_COUNT");
        Console.WriteLine("MESH_V2_DIAGNOSTIC_CONTRACT_PASS positive=9 negative=21 missing=2 schema=1");
    }
}
