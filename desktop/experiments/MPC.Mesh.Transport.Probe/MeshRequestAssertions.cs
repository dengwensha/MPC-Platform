using System.Buffers.Binary;
using System.Security.Cryptography;

internal static class MeshRequestAssertions
{
    private static int _positive, _negative;
    public static void Verify(Stream source, Guid id, string sourceHash, bool negatives)
    {
        string dir = Directory.CreateTempSubdirectory("mpc-request-probe-").FullName;
        string headerPath = Path.Combine(dir, MeshRequestStaging.HeaderName);
        string sourcePath = Path.Combine(dir, MeshRequestStaging.SourceName);
        try
        {
            var expected = MeshRequestStaging.Stage(dir, source, id, BoundedMeshPayload.MaxBytes);
            var verified = MeshRequestStaging.Read(dir);
            Require(expected == verified.Request && expected.SourceSha256 == sourceHash &&
                expected.SourceBytes == verified.SourceBytes.Length &&
                Convert.ToHexString(SHA256.HashData(verified.SourceBytes)) == sourceHash);
            _positive++;
            if (!negatives) return;
            byte[] h = File.ReadAllBytes(headerPath);
            byte[] b = verified.SourceBytes;
            Expect("REQUEST_ID", () => MeshRequestStaging.Stage(dir, new MemoryStream(b), Guid.Empty, 1));
            Expect("REQUEST_LIMIT", () => MeshRequestStaging.Stage(dir, new MemoryStream(b), id, 0));
            Expect("REQUEST_LIMIT", () => MeshRequestStaging.Stage(dir, new MemoryStream(b), id, BoundedMeshPayload.MaxBytes + 1));
            Expect("REQUEST_SOURCE_SIZE", () => MeshRequestStaging.Stage(dir, new MemoryStream(), id, 1));
            Expect("REQUEST_SOURCE_SIZE", () => MeshRequestStaging.Stage(dir,
                new MemoryStream(new byte[MeshResultEnvelope.MaxSourceBytes + 1]), id, 1));
            try
            {
                MeshRequestStaging.Stage(dir, new MemoryStream(b), id, 1);
                throw new InvalidOperationException("EXPECTED_CREATE_NEW_REJECTION");
            }
            catch (IOException)
            {
                Require(File.ReadAllBytes(headerPath).SequenceEqual(h) && File.ReadAllBytes(sourcePath).SequenceEqual(b));
                Passed("REQUEST_CREATE_NEW");
            }
            Header("REQUEST_TRUNCATED", h[..^1]);
            Header("REQUEST_TRAILING", [.. h, 0]);
            Mutate("REQUEST_VERSION", 0, 0);
            Mutate("REQUEST_VERSION", 4, 2);
            Mutate("REQUEST_OPERATION", 8, 2);
            var emptyId = (byte[])h.Clone(); Array.Clear(emptyId, 12, 16);
            Header("REQUEST_ID", emptyId);
            Mutate("REQUEST_SOURCE_SIZE", 60, 0);
            Mutate("REQUEST_SOURCE_SIZE", 60, MeshResultEnvelope.MaxSourceBytes + 1);
            Mutate("REQUEST_LIMIT", 64, 0);
            Mutate("REQUEST_LIMIT", 64, BoundedMeshPayload.MaxBytes + 1);
            var wrongHash = (byte[])h.Clone(); wrongHash[28] ^= 1;
            Header("REQUEST_SOURCE_HASH", wrongHash);

            File.WriteAllBytes(headerPath, h);
            Body("REQUEST_SOURCE_TRUNCATED", b[..^1]);
            Body("REQUEST_SOURCE_TRAILING", [.. b, 0]);
            var changed = (byte[])b.Clone(); changed[0] ^= 1;
            Body("REQUEST_SOURCE_HASH", changed);

            void Header(string error, byte[] bytes)
            {
                File.WriteAllBytes(headerPath, bytes);
                Expect(error, () => MeshRequestStaging.Read(dir));
            }
            void Mutate(string error, int at, int value)
            {
                var copy = (byte[])h.Clone();
                BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(at), value);
                Header(error, copy);
            }
            void Body(string error, byte[] bytes)
            {
                File.WriteAllBytes(sourcePath, bytes);
                Expect(error, () => MeshRequestStaging.Read(dir));
            }
        }
        finally
        {
            // Known files in a fresh test directory; do not recursively delete unknown content.
            File.Delete(headerPath); File.Delete(sourcePath); Directory.Delete(dir);
        }
        Require(!Directory.Exists(dir));
    }
    public static void Complete()
    {
        Require(_positive == 2 && _negative == 20);
        Console.WriteLine("MESH_REQUEST_STAGING_PASS positive=2 negative=20");
    }
    private static void Expect(string code, Action action)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message == code) { Passed(code); return; }
        throw new InvalidOperationException("EXPECTED_REQUEST_REJECTION " + code);
    }
    private static void Passed(string code)
    {
        _negative++;
        Console.WriteLine("MESH_REQUEST_REJECTION_PASS " + code);
    }
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("REQUEST_STAGING_ASSERTION");
    }
}
