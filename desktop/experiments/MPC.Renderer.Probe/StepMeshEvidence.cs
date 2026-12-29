using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using MPC.Mesh.Contract;
using MPC.StepMesh.Evidence;

namespace MPC.Renderer.Probe;

// Fixture-specific CI evidence consumer, NOT a general STEP or public mesh importer.
internal sealed class StepMeshEvidence
{
    internal const string SourceFingerprint = "31F929F53E53A321399BDF0E6691A0DA34B8DF12F55BC73AB6EFBA458555751B";
    internal MeshSnapshot Snapshot { get; }
    internal string MeshSha256 { get; }
    internal string MeshContentSha256 { get; }
    internal string SourceSha256 => SourceFingerprint;
    internal const string SourceRoot = "#63";

    private StepMeshEvidence(MeshSnapshot snapshot, string meshSha256, string meshContentSha256)
    {
        Snapshot = snapshot;
        MeshSha256 = meshSha256;
        MeshContentSha256 = meshContentSha256;
    }

    internal static StepMeshEvidence Load(string directory)
    {
        var path = Path.Combine(directory, "t001-step-mesh.json");
        var hashPath = Path.Combine(directory, "t001-step-mesh.sha256");
        byte[] bytes = ReadBounded(path, 65536);
        string hash = Encoding.UTF8.GetString(ReadBounded(hashPath, 256)).TrimStart('\uFEFF').Trim();
        var evidence = Parse(bytes, hash);
        VerifyRejections(bytes, hash);
        return evidence;
    }

