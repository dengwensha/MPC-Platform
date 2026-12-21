using System.Buffers.Binary;
using System.Security.Cryptography;

internal sealed record VerifiedMeshInput(ExpectedMeshRequest Request, byte[] SourceBytes);

// Fixed-file prototype. No worker-supplied paths, process launch or ACL/sandbox claim.
// The caller controls the staging directory and must ensure exclusive stable access.
internal static class MeshRequestStaging
{
    public const int HeaderSize = 68;
    public const string HeaderName = "request.bin";
    public const string SourceName = "source.step";
    private const int Magic = 0x3151504D; // MPQ1
    private const int SourceLimit = MeshResultEnvelope.MaxSourceBytes;

    public static ExpectedMeshRequest Stage(string ownedDirectory, Stream source, Guid id, int maxPayloadBytes)
    {
        Check(id != Guid.Empty, "REQUEST_ID");
        Check(maxPayloadBytes is > 0 and <= BoundedMeshPayload.MaxBytes, "REQUEST_LIMIT");
        // Capture without seeking or relying on Stream.Length; one overflow sentinel.
        byte[] buffer = new byte[SourceLimit + 1];
        int used = 0;
        while (used < buffer.Length)
        {
            int n = source.Read(buffer, used, Math.Min(8192, buffer.Length - used));
            if (n == 0) break;
            used += n;
        }
        Check(used is > 0 and <= SourceLimit, "REQUEST_SOURCE_SIZE");
        var expected = new ExpectedMeshRequest(id, Convert.ToHexString(SHA256.HashData(buffer.AsSpan(0, used))),
            used, maxPayloadBytes);
        // Caller owns the directory; CreateNew rejects pre-existing fixed files.
        // No launch until both files are closed and Stage returns successfully.
        using (var output = new FileStream(Path.Combine(ownedDirectory, SourceName), FileMode.CreateNew,
            FileAccess.Write, FileShare.None))
            output.Write(buffer, 0, used);
        using (var output = new FileStream(Path.Combine(ownedDirectory, HeaderName), FileMode.CreateNew,
            FileAccess.Write, FileShare.None))
            output.Write(Encode(expected));
        return expected;
    }

    public static VerifiedMeshInput Read(string ownedDirectory)
    {
        byte[] header = new byte[HeaderSize];
        using (var input = new FileStream(Path.Combine(ownedDirectory, HeaderName), FileMode.Open,
            FileAccess.Read, FileShare.Read))
        {
            Exact(input, header, "REQUEST_TRUNCATED");
            Check(input.ReadByte() == -1, "REQUEST_TRAILING");
        }
        Check(Int(header, 0) == Magic && Int(header, 4) == 1, "REQUEST_VERSION");
        Check(Int(header, 8) == 1, "REQUEST_OPERATION");
        var id = new Guid(header.AsSpan(12, 16));
        Check(id != Guid.Empty, "REQUEST_ID");
        var hash = Convert.ToHexString(header.AsSpan(28, 32));
        int size = Int(header, 60), max = Int(header, 64);
        Check(size is > 0 and <= SourceLimit, "REQUEST_SOURCE_SIZE");
        Check(max is > 0 and <= BoundedMeshPayload.MaxBytes, "REQUEST_LIMIT");
        var bytes = new byte[size];
        using (var input = new FileStream(Path.Combine(ownedDirectory, SourceName), FileMode.Open,
            FileAccess.Read, FileShare.Read))
        {
            Exact(input, bytes, "REQUEST_SOURCE_TRUNCATED");
            Check(input.ReadByte() == -1, "REQUEST_SOURCE_TRAILING");
        }
        Check(Convert.ToHexString(SHA256.HashData(bytes)) == hash, "REQUEST_SOURCE_HASH");
        // Downstream must consume these captured verified bytes, not reopen the file.
        return new(new(id, hash, size, max), bytes);
    }

    private static byte[] Encode(ExpectedMeshRequest expected)
    {
        byte[] header = new byte[HeaderSize];
        Put(header, 0, Magic); Put(header, 4, 1); Put(header, 8, 1);
        expected.Id.ToByteArray().CopyTo(header, 12);
        Convert.FromHexString(expected.SourceSha256).CopyTo(header, 28);
        Put(header, 60, expected.SourceBytes); Put(header, 64, expected.MaxPayloadBytes);
        return header;
    }
    private static int Int(byte[] b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(at));
    private static void Put(byte[] b, int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(at), value);
    private static void Exact(Stream input, byte[] bytes, string error)
    {
        try { input.ReadExactly(bytes); }
        catch (EndOfStreamException) { throw new InvalidDataException(error); }
    }
    private static void Check(bool condition, string code)
    {
        if (!condition) throw new InvalidDataException(code);
    }
}
