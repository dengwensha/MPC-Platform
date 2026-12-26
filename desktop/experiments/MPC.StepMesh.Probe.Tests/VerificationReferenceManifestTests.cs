using System.Security.Cryptography;
using MPC.Application.Step;
using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.StepMesh.Preview;
using MPC.Topology;
using MPC.Topology.Primitives;
using Xunit.Abstractions;

namespace MPC.StepMesh.Probe.Tests;

// Pinned reference candidate evaluated against a separate canonical import.
// Support geometry only; no mesh producer, trim certification or live admission.
public sealed class VerificationReferenceManifestTests
{
    private const string Pin = "71F893A8DBC325CAC82206D0184B028B67BD472DABCA7AC9D7FA47C22566BF22";
    private const double Eps = 1e-8; // numerical reconciliation, not machining tolerance
    private readonly ITestOutputHelper output;
    public VerificationReferenceManifestTests(ITestOutputHelper output) => this.output = output;

    private static byte[] ManifestBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
        "TestData", "VC01-reference-support.v2.json"));
    private static VerificationReferenceManifest Registry() => VerificationReferenceManifest.Read(ManifestBytes(), Pin);
    private static byte[] Source(string path) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", path));
    private static StepCanonicalGeometryPreview Import(byte[] bytes)
    {
        var r = StepCanonicalGeometryPreviewService.ImportCaptured(bytes);
        Assert.True(r.Succeeded, r.DiagnosticCode);
        return Assert.IsType<StepCanonicalGeometryPreview>(r.Geometry);
    }

    [Theory]
    [InlineData("Step/Golden/T003_CYLINDER.step", "A78EBDD2613C4E9D7897B0FAA60061D0B8212BC685CE4480D9963C267E3D4E65", 9270, "#98", 4)]
    [InlineData("T003_OBLIQUE_R50.step", "B36C53660B5BEAFC2BFEF4331984EB602C033066F735E8D9A67B02224287AB05", 9136, "#98", 4)]
    [InlineData("Step/Golden/T002_SPHERE.step", "AB1155D291C0C0284B76F80077471C44DB33DD3A593034DD036041A0525C0193", 5798, "#2", 2)]
    [InlineData("RU-QuarterCone.step", "56A5E3EE6C44C83026708346467B284E20B7BB553C1AF28152524381014E95A2", 4005, "#1000", 5)]
    [InlineData("RU-QuarterCone-45-Oblique.step", "71BB757278C22B7D9B116EE15037B7B53EEB8665BC673025514DF3FFC7A87937", 5039, "#1000", 5)]
    [InlineData("RU-QuarterCone-5-Z.step", "00D90535E2230FA5222C80D5196E70C191EF20AC3C5E709B39B67F73446375D0", 4216, "#1000", 5)]
    [InlineData("RU-QuarterCone-5-Oblique.step", "504BCF27AA85D1F3A44B7E0114D97D772C18C019812D44AA34288690D1F0983B", 5046, "#1000", 5)]
    public void ActualSourceAndIndependentImportMatch(string path, string sha, int bytes, string root, int faces)
    {
        var captured = Source(path);
        Assert.Equal(bytes, captured.Length);
        Assert.Equal(sha, Convert.ToHexString(SHA256.HashData(captured)));
        var registry = Registry();
        var reference = Assert.IsType<VerificationReferenceSource>(registry.MatchCapturedSource(captured));
        Assert.Equal(sha, reference.SourceSha256);
        Assert.Equal(root, reference.RootId);
        Assert.Equal(faces, reference.Faces.Count);
        Verify(Import(captured), reference);
        CompareLegacy(reference);
        string record = $"VC01_SUPPORT_REFERENCE_PASS source_sha256={sha} bytes={bytes} root={root} faces={faces} manifest_sha256={Pin}";
        output.WriteLine(record);
        string? dir = Environment.GetEnvironmentVariable("MPC_STEP_MESH_EVIDENCE_DIR");
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, $"vc01-reference-{sha}.txt"), record + Environment.NewLine);
        }
    }

    [Fact]
    public void ExactlySevenSourcesAndThirtyFaces()
    {
        var registry = Registry();
        Assert.Equal(7, registry.Sources.Count);
        Assert.Equal(30, registry.Sources.Values.Sum(r => r.Faces.Count));
        Assert.Equal(20, registry.Sources.Values.SelectMany(r => r.Faces).Count(f => f.Surface.Family == VerificationSurfaceFamily.Plane));
        Assert.Equal(4, registry.Sources.Values.SelectMany(r => r.Faces).Count(f => f.Surface.Family == VerificationSurfaceFamily.Cylinder));
        Assert.Equal(2, registry.Sources.Values.SelectMany(r => r.Faces).Count(f => f.Surface.Family == VerificationSurfaceFamily.Sphere));
        Assert.Equal(4, registry.Sources.Values.SelectMany(r => r.Faces).Count(f => f.Surface.Family == VerificationSurfaceFamily.Cone));
    }

    [Fact]
    public void MutatedManifestAndSourceRejected()
    {
        Assert.Equal("VC_REF_DIGEST", Assert.Throws<InvalidDataException>(() =>
            VerificationReferenceManifest.Read(ManifestBytes().Append((byte)10).ToArray(), Pin)).Message);
        var registry = Registry();
        byte[] source = Source("Step/Golden/T003_CYLINDER.step");
        Assert.NotNull(registry.MatchCapturedSource(source));
        Assert.Null(registry.MatchCapturedSource(source.Append((byte)10).ToArray()));
        source[0] ^= 1;
        Assert.Null(registry.MatchCapturedSource(source));
    }

    [Fact]
    public void WrongReferenceAndSourceFaceRejected()
    {
        byte[] source = Source("Step/Golden/T003_CYLINDER.step");
        var registry = Registry();
        var reference = registry.MatchCapturedSource(source)!;
        var g = Import(source);
        var curved = reference.Faces.First(f => f.Surface.Family == VerificationSurfaceFamily.Cylinder);
        var wrong = new VerificationFaceReference(reference.SourceSha256, reference.RootId, curved.SourceFaceId,
            curved.Sense, VerificationSurfaceReference.Cylinder(curved.Surface.Origin, curved.Surface.Direction!.Value, 49));
        Assert.Equal("VC01_SUPPORT_CYLINDER", Assert.Throws<InvalidDataException>(() =>
            VerifyFace(g, wrong)).Message);
        var missing = new VerificationFaceReference(reference.SourceSha256, reference.RootId, "#999999",
            curved.Sense, curved.Surface);
        Assert.Equal("VC01_SUPPORT_FACE", Assert.Throws<InvalidDataException>(() => VerifyFace(g, missing)).Message);
        var other = registry.MatchCapturedSource(Source("T003_OBLIQUE_R50.step"))!;
        Assert.Equal("VC01_SUPPORT_SOURCE", Assert.Throws<InvalidDataException>(() => Verify(g, other)).Message);
    }

    private static void CompareLegacy(VerificationReferenceSource reference)
    {
        var cylinder = ReviewedCylinderReferences.Find(reference.SourceSha256);
        if (cylinder is not null)
        {
            Assert.Equal(cylinder.Root, reference.RootId);
            Assert.Equal(cylinder.Faces.Select(f => f.SourceId), reference.Faces.Select(f => f.SourceFaceId));
            foreach (var f in reference.Faces.Where(f => f.Surface.Family == VerificationSurfaceFamily.Cylinder))
                Assert.Equal(cylinder.RadiusMm, f.Surface.RadiusMillimetres!.Value, 10);
            return;
        }
        var cone = ReviewedConicalReferences.Find(reference.SourceSha256);
        if (cone is not null)
        {
            Assert.Equal(cone.Root, reference.RootId);
            Assert.Equal(cone.Faces.Select(f => f.SourceId), reference.Faces.Select(f => f.SourceFaceId));
            var support = reference.Faces.Single(f => f.Surface.Family == VerificationSurfaceFamily.Cone).Surface;
            Require(Near(support.Origin, cone.Apex) && Near(support.Direction!.Value, cone.Axis) &&
                Math.Abs(support.SemiAngleRadians!.Value - cone.SemiAngleRadians) <= Eps, "VC01_SUPPORT_LEGACY_CONE");
            return;
        }
        Assert.Equal(StepMeshPreviewService.ReviewedSphereSourceFingerprint, reference.SourceSha256);
        Assert.Equal(2, reference.Faces.Count);
    }

    private static void Verify(StepCanonicalGeometryPreview g, VerificationReferenceSource reference)
    {
        Require(g.Fingerprint == reference.SourceSha256 && g.Root == reference.RootId, "VC01_SUPPORT_SOURCE");
        Require(g.SourceFaces.Count == reference.Faces.Count &&
            g.Assembly.Topology.Faces.Count == reference.Faces.Count &&
            g.SourceFaces.Values.Select(f => f.Id).Distinct().Count() == reference.Faces.Count, "VC01_SUPPORT_FACE_COUNT");
        foreach (var f in reference.Faces) VerifyFace(g, f);
    }

    private static void VerifyFace(StepCanonicalGeometryPreview g, VerificationFaceReference r)
    {
        Require(g.SourceFaces.ContainsKey(r.SourceFaceId), "VC01_SUPPORT_FACE");
        var face = g.SourceFaces[r.SourceFaceId];
        Require((face.Orientation == FaceOrientation.Forward) == (r.Sense == VerificationFaceSense.Forward), "VC01_SUPPORT_SENSE");
        var s = r.Surface;
        switch (face.Surface)
        {
            case Plane3D plane when s.Family == VerificationSurfaceFamily.Plane:
                Require(Near(P(plane.Origin), s.Origin) && Near(V(plane.Normal), s.Direction!.Value), "VC01_SUPPORT_PLANE");
                break;
            case Cylinder3D cylinder when s.Family == VerificationSurfaceFamily.Cylinder:
                var axis = s.Direction!.Value;
                Require(Norm(Cross(V(cylinder.AxisDirection), axis)) <= Eps &&
                    Norm(Cross(Sub(P(cylinder.AxisOrigin), s.Origin), axis)) <= Eps &&
                    Math.Abs(cylinder.Radius - s.RadiusMillimetres!.Value) <= Eps, "VC01_SUPPORT_CYLINDER");
                break;
            case Sphere3D sphere when s.Family == VerificationSurfaceFamily.Sphere:
                Require(Near(P(sphere.Center), s.Origin) &&
                    Math.Abs(sphere.Radius - s.RadiusMillimetres!.Value) <= Eps, "VC01_SUPPORT_SPHERE");
                break;
            case Cone3D cone when s.Family == VerificationSurfaceFamily.Cone:
                Require(Near(P(cone.Apex), s.Origin) && Near(V(cone.AxisDirection), s.Direction!.Value) &&
                    Math.Abs(cone.SemiAngle - s.SemiAngleRadians!.Value) <= Eps, "VC01_SUPPORT_CONE");
                break;
            default: throw new InvalidDataException("VC01_SUPPORT_FAMILY");
        }
    }

    private static MeshPoint P(Point3D p) => new(p.X, p.Y, p.Z);
    private static MeshPoint V(Vector3D p) => new(p.X, p.Y, p.Z);
    private static MeshPoint Sub(MeshPoint a, MeshPoint b) => new(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) => new(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
    private static double Norm(MeshPoint p) => Math.Sqrt(p.X*p.X+p.Y*p.Y+p.Z*p.Z);
    private static bool Near(MeshPoint a, MeshPoint b) => Norm(Sub(a,b)) <= Eps;
    private static void Require(bool ok, string code) { if (!ok) throw new InvalidDataException(code); }
}
