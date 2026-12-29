using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MPC.Mesh.Contract;

namespace MPC.Mesh.Contract.Tests;

internal static class VerificationManifestCases
{
    private static readonly byte[] Source = Encoding.UTF8.GetBytes("source-a");
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    // Synthetic qualification, not a STEP source or approved registry.
    private static string Entry => """
        {"sourceSha256":"SOURCE_HASH","sourceBytes":8,"root":"#1","faces":[
          {"id":"#2","sense":"forward","surface":{"family":"plane","origin":[0,0,0],"direction":[0,0,1]}},
          {"id":"#3","sense":"reversed","surface":{"family":"cylinder","origin":[1,2,3],"direction":[0,0,1],"radiusMm":5}},
          {"id":"#4","sense":"forward","surface":{"family":"sphere","origin":[0,0,0],"radiusMm":2}},
          {"id":"#5","sense":"forward","surface":{"family":"cone","origin":[0,0,0],"direction":[0,0,1],"semiAngleRadians":0.1}}
        ]}
        """.Replace("SOURCE_HASH", Hash(Source));

    private static string Json => "{\"schemaVersion\":2,\"sources\":[" + Entry + "]}";
    private static VerificationReferenceManifest Read(string json)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(json);
        return VerificationReferenceManifest.Read(bytes, Hash(bytes));
    }

    internal static void MixedSupportReference()
    {
        var registry = Read(Json);
        Require(registry.Sources.Count == 1 && registry.ManifestSha256 == Hash(Encoding.UTF8.GetBytes(Json)));
        var entry = registry.MatchCapturedSource(Source)!;
        Require(entry.RootId == "#1" && entry.SourceBytes == 8 && entry.SourceSha256 == Hash(Source) && entry.Faces.Count == 4);
        Require(entry.Faces[0].Surface.Family == VerificationSurfaceFamily.Plane &&
            entry.Faces[1].Surface.Family == VerificationSurfaceFamily.Cylinder &&
            entry.Faces[1].Sense == VerificationFaceSense.Reversed &&
            entry.Faces[2].Surface.Family == VerificationSurfaceFamily.Sphere &&
            entry.Faces[3].Surface.Family == VerificationSurfaceFamily.Cone);
        Require(entry.Faces.All(f => f.SourceSha256 == entry.SourceSha256 && f.SourceRootId == entry.RootId));
        Require(entry.Faces[1].Surface.RadiusMillimetres == 5 && entry.Faces[3].Surface.SemiAngleRadians == 0.1);
    }

    internal static void DigestPin()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Json);
        string expected = Hash(bytes);
        Reject("VC_REF_DIGEST", () => VerificationReferenceManifest.Read(Encoding.UTF8.GetBytes(Json + "\n"), expected));
        Reject("VC_REF_DIGEST", () => VerificationReferenceManifest.Read(bytes, expected.ToLowerInvariant()));
        Reject("VC_REF_DIGEST", () => VerificationReferenceManifest.Read(bytes, new string('0', 64)));
    }

    internal static void CapturedByteMatch()
    {
        var registry = Read(Json);
        Require(registry.MatchCapturedSource(Source) is not null);
        Require(registry.MatchCapturedSource(Encoding.UTF8.GetBytes("source-b")) is null);
        Require(registry.MatchCapturedSource(Encoding.UTF8.GetBytes("source-a\n")) is null);
        Require(registry.MatchCapturedSource(Array.Empty<byte>()) is null);
        Require(Read(Json.Replace("\"sourceBytes\":8", "\"sourceBytes\":9")).MatchCapturedSource(Source) is null);
    }

    internal static void ImmutableOwnership()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(Json);
        var registry = VerificationReferenceManifest.Read(bytes, Hash(bytes));
        Array.Fill(bytes, (byte)0);
        var entry = registry.MatchCapturedSource(Source)!;
        Require(entry.Faces.Count == 4);
        bool blocked = false;
        try { ((IDictionary<string, VerificationReferenceSource>)registry.Sources).Clear(); }
        catch (NotSupportedException) { blocked = true; }
        Require(blocked);
        blocked = false;
        try { ((IList<VerificationFaceReference>)entry.Faces).Clear(); }
        catch (NotSupportedException) { blocked = true; }
        Require(blocked && entry.Faces.Count == 4);
    }

    internal static void VersionAndFields()
    {
        Reject("VC_REF_VERSION", () => Read(Json.Replace("\"schemaVersion\":2", "\"schemaVersion\":1")));
        Reject("VC_REF_FIELDS", () => Read(Json.Replace("\"schemaVersion\":2", "\"schemaVersion\":2,\"schemaVersion\":2")));
        Reject("VC_REF_FIELDS", () => Read(Json.Replace("\"schemaVersion\":2", "\"schemaVersion\":2,\"extra\":0")));
        Reject("VC_REF_JSON", () => Read(Json + "x"));
    }

    internal static void DuplicateIdentities()
    {
        Reject("VC_REF_DUPLICATE_SOURCE", () => Read("{\"schemaVersion\":2,\"sources\":[" + Entry + "," + Entry + "]}"));
        Reject("VC_REF_DUPLICATE_FACE", () => Read(Json.Replace("\"id\":\"#3\"", "\"id\":\"#2\"")));
    }

    internal static void StrictSurfaceFields()
    {
        Reject("VC_REF_FAMILY", () => Read(Json.Replace("\"family\":\"cone\"", "\"family\":\"torus\"")));
        Reject("VC_REF_FIELDS", () => Read(Json.Replace("\"radiusMm\":5", "\"radiusMm\":5,\"radiusMm\":5")));
        Reject("VC_REF_FIELDS", () => Read(Json.Replace(",\"radiusMm\":5", "")));
        Reject("VC_REF_FIELDS", () => Read(Json.Replace("\"radiusMm\":2", "\"radiusMm\":2,\"direction\":[0,0,1]")));
    }

    internal static void InvalidValues()
    {
        Reject("VC_REF_VALUE", () => Read(Json.Replace("\"radiusMm\":5", "\"radiusMm\":0")));
        Reject("VC_REF_NUMBER", () => Read(Json.Replace("\"radiusMm\":5", "\"radiusMm\":\"5\"")));
        Reject("VC_REF_POINT", () => Read(Json.Replace("[1,2,3]", "[1,2]")));
        Reject("VC_REF_SENSE", () => Read(Json.Replace("\"sense\":\"reversed\"", "\"sense\":\"unknown\"")));
        Reject("VC_REF_VALUE", () => Read(Json.Replace("\"id\":\"#2\"", "\"id\":\"#0\"")));
        Reject("VC_REF_VALUE", () => Read(Json.Replace(Hash(Source), new string('a', 64))));
    }

    internal static void Bounds()
    {
        Reject("VC_REF_LENGTH", () => VerificationReferenceManifest.Read(Array.Empty<byte>(), ""));
        Reject("VC_REF_LENGTH", () => VerificationReferenceManifest.Read(new byte[VerificationReferenceManifest.MaximumManifestBytes + 1], ""));
        Reject("VC_REF_SOURCE_LENGTH", () => Read(Json.Replace("\"sourceBytes\":8", "\"sourceBytes\":1048577")));
        Reject("VC_REF_ARRAY", () => Read("{\"schemaVersion\":2,\"sources\":[]}"));
        Reject("VC_REF_ARRAY", () => Read("{\"schemaVersion\":2,\"sources\":[" + string.Join(",", Enumerable.Repeat("{}", 65)) + "]}"));
        string manyFaces = Entry[..Entry.IndexOf("\"faces\":[", StringComparison.Ordinal)] +
            "\"faces\":[" + string.Join(",", Enumerable.Repeat("{}", 257)) + "]}";
        Reject("VC_REF_ARRAY", () => Read("{\"schemaVersion\":2,\"sources\":[" + manyFaces + "]}"));
    }

    internal static void MultipleSources()
    {
        byte[] second = Encoding.UTF8.GetBytes("source-b");
        var registry = Read("{\"schemaVersion\":2,\"sources\":[" + Entry + "," + Entry.Replace(Hash(Source), Hash(second)) + "]}");
        Require(registry.Sources.Count == 2 && registry.MatchCapturedSource(second)!.SourceSha256 == Hash(second));
        Require(registry.MatchCapturedSource(Source)!.Faces[0].SourceFaceId == "#2");
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (InvalidDataException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidOperationException("VC_REF_TEST_ASSERTION");
    }
}
