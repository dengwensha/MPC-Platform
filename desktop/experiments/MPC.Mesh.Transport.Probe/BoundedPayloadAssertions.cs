using System.Buffers.Binary;
using System.Security.Cryptography;
using MPC.StepMesh.Preview;

internal static class BoundedPayloadAssertions
{
    private static int _positive, _negative;
    public static void Verify(byte[] bytes, Guid request, StepMeshPreview preview, string fingerprint, bool negatives)
    {
        var decoded = Decode(bytes);
        var m = decoded.Mesh;
        var original = preview.Mesh;
        var p = m.Provenance!;
        var q = original.Provenance!;
        Require(decoded.Request == request && decoded.SourceSha256 == preview.SourceSha256 &&
            decoded.SourceRoot == preview.SourceRoot && decoded.ContentSha256 == fingerprint &&
            m.Revision == original.Revision && m.Unit == original.Unit && m.Frame == original.Frame &&
            m.Positions.SequenceEqual(original.Positions) && m.Normals.SequenceEqual(original.Normals) &&
            m.TriangleIndices.SequenceEqual(original.TriangleIndices) && m.FaceIndices.SequenceEqual(original.FaceIndices) &&
            decoded.Faces.SequenceEqual(preview.Faces) &&
            p.ProducerId == q.ProducerId && p.ProducerVersion == q.ProducerVersion &&
            p.NormalPolicy == q.NormalPolicy && p.SurfaceDeviationPolicy == q.SurfaceDeviationPolicy &&
            p.MaximumChordalDeviationMillimetres == q.MaximumChordalDeviationMillimetres);
        _positive++;
        if (!negatives) return;
        Expect("TRANSPORT_LENGTH", () => Decode(bytes, length: 0));
        Expect("TRANSPORT_LENGTH", () => Decode(bytes, length: BoundedMeshPayload.MaxBytes + 1));
        Expect("TRANSPORT_PAYLOAD_HASH", () => Decode(bytes, digest: new string('0', 64)));
        Expect("TRANSPORT_TRUNCATED", () => Decode(bytes[..^1], length: bytes.Length));
        Expect("TRANSPORT_TRAILING", () => Decode([.. bytes, 0], length: bytes.Length));
        Mutate("TRANSPORT_VERSION", b => Put(b, 0, 2));
        Mutate("TRANSPORT_REQUEST", b => b[12] ^= 1);
        Mutate("TRANSPORT_REVISION", b => Array.Clear(b, 28, 16));
        Mutate("TRANSPORT_SOURCE", b => b[44] ^= 1);
        Mutate("TRANSPORT_CONTENT_HASH", b => b[76] ^= 1);
        Mutate("TRANSPORT_TEXT", b => Put(b, 108, int.MaxValue));
        Mutate("TRANSPORT_TEXT", b => b[112] = 255);
        int unit = 112 + At(bytes, 108);
        Mutate("TRANSPORT_UNIT_FRAME", b => Put(b, unit, 1));
        int producer = unit + 12;
        int version = producer + 4 + At(bytes, producer);
        int normal = version + 4 + At(bytes, version);
        Mutate("TRANSPORT_PROVENANCE", b => Put(b, normal, 999));
        int flag = normal + 8;
        Mutate("TRANSPORT_PROVENANCE", b => b[flag] = 2);
        int positions = flag + 1 + (bytes[flag] == 1 ? 8 : 0);
        Mutate("TRANSPORT_COUNTS", b => Put(b, positions, int.MaxValue));
        Mutate("TRANSPORT_MESH_INVALID", b => BinaryPrimitives.WriteInt64LittleEndian(
            b.AsSpan(positions + 4), BitConverter.DoubleToInt64Bits(double.NaN)));
        int normals = positions + 4 + 24 * At(bytes, positions);
        Mutate("TRANSPORT_COUNTS", b => Put(b, normals, 0));
        int indices = normals + 4 + 24 * At(bytes, normals);
        Mutate("TRANSPORT_MESH_INVALID", b => Put(b, indices + 4, int.MaxValue));
        int ordinals = indices + 4 + 4 * At(bytes, indices);
        Mutate("TRANSPORT_FACE_COVERAGE", b => Put(b, ordinals + 4, int.MaxValue));
        int links = ordinals + 4 + 4 * At(bytes, ordinals);
        Mutate("TRANSPORT_FACE_IDENTITY", b => Array.Clear(b, links + 8, 16));
        Expect("TRANSPORT_TRAILING", () => Decode([.. bytes, 0]));

        DecodedMeshPayload Decode(byte[] payload, int? length = null, string? digest = null)
        {
            using var stream = new MemoryStream(payload, writable: false);
            return BoundedMeshPayload.Read(stream, length ?? payload.Length, request, preview.SourceSha256,
                digest ?? Convert.ToHexString(SHA256.HashData(payload)));
        }
        void Mutate(string code, Action<byte[]> change)
        {
            byte[] copy = (byte[])bytes.Clone();
            change(copy);
            Expect(code, () => Decode(copy));
        }
    }
    public static void Complete()
    {
        Require(_positive == 2 && _negative == 22);
        Console.WriteLine("MESH_TRANSPORT_BOUNDED_READER_PASS positive=2 negative=22");
    }
    private static int At(byte[] b, int offset) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(offset));
    private static void Put(byte[] b, int offset, int value) =>
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(offset), value);
    private static void Expect(string code, Action action)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message == code)
        {
            _negative++;
            Console.WriteLine("MESH_TRANSPORT_REJECTION_PASS " + code);
            return;
        }
        throw new InvalidOperationException("EXPECTED_REJECTION " + code);
    }
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("BOUNDED_READER_ASSERTION");
    }
}