    private static byte[] ReadBounded(string path, int cap)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length <= 0 || stream.Length > cap)
            throw new InvalidOperationException("STEP_EVIDENCE_SIZE");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidOperationException("STEP_EVIDENCE_SIZE");
        return bytes;
    }

    private static StepMeshEvidence Parse(byte[] bytes, string expectedHash)
    {
        string actual = Convert.ToHexString(SHA256.HashData(bytes));
        Require(StringComparer.OrdinalIgnoreCase.Equals(actual, expectedHash), "STEP_EVIDENCE_HASH");
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        Require(root.GetProperty("SchemaVersion").GetInt32() == 3 &&
            root.GetProperty("SourceSha256").GetString() == SourceFingerprint &&
            root.GetProperty("SourceRoot").GetString() == SourceRoot &&
            root.GetProperty("LengthUnit").GetString() == "Millimetre" &&
            root.GetProperty("Frame").GetString() == "RightHandedZUp", "STEP_EVIDENCE_METADATA");
        var revision = root.GetProperty("Revision").GetGuid();
        MeshPoint[] positions = Points(root.GetProperty("Positions"), 24);
        MeshPoint[] normals = Points(root.GetProperty("Normals"), 24);
        int[] indices = Integers(root.GetProperty("TriangleIndices"), 36);
        int[] faceIndices = Integers(root.GetProperty("FaceIndices"), 12);
        // T001 is a fixture-specific evidence path, not arbitrary producer admission.
        Require(root.TryGetProperty("Provenance", out var producer) && producer.ValueKind == JsonValueKind.Object &&
            producer.TryGetProperty("SchemaVersion", out var schema) && schema.ValueKind == JsonValueKind.Number &&
            schema.TryGetInt32(out int schemaVersion) && schemaVersion == MeshProvenance.SchemaVersion &&
            MatchesString(producer, "ProducerId", "mpc.planar.legacy") && MatchesString(producer, "ProducerVersion", "1") &&
            MatchesString(producer, "NormalPolicy", "Flat") && MatchesString(producer, "SurfaceDeviationPolicy", "PlanarNotApplicable") &&
            producer.TryGetProperty("MaximumChordalDeviationMillimetres", out var chord) && chord.ValueKind == JsonValueKind.Null,
            "STEP_EVIDENCE_PROVENANCE");
        var provenance = new MeshProvenance("mpc.planar.legacy", "1", MeshNormalPolicy.Flat,
            MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        var snapshot = new MeshSnapshot(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, positions, indices, normals, faceIndices, provenance);
        var bounds = root.GetProperty("Bounds");
        Require(Point(bounds.GetProperty("Minimum")) == snapshot.Bounds.Minimum &&
            Point(bounds.GetProperty("Maximum")) == snapshot.Bounds.Maximum, "STEP_EVIDENCE_BOUNDS");
        Require(Near(snapshot.Bounds.Minimum.X,-50) && Near(snapshot.Bounds.Minimum.Y,-40) &&
            Near(snapshot.Bounds.Minimum.Z,0) && Near(snapshot.Bounds.Maximum.X,50) &&
            Near(snapshot.Bounds.Maximum.Y,40) && Near(snapshot.Bounds.Maximum.Z,20), "STEP_EVIDENCE_BOUNDS");
        string[] expectedFaces = ["#8", "#30", "#62", "#76", "#143", "#174"];
        var faces = root.GetProperty("Faces").EnumerateArray().ToArray();
        Require(faces.Length == 6, "STEP_EVIDENCE_FACES");
        var identities = faces.Select(face => face.GetProperty("CanonicalFaceId").GetGuid()).ToArray();
        Require(identities.All(id => id != Guid.Empty) && identities.Distinct().Count() == 6, "STEP_EVIDENCE_FACES");
        for (int i = 0; i < faces.Length; i++)
        {
            Require(faces[i].GetProperty("Ordinal").GetInt32() == i &&
                faces[i].GetProperty("SourceFaceId").GetString() == expectedFaces[i] &&
                faceIndices.Count(index => index == i) == 2, "STEP_EVIDENCE_FACES");
        }
        // Independently measure the actual double buffers. Do not trust supplied totals.
        double area = 0, volume = 0;
        MeshPoint anchor = positions[0];
        MeshPoint center = new(0, 0, 10);
        MeshPoint[] expectedNormals = [new(1,0,0),new(0,1,0),new(-1,0,0),new(0,-1,0),new(0,0,1),new(0,0,-1)];
        for (int i = 0; i < faceIndices.Length; i++)
        {
            int ai = indices[3*i], bi = indices[3*i+1], ci = indices[3*i+2];
            var a = positions[ai]; var b = positions[bi]; var c = positions[ci];
            MeshPoint n = expectedNormals[faceIndices[i]];
            Require(normals[ai] == n && normals[bi] == n && normals[ci] == n, "STEP_EVIDENCE_NORMAL");
            var cross = Cross(Subtract(b,a), Subtract(c,a));
            Require(Dot(cross,n) > 0 && Dot(n,Subtract(a,center)) > 0, "STEP_EVIDENCE_WINDING");
            area += Math.Sqrt(Dot(cross,cross))/2;
            volume += Dot(Subtract(a,anchor), Cross(Subtract(b,anchor),Subtract(c,anchor)))/6;
        }
        Require(Near(area,23200) && Near(volume,160000) &&
            Near(root.GetProperty("Area").GetDouble(),area) &&
            Near(root.GetProperty("SignedVolume").GetDouble(),volume), "STEP_EVIDENCE_METRICS");
        string contentHash = StepMeshContentFingerprint.Compute(snapshot);
        Require(root.GetProperty("MeshContentFingerprintVersion").GetInt32() == StepMeshContentFingerprint.Version &&
            root.GetProperty("MeshContentSha256").GetString() == contentHash, "STEP_EVIDENCE_CONTENT_HASH");
        return new StepMeshEvidence(snapshot, actual, contentHash);
    }

    private static bool MatchesString(JsonElement parent, string name, string value) =>
        parent.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String && property.GetString() == value;

    private static MeshPoint[] Points(JsonElement array, int count)
    {
        Require(array.GetArrayLength() == count, "STEP_EVIDENCE_COUNT");
        return array.EnumerateArray().Select(Point).ToArray();
    }
    private static int[] Integers(JsonElement array, int count)
    {
        Require(array.GetArrayLength() == count, "STEP_EVIDENCE_COUNT");
        return array.EnumerateArray().Select(x => x.GetInt32()).ToArray();
    }
    private static MeshPoint Point(JsonElement p) =>
        new(p.GetProperty("X").GetDouble(), p.GetProperty("Y").GetDouble(), p.GetProperty("Z").GetDouble());
    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    private static bool Near(double a,double b) => Math.Abs(a-b) <= 1e-7;
    private static void Require(bool condition,string code)
    {
        if (!condition) throw new InvalidOperationException(code);
    }

    private static void VerifyRejections(byte[] bytes, string hash)
    {
        Expect(() => Parse(bytes, new string('0',64)), "STEP_EVIDENCE_HASH");
        // A recomputed transport hash must not admit the previously observed
        // Windows CRLF source identity after the canonical-byte policy.
        var oldSource = JsonNode.Parse(bytes)!.AsObject();
        oldSource["SourceSha256"] = "A7270A9C6A1ACFB9769BF6AFCF6C1EA527E0FA80610C11931F68884498E76716";
        ExpectChanged(oldSource, "STEP_EVIDENCE_METADATA");
        var metadata = JsonNode.Parse(bytes)!.AsObject();
        metadata["LengthUnit"] = "Metre";
        ExpectChanged(metadata, "STEP_EVIDENCE_METADATA");
        var face = JsonNode.Parse(bytes)!.AsObject();
        face["Faces"]![0]!["SourceFaceId"] = "#999";
        ExpectChanged(face, "STEP_EVIDENCE_FACES");
        var metric = JsonNode.Parse(bytes)!.AsObject();
        metric["SignedVolume"] = 1;
        ExpectChanged(metric, "STEP_EVIDENCE_METRICS");
        var wrongContent = JsonNode.Parse(bytes)!.AsObject();
        wrongContent["MeshContentSha256"] = new string('0', 64);
        ExpectChanged(wrongContent, "STEP_EVIDENCE_CONTENT_HASH");
        var missingProducer = JsonNode.Parse(bytes)!.AsObject();
        missingProducer.Remove("Provenance");
        ExpectChanged(missingProducer, "STEP_EVIDENCE_PROVENANCE");
        var wrongProducer = JsonNode.Parse(bytes)!.AsObject();
        wrongProducer["Provenance"]!["ProducerId"] = "mpc.sphere";
        ExpectChanged(wrongProducer, "STEP_EVIDENCE_PROVENANCE");
        var wrongChord = JsonNode.Parse(bytes)!.AsObject();
        wrongChord["Provenance"]!["MaximumChordalDeviationMillimetres"] = 0.01;
        ExpectChanged(wrongChord, "STEP_EVIDENCE_PROVENANCE");
        // A new revision and new transient canonical face GUIDs must affect
        // transport bytes, but neither may affect the ordered mesh content hash.
        var changedIds = JsonNode.Parse(bytes)!.AsObject();
        changedIds["Revision"] = Guid.NewGuid().ToString();
        foreach (var entry in changedIds["Faces"]!.AsArray())
            entry!["CanonicalFaceId"] = Guid.NewGuid().ToString();
        byte[] changed = Encoding.UTF8.GetBytes(changedIds.ToJsonString());
        string changedHash = Convert.ToHexString(SHA256.HashData(changed));
        var original = Parse(bytes, hash);
        var reparsed = Parse(changed, changedHash);
        Require(original.MeshSha256 != reparsed.MeshSha256 &&
            original.MeshContentSha256 == reparsed.MeshContentSha256, "STEP_EVIDENCE_IDENTITY_SEPARATION");
        Console.WriteLine("STEP_EVIDENCE_REJECTIONS_PASS 9/9");
        Console.WriteLine($"STEP_MESH_CONTENT_IDENTITY_PASS {original.MeshContentSha256}");
    }
    private static void ExpectChanged(JsonObject root, string code)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(root.ToJsonString());
        Expect(() => Parse(bytes, Convert.ToHexString(SHA256.HashData(bytes))), code);
    }
    private static void Expect(Func<StepMeshEvidence> action, string code)
    {
        try { _ = action(); }
        catch (InvalidOperationException e) when (e.Message == code) { return; }
        throw new InvalidOperationException("Expected rejection: " + code);
    }
}
