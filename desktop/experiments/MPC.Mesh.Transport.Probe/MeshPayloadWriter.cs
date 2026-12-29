using System.Text;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;
using MPC.StepMesh.Preview;

// Source-shared experimental writer. Both executables compile exactly this file.
internal static class MeshPayloadWriter
{
    private const int FaceTextBudget = 64;
    internal sealed record Policy(int Schema, string Producer, string Version, int Normal, int Deviation, double? Chord);
    internal sealed record Sample(int Schema, int MeshFormat, int ContentVersion, Guid Request, Guid Revision,
        string SourceSha256, string ContentSha256, string Root, int Unit, int Frame, Policy Provenance,
        MeshPoint[] Positions, MeshPoint[] Normals, int[] Indices, int[] FaceOrdinals, StepMeshFaceLink[] Faces);
    internal static Sample CreateSample(StepMeshPreview preview, Guid request, string fingerprint)
    {
        var mesh = preview.Mesh;
        var p = mesh.Provenance ?? throw new InvalidOperationException("PROVENANCE_REQUIRED");
        return new Sample(1, MeshSnapshot.FormatVersion, StepMeshContentFingerprint.Version,
            request, mesh.Revision, preview.SourceSha256,
            fingerprint, preview.SourceRoot, (int)mesh.Unit, (int)mesh.Frame,
            new Policy(MeshProvenance.SchemaVersion, p.ProducerId, p.ProducerVersion, (int)p.NormalPolicy,
                (int)p.SurfaceDeviationPolicy, p.MaximumChordalDeviationMillimetres),
            mesh.Positions.ToArray(), mesh.Normals.ToArray(), mesh.TriangleIndices.ToArray(),
            mesh.FaceIndices.ToArray(), preview.Faces.ToArray());
    }

    internal static long StringBytes(string value)
    {
        int count = Encoding.UTF8.GetByteCount(value);
        if (count is <= 0 or > FaceTextBudget) throw new InvalidOperationException("SAMPLE_TEXT_BUDGET");
        return 4L + count;
    }
    private static void WriteText(BinaryWriter w, string value)
    {
        _ = StringBytes(value);
        byte[] bytes = Encoding.UTF8.GetBytes(value);
        w.Write(bytes.Length); w.Write(bytes);
    }
    private static void WritePoints(BinaryWriter w, MeshPoint[] points)
    {
        w.Write(points.Length);
        foreach (var p in points) { w.Write(p.X); w.Write(p.Y); w.Write(p.Z); }
    }
    private static void WriteInts(BinaryWriter w, int[] ints)
    {
        w.Write(ints.Length);
        foreach (int i in ints) w.Write(i);
    }
    internal static byte[] WriteBinary(Sample s)
    {
        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        w.Write(s.Schema); w.Write(s.MeshFormat); w.Write(s.ContentVersion);
        w.Write(s.Request.ToByteArray()); w.Write(s.Revision.ToByteArray());
        w.Write(Convert.FromHexString(s.SourceSha256)); w.Write(Convert.FromHexString(s.ContentSha256));
        WriteText(w, s.Root); w.Write(s.Unit); w.Write(s.Frame);
        w.Write(s.Provenance.Schema); WriteText(w, s.Provenance.Producer); WriteText(w, s.Provenance.Version);
        w.Write(s.Provenance.Normal); w.Write(s.Provenance.Deviation);
        w.Write(s.Provenance.Chord.HasValue);
        if (s.Provenance.Chord is double chord) w.Write(chord);
        WritePoints(w, s.Positions); WritePoints(w, s.Normals);
        WriteInts(w, s.Indices); WriteInts(w, s.FaceOrdinals);
        w.Write(s.Faces.Length);
        foreach (var f in s.Faces) { w.Write(f.Ordinal); w.Write(f.CanonicalFaceId.ToByteArray()); WriteText(w, f.SourceFaceId); }
        w.Flush();
        return stream.ToArray();
    }
}
