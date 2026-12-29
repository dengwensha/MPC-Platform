using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

internal sealed record DecodedMeshPayload(Guid Request, string SourceSha256, string SourceRoot,
    string ContentSha256, MeshSnapshot Mesh, IReadOnlyList<StepMeshFaceLink> Faces);

// Experimental bounded reader for a completed, exclusively owned payload stream.
// No process supervision, authentication or geometry certification is implied.
internal static class BoundedMeshPayload
{
    public const int MaxBytes = 16 * 1024 * 1024 + 512;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static DecodedMeshPayload Read(Stream stream, int length, Guid expectedRequest,
        string expectedSource, string expectedDigest)
    {
        Check(length > 0 && length <= MaxBytes, "TRANSPORT_LENGTH");
        Check(expectedRequest != Guid.Empty, "TRANSPORT_REQUEST");
        Check(IsHash(expectedSource) && IsHash(expectedDigest), "TRANSPORT_EXPECTED_HASH");
        var bytes = new byte[length];
        try { stream.ReadExactly(bytes); }
        catch (EndOfStreamException) { throw new InvalidDataException("TRANSPORT_TRUNCATED"); }
        Check(stream.ReadByte() == -1, "TRANSPORT_TRAILING");
        Check(string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), expectedDigest,
            StringComparison.OrdinalIgnoreCase), "TRANSPORT_PAYLOAD_HASH");
        var r = new Cursor(bytes);
        Check(r.Int() == 1 && r.Int() == MeshSnapshot.FormatVersion &&
            r.Int() == StepMeshContentFingerprint.Version, "TRANSPORT_VERSION");
        var request = r.Id();
        Check(request == expectedRequest, "TRANSPORT_REQUEST");
        var revision = r.Id();
        Check(revision != Guid.Empty, "TRANSPORT_REVISION");
        var source = Convert.ToHexString(r.Take(32));
        Check(string.Equals(source, expectedSource, StringComparison.OrdinalIgnoreCase), "TRANSPORT_SOURCE");
        var content = Convert.ToHexString(r.Take(32));
        var root = r.Text();
        var unit = (MeshLengthUnit)r.Int();
        var frame = (MeshCoordinateFrame)r.Int();
        Check(unit == MeshLengthUnit.Millimetre && frame == MeshCoordinateFrame.RightHandedZUp,
            "TRANSPORT_UNIT_FRAME");
        Check(r.Int() == MeshProvenance.SchemaVersion, "TRANSPORT_VERSION");
        var producer = r.Text();
        var version = r.Text();
        var normal = (MeshNormalPolicy)r.Int();
        var deviation = (MeshSurfaceDeviationPolicy)r.Int();
        byte flag = r.Take(1)[0];
        Check(flag <= 1, "TRANSPORT_PROVENANCE");
        double? chord = flag == 1 ? r.Double() : null;
        MeshProvenance provenance;
        try { provenance = new(producer, version, normal, deviation, chord); }
        catch (ArgumentException) { throw new InvalidDataException("TRANSPORT_PROVENANCE"); }
        Check(normal != MeshNormalPolicy.Smooth || deviation != MeshSurfaceDeviationPolicy.PlanarNotApplicable,
            "TRANSPORT_PROVENANCE");
        var positions = r.Points(3, MeshSnapshot.DensePrototypeMaxPositions);
        var normals = r.Points(positions.Length, positions.Length);
        var indices = r.Ints(3, MeshSnapshot.DensePrototypeMaxTriangles * 3, 3);
        int triangles = indices.Length / 3;
        var ordinals = r.Ints(triangles, triangles);
        int count = r.Count(1, triangles, 25);
        var faces = new StepMeshFaceLink[count];
        var ids = new HashSet<Guid>();
        var sourceIds = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int ordinal = r.Int();
            Guid id = r.Id();
            string sourceId = r.Text();
            Check(ordinal == i && id != Guid.Empty && ids.Add(id) && sourceIds.Add(sourceId),
                "TRANSPORT_FACE_IDENTITY");
            faces[i] = new(ordinal, id, sourceId);
        }
        Check(r.Remaining == 0, "TRANSPORT_TRAILING");
        var seen = new bool[count];
        foreach (int ordinal in ordinals)
        {
            Check((uint)ordinal < (uint)count, "TRANSPORT_FACE_COVERAGE");
            seen[ordinal] = true;
        }
        Check(seen.All(x => x), "TRANSPORT_FACE_COVERAGE");
        MeshSnapshot mesh;
        try
        {
            mesh = MeshSnapshot.CreateDensePrototype(revision, unit, frame, positions, indices,
                normals, ordinals, provenance);
        }
        catch (ArgumentException) { throw new InvalidDataException("TRANSPORT_MESH_INVALID"); }
        Check(StepMeshContentFingerprint.Compute(mesh) == content, "TRANSPORT_CONTENT_HASH");
        return new(request, source, root, content, mesh, Array.AsReadOnly(faces));
    }

    private static bool IsHash(string value) => value.Length == 64 && value.All(Uri.IsHexDigit);
    private static void Check(bool condition, string code)
    {
        if (!condition) throw new InvalidDataException(code);
    }
    private ref struct Cursor
    {
        private ReadOnlySpan<byte> _rest;
        public Cursor(ReadOnlySpan<byte> bytes) => _rest = bytes;
        public int Remaining => _rest.Length;
        public ReadOnlySpan<byte> Take(int n)
        {
            Check(n >= 0 && n <= Remaining, "TRANSPORT_TRUNCATED");
            var result = _rest[..n];
            _rest = _rest[n..];
            return result;
        }
        public int Int() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));
        public double Double() => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(Take(8)));
        public Guid Id() => new(Take(16));
        public string Text()
        {
            int n = Int();
            Check(n is > 0 and <= 64, "TRANSPORT_TEXT");
            string value;
            try { value = StrictUtf8.GetString(Take(n)); }
            catch (DecoderFallbackException) { throw new InvalidDataException("TRANSPORT_TEXT"); }
            Check(!string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl), "TRANSPORT_TEXT");
            return value;
        }
        public int Count(int min, int max, int width, int multiple = 1)
        {
            int count = Int();
            Check(count >= min && count <= max && count % multiple == 0, "TRANSPORT_COUNTS");
            Check((long)count * width <= Remaining, "TRANSPORT_TRUNCATED");
            return count;
        }
        public MeshPoint[] Points(int min, int max)
        {
            int n = Count(min, max, 24);
            var points = new MeshPoint[n];
            for (int i = 0; i < n; i++) points[i] = new(Double(), Double(), Double());
            return points;
        }
        public int[] Ints(int min, int max, int multiple = 1)
        {
            int n = Count(min, max, 4, multiple);
            var values = new int[n];
            for (int i = 0; i < n; i++) values[i] = Int();
            return values;
        }
    }
}
