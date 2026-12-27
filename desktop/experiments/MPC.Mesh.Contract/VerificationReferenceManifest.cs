using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace MPC.Mesh.Contract;

// Support-only candidate metadata, NOT a Worker admission or geometry proof.
public sealed class VerificationReferenceSource
{
    public string SourceSha256 { get; }
    public int SourceBytes { get; }
    public string RootId { get; }
    public IReadOnlyList<VerificationFaceReference> Faces { get; }

    internal VerificationReferenceSource(string sha, int bytes, string root, VerificationFaceReference[] faces)
    {
        SourceSha256 = sha;
        SourceBytes = bytes;
        RootId = root;
        Faces = Array.AsReadOnly((VerificationFaceReference[])faces.Clone());
    }
}

public sealed class VerificationReferenceManifest
{
    public const int SchemaVersion = 2;
    public const int MaximumManifestBytes = 65536;
    public const int MaximumSourceBytes = 1048576;
    public const int MaximumSources = 64;
    public const int MaximumFacesPerSource = 256;
    public const int MaximumTotalFaces = 1024;
    public string ManifestSha256 { get; }
    public IReadOnlyDictionary<string, VerificationReferenceSource> Sources { get; }

    private VerificationReferenceManifest(string hash, Dictionary<string, VerificationReferenceSource> sources)
    {
        ManifestSha256 = hash;
        Sources = new ReadOnlyDictionary<string, VerificationReferenceSource>(sources);
    }

    // Expected SHA must come from a separately reviewed trusted pin, not the manifest.
    public static VerificationReferenceManifest Read(ReadOnlySpan<byte> bytes, string trustedExpectedSha256)
    {
        Check(bytes.Length is > 0 and <= MaximumManifestBytes, "VC_REF_LENGTH");
        byte[] owned = bytes.ToArray();
        string hash = Convert.ToHexString(SHA256.HashData(owned));
        Check(string.Equals(hash, trustedExpectedSha256, StringComparison.Ordinal), "VC_REF_DIGEST");

        try
        {
            using var doc = JsonDocument.Parse(owned, new JsonDocumentOptions { MaxDepth = 12 });
            var root = doc.RootElement;
            Fields(root, "schemaVersion", "sources");
            Check(Integer(root.GetProperty("schemaVersion")) == SchemaVersion, "VC_REF_VERSION");
            var array = root.GetProperty("sources");
            var sources = new Dictionary<string, VerificationReferenceSource>(ArrayCount(array, MaximumSources), StringComparer.Ordinal);
            int total = 0;
            foreach (var entry in array.EnumerateArray())
            {
                Fields(entry, "sourceSha256", "sourceBytes", "root", "faces");
                string sha = Text(entry.GetProperty("sourceSha256"));
                string rootId = Text(entry.GetProperty("root"));
                int size = Integer(entry.GetProperty("sourceBytes"));
                Check(size is > 0 and <= MaximumSourceBytes, "VC_REF_SOURCE_LENGTH");
                Check(!sources.ContainsKey(sha), "VC_REF_DUPLICATE_SOURCE");
                var faceArray = entry.GetProperty("faces");
                int n = ArrayCount(faceArray, MaximumFacesPerSource);
                total += n;
                Check(total <= MaximumTotalFaces, "VC_REF_TOTAL_FACES");
                var faces = new VerificationFaceReference[n];
                var ids = new HashSet<string>(StringComparer.Ordinal);
                int i = 0;
                foreach (var face in faceArray.EnumerateArray())
                {
                    Fields(face, "id", "sense", "surface");
                    string id = Text(face.GetProperty("id"));
                    Check(ids.Add(id), "VC_REF_DUPLICATE_FACE");
                    var sense = Text(face.GetProperty("sense")) switch
                    {
                        "forward" => VerificationFaceSense.Forward,
                        "reversed" => VerificationFaceSense.Reversed,
                        _ => throw new InvalidDataException("VC_REF_SENSE")
                    };
                    faces[i++] = new VerificationFaceReference(sha, rootId, id, sense, Surface(face.GetProperty("surface")));
                }
                sources.Add(sha, new VerificationReferenceSource(sha, size, rootId, faces));
            }
            return new VerificationReferenceManifest(hash, sources);
        }
        catch (JsonException ex) { throw new InvalidDataException("VC_REF_JSON", ex); }
        catch (ArgumentException ex) { throw new InvalidDataException("VC_REF_VALUE", ex); }
    }

