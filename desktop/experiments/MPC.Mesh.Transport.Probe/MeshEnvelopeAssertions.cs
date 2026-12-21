using System.Buffers.Binary;
using MPC.StepMesh.Preview;

internal static class MeshEnvelopeAssertions
{
    private static int _positive, _negative;
    public static void Verify(byte[] bytes, Guid request, StepMeshPreview preview, string fingerprint,
        int sourceBytes, bool negatives)
    {
        var expected = new ExpectedMeshRequest(request, preview.SourceSha256, sourceBytes, BoundedMeshPayload.MaxBytes);
        var header = MeshResultEnvelope.FixtureHeader(expected, MeshResultStatus.Success, bytes);
        var result = Read(header, bytes);
        Require(result.Status == MeshResultStatus.Success && result.Payload is { } decoded &&
            decoded.ContentSha256 == fingerprint && decoded.Mesh.TriangleCount == preview.Mesh.TriangleCount);
        _positive++;
        if (!negatives) return;

        // Synthetic rejection response, not a new geometry admission or actual worker call.
        var rejected = MeshResultEnvelope.FixtureHeader(expected, MeshResultStatus.UnsupportedGeometry, null);
        var denial = Read(rejected, null);
        Require(denial.Status == MeshResultStatus.UnsupportedGeometry && denial.Payload is null);
        _positive++;

        Expect("RESULT_STALE", () => Read(header, bytes, current: false));
        Expect("RESULT_STALE", () => Read(header, bytes, cancelled: true));
        Expect("RESULT_TERMINAL", () => Read(header, bytes, terminal: false));
        Expect("RESULT_EXIT", () => Read(header, bytes, exit: 1));
        Expect("RESULT_EXIT", () => Read(rejected, null, exit: 1));
        Expect("RESULT_TRUNCATED", () => Read(header[..^1], bytes));
        Expect("RESULT_TRAILING", () => Read([.. header, 0], bytes));
        Mutate("RESULT_VERSION", 0, 0);
        Mutate("RESULT_VERSION", 4, 2);
        Mutate("RESULT_OPERATION", 8, 2);
        var wrongRequest = (byte[])header.Clone(); wrongRequest[12] ^= 1;
        Expect("RESULT_REQUEST", () => Read(wrongRequest, bytes));
        var wrongSource = (byte[])header.Clone(); wrongSource[28] ^= 1;
        Expect("RESULT_SOURCE", () => Read(wrongSource, bytes));
        Mutate("RESULT_LIMITS", 60, sourceBytes + 1);
        Mutate("RESULT_LIMITS", 64, BoundedMeshPayload.MaxBytes + 1);
        Mutate("RESULT_STATUS", 68, 99);
        Mutate("RESULT_DIAGNOSTIC", 72, 1);
        Mutate("RESULT_PAYLOAD_LENGTH", 76, 0);
        Mutate("RESULT_PAYLOAD_LENGTH", 76, BoundedMeshPayload.MaxBytes + 1);
        Expect("RESULT_PAYLOAD_MISSING", () => Read(header, null));
        Expect("RESULT_REJECT_PAYLOAD", () => Read(rejected, bytes));
        var badRejection = (byte[])rejected.Clone(); badRejection[80] = 1;
        Expect("RESULT_REJECT_PAYLOAD", () => Read(badRejection, null));
        var badDiagnostic = (byte[])rejected.Clone(); Put(badDiagnostic, 72, 0);
        Expect("RESULT_DIAGNOSTIC", () => Read(badDiagnostic, null));
        var badHash = (byte[])header.Clone(); badHash[80] ^= 1;
        Expect("TRANSPORT_PAYLOAD_HASH", () => Read(badHash, bytes));
        Expect("TRANSPORT_TRUNCATED", () => Read(header, bytes[..^1]));
        Expect("TRANSPORT_TRAILING", () => Read(header, [.. bytes, 0]));

        MeshTransportResult Read(byte[] h, byte[]? body, int exit = 0, bool terminal = true,
            bool current = true, bool cancelled = false)
        {
            using var headerStream = new MemoryStream(h, writable: false);
            using var bodyStream = body is null ? null : new MemoryStream(body, writable: false);
            return MeshResultEnvelope.Read(headerStream, bodyStream, expected, exit, terminal, current, cancelled);
        }
        void Mutate(string error, int offset, int value)
        {
            var h = (byte[])header.Clone(); Put(h, offset, value);
            Expect(error, () => Read(h, bytes));
        }
    }
    public static void Complete()
    {
        Require(_positive == 3 && _negative == 25);
        Console.WriteLine("MESH_RESULT_ENVELOPE_PASS positive=3 negative=25");
    }
    private static void Put(byte[] b, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(offset), value);
    private static void Expect(string code, Action action)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message == code)
        {
            _negative++;
            Console.WriteLine("MESH_RESULT_REJECTION_PASS " + code);
            return;
        }
        throw new InvalidOperationException("EXPECTED_RESULT_REJECTION " + code);
    }
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("RESULT_ENVELOPE_ASSERTION");
    }
}
