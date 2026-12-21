using System.Buffers.Binary;

internal sealed record ExpectedMeshRequest(Guid Id, string SourceSha256, int SourceBytes, int MaxPayloadBytes);
internal enum MeshResultStatus { Success = 1, UnsupportedGeometry = 2 }
internal sealed record MeshTransportResult(MeshResultStatus Status, DecodedMeshPayload? Payload);

// A fixed-size experimental response envelope, not an actual worker or process monitor.
// Terminal/current/cancelled/exit observations are supplied by the parent, never by the packet.
internal static class MeshResultEnvelope
{
    public const int Size = 112;
    public const string ResultName = "result.bin";
    public const string PayloadName = "mesh.bin";
    private const int Magic = 0x3152504D; // MPR1 in little endian
    public const int MaxSourceBytes = 1048576;
    private const int UnsupportedDiagnostic = 1; // MESH_UNSUPPORTED_PLANAR_SOLID

    public static MeshTransportResult Read(Stream header, Stream? payload, ExpectedMeshRequest expected,
        int exitCode, bool terminalConfirmed, bool current, bool cancelled)
    {
        Check(current && !cancelled, "RESULT_STALE");
        Check(terminalConfirmed, "RESULT_TERMINAL");
        Check(exitCode == 0, "RESULT_EXIT");
        Check(expected.Id != Guid.Empty && expected.SourceBytes is > 0 and <= MaxSourceBytes &&
            expected.MaxPayloadBytes is > 0 and <= BoundedMeshPayload.MaxBytes &&
            expected.SourceSha256.Length == 64 && expected.SourceSha256.All(Uri.IsHexDigit), "RESULT_EXPECTED");
        byte[] h = new byte[Size];
        try { header.ReadExactly(h); }
        catch (EndOfStreamException) { throw new InvalidDataException("RESULT_TRUNCATED"); }
        Check(header.ReadByte() == -1, "RESULT_TRAILING");
        Check(Int(h, 0) == Magic && Int(h, 4) == 1, "RESULT_VERSION");
        Check(Int(h, 8) == 1, "RESULT_OPERATION");
        Check(new Guid(h.AsSpan(12, 16)) == expected.Id, "RESULT_REQUEST");
        Check(string.Equals(Convert.ToHexString(h.AsSpan(28, 32)), expected.SourceSha256,
            StringComparison.OrdinalIgnoreCase), "RESULT_SOURCE");
        Check(Int(h, 60) == expected.SourceBytes && Int(h, 64) == expected.MaxPayloadBytes, "RESULT_LIMITS");
        int status = Int(h, 68), diagnostic = Int(h, 72), length = Int(h, 76);
        var hash = h.AsSpan(80, 32);
        if (status == (int)MeshResultStatus.UnsupportedGeometry)
        {
            Check(diagnostic == UnsupportedDiagnostic, "RESULT_DIAGNOSTIC");
            Check(length == 0 && hash.IndexOfAnyExcept((byte)0) == -1 && payload is null, "RESULT_REJECT_PAYLOAD");
            return new(MeshResultStatus.UnsupportedGeometry, null);
        }
        Check(status == (int)MeshResultStatus.Success, "RESULT_STATUS");
        Check(diagnostic == 0, "RESULT_DIAGNOSTIC");
        Check(length > 0 && length <= expected.MaxPayloadBytes, "RESULT_PAYLOAD_LENGTH");
        Check(payload is not null, "RESULT_PAYLOAD_MISSING");
        var decoded = BoundedMeshPayload.Read(payload!, length, expected.Id, expected.SourceSha256,
            Convert.ToHexString(hash));
        return new(MeshResultStatus.Success, decoded);
    }

    // Writer for the controlled managed-worker experiment.
    public static byte[] Encode(ExpectedMeshRequest expected, MeshResultStatus status, byte[]? payload)
    {
        Check(expected.Id != Guid.Empty && expected.SourceBytes is > 0 and <= MaxSourceBytes &&
            expected.MaxPayloadBytes is > 0 and <= BoundedMeshPayload.MaxBytes &&
            expected.SourceSha256.Length == 64 && expected.SourceSha256.All(Uri.IsHexDigit), "RESULT_EXPECTED");
        Check(status is MeshResultStatus.Success or MeshResultStatus.UnsupportedGeometry, "RESULT_STATUS");
        Check(status == MeshResultStatus.Success
            ? payload is not null && payload.Length > 0 && payload.Length <= expected.MaxPayloadBytes
            : payload is null, "RESULT_WRITE_PAYLOAD");
        byte[] h = new byte[Size];
        Put(h, 0, Magic); Put(h, 4, 1); Put(h, 8, 1);
        expected.Id.ToByteArray().CopyTo(h, 12);
        Convert.FromHexString(expected.SourceSha256).CopyTo(h, 28);
        Put(h, 60, expected.SourceBytes); Put(h, 64, expected.MaxPayloadBytes);
        Put(h, 68, (int)status);
        Put(h, 72, status == MeshResultStatus.UnsupportedGeometry ? UnsupportedDiagnostic : 0);
        if (payload is not null)
        {
            Put(h, 76, payload.Length);
            System.Security.Cryptography.SHA256.HashData(payload).CopyTo(h, 80);
        }
        return h;
    }
    private static int Int(byte[] b, int offset) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(offset));
    private static void Put(byte[] b, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(offset), value);
    private static void Check(bool condition, string code)
    {
        if (!condition) throw new InvalidDataException(code);
    }
}