    // Actual captured bytes, not a caller-declared digest. A match alone is not proof.
    public VerificationReferenceSource? MatchCapturedSource(ReadOnlySpan<byte> captured)
    {
        if (captured.Length is <= 0 or > MaximumSourceBytes) return null;
        string sha = Convert.ToHexString(SHA256.HashData(captured));
        return Sources.TryGetValue(sha, out var reference) && reference.SourceBytes == captured.Length
            ? reference : null;
    }

    private static VerificationSurfaceReference Surface(JsonElement e)
    {
        Check(e.ValueKind == JsonValueKind.Object && e.TryGetProperty("family", out _), "VC_REF_FIELDS");
        switch (Text(e.GetProperty("family")))
        {
            case "plane":
                Fields(e, "family", "origin", "direction");
                return VerificationSurfaceReference.Plane(Point(e.GetProperty("origin")), Point(e.GetProperty("direction")));
            case "cylinder":
                Fields(e, "family", "origin", "direction", "radiusMm");
                return VerificationSurfaceReference.Cylinder(Point(e.GetProperty("origin")), Point(e.GetProperty("direction")), Number(e.GetProperty("radiusMm")));
            case "sphere":
                Fields(e, "family", "origin", "radiusMm");
                return VerificationSurfaceReference.Sphere(Point(e.GetProperty("origin")), Number(e.GetProperty("radiusMm")));
            case "cone":
                Fields(e, "family", "origin", "direction", "semiAngleRadians");
                return VerificationSurfaceReference.Cone(Point(e.GetProperty("origin")), Point(e.GetProperty("direction")), Number(e.GetProperty("semiAngleRadians")));
            default: throw new InvalidDataException("VC_REF_FAMILY");
        }
    }

    private static void Fields(JsonElement e, params string[] names)
    {
        Check(e.ValueKind == JsonValueKind.Object, "VC_REF_FIELDS");
        var remaining = new HashSet<string>(names, StringComparer.Ordinal);
        foreach (var p in e.EnumerateObject()) Check(remaining.Remove(p.Name), "VC_REF_FIELDS");
        Check(remaining.Count == 0, "VC_REF_FIELDS");
    }

    private static int ArrayCount(JsonElement e, int max)
    {
        Check(e.ValueKind == JsonValueKind.Array, "VC_REF_ARRAY");
        int n = e.GetArrayLength();
        Check(n > 0 && n <= max, "VC_REF_ARRAY");
        return n;
    }

    private static string Text(JsonElement e)
    {
        Check(e.ValueKind == JsonValueKind.String, "VC_REF_STRING");
        return e.GetString()!;
    }

    private static int Integer(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int value))
            throw new InvalidDataException("VC_REF_INTEGER");
        return value;
    }

    private static double Number(JsonElement e)
    {
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetDouble(out double value) || !double.IsFinite(value))
            throw new InvalidDataException("VC_REF_NUMBER");
        return value;
    }

    private static MeshPoint Point(JsonElement e)
    {
        Check(e.ValueKind == JsonValueKind.Array && e.GetArrayLength() == 3, "VC_REF_POINT");
        return new MeshPoint(Number(e[0]), Number(e[1]), Number(e[2]));
    }

    private static void Check(bool ok, string code)
    {
        if (!ok) throw new InvalidDataException(code);
    }
}
