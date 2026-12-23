using System.Buffers.Binary;
using System.Security.Cryptography;

// Fixed-size diagnostic-only sidecar for the isolated v2 request path.
// No text, paths, exception details, mesh bytes, or success status.
internal enum ParametricDiagnosticCode
{
    InvalidSource=1,ModeMismatch=2,PayloadLimit=3,SegmentLimit=4,DenseLimit=5,
    UnsupportedGeometry=6,ImportRejected=7,QualityRejected=8,InternalFailure=9
}

internal enum MissingDiagnosticCode { UnboundFailure,WorkerReportedMemoryDenied }
internal sealed record ParametricDiagnosticBinding(int Operation,Guid Id,byte[] RequestDigest);

internal static class ParametricFailureEnvelope
{
    public const string FileName="failure-v2.bin";
    public const int SchemaVersion=1;
    public const int Size=68;
    private const int Magic=0x3144504D; // MPD1

    // Frozen wire values, not arbitrary exit-code interpretation.
    public static int ExitFor(ParametricDiagnosticCode code)=>code switch
    {
        ParametricDiagnosticCode.InvalidSource or ParametricDiagnosticCode.ModeMismatch=>2,
        ParametricDiagnosticCode.PayloadLimit or ParametricDiagnosticCode.SegmentLimit or ParametricDiagnosticCode.DenseLimit=>3,
        ParametricDiagnosticCode.UnsupportedGeometry or ParametricDiagnosticCode.ImportRejected or
            ParametricDiagnosticCode.QualityRejected or ParametricDiagnosticCode.InternalFailure=>4,
        _=>throw new InvalidDataException("V2_DIAG_CODE")
    };

    public static byte[] Encode(ParametricDiagnosticBinding binding,ParametricDiagnosticCode code)
    {
        Check((binding.Operation is 2 or 3 or 4)&&binding.Id!=Guid.Empty&&binding.RequestDigest.Length==32,"V2_DIAG_BINDING");
        Check(code!=ParametricDiagnosticCode.DenseLimit||binding.Operation==3,"V2_DIAG_CODE");
        int exit=ExitFor(code);
        byte[] bytes=new byte[Size];
        Put(bytes,0,Magic);Put(bytes,4,SchemaVersion);Put(bytes,8,binding.Operation);
        binding.Id.ToByteArray().CopyTo(bytes,12);binding.RequestDigest.CopyTo(bytes,28);
        Put(bytes,60,(int)code);Put(bytes,64,exit);
        return bytes;
    }

    // Parent-owned observations must be checked BEFORE interpreting any packet.
    // The digest binds the original request only; it does not authenticate a worker.
    public static ParametricDiagnosticCode Read(Stream diagnostic,ExpectedParametricMeshRequest expected,
        uint observedExit,bool terminalConfirmed,bool current,bool cancelled,bool resultPresent,bool meshPresent)
    {
        CheckObservation(observedExit,terminalConfirmed,current,cancelled,resultPresent,meshPresent);
        byte[] bytes=new byte[Size];
        try{diagnostic.ReadExactly(bytes);}
        catch(EndOfStreamException){throw new InvalidDataException("V2_DIAG_TRUNCATED");}
        Check(diagnostic.ReadByte()==-1,"V2_DIAG_TRAILING");
        Check(Int(bytes,0)==Magic&&Int(bytes,4)==SchemaVersion,"V2_DIAG_VERSION");
        Check(Int(bytes,8)==expected.Operation,"V2_DIAG_OPERATION");
        Check(new Guid(bytes.AsSpan(12,16))==expected.Id,"V2_DIAG_ID");
        Check(bytes.AsSpan(28,32).SequenceEqual(SHA256.HashData(ParametricMeshEnvelopes.EncodeRequest(expected))),
            "V2_DIAG_REQUEST");
        var code=(ParametricDiagnosticCode)Int(bytes,60);
        Check(code!=ParametricDiagnosticCode.DenseLimit||expected.Operation==3,"V2_DIAG_CODE");
        int exit=ExitFor(code);
        Check(Int(bytes,64)==exit&&observedExit==(uint)exit,"V2_DIAG_EXIT");
        return code;
    }

    // Missing packet: do NOT infer a precise geometry failure from exit 2/3/4.
    // 6 is merely the existing worker-reported denial signal, not an OS finding.
    public static MissingDiagnosticCode ClassifyMissing(uint observedExit,bool terminalConfirmed,
        bool current,bool cancelled,bool resultPresent,bool meshPresent)
    {
        CheckObservation(observedExit,terminalConfirmed,current,cancelled,resultPresent,meshPresent);
        return observedExit==6?MissingDiagnosticCode.WorkerReportedMemoryDenied:MissingDiagnosticCode.UnboundFailure;
    }

    private static void CheckObservation(uint exit,bool terminal,bool current,bool cancelled,bool result,bool mesh)
    {
        Check(current&&!cancelled,"V2_DIAG_STALE");
        Check(terminal,"V2_DIAG_TERMINAL");
        Check(exit!=0,"V2_DIAG_EXIT");
        Check(!result&&!mesh,"V2_DIAG_CONFLICT");
    }
    private static int Int(byte[] bytes,int at)=>BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
    private static void Put(byte[] bytes,int at,int value)=>BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(at),value);
    private static void Check(bool ok,string code){if(!ok)throw new InvalidDataException(code);}
}
