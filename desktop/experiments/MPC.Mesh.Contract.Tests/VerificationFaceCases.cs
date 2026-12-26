using System;
using MPC.Mesh.Contract;

namespace MPC.Mesh.Contract.Tests;

internal static class VerificationFaceCases
{
    private static readonly MeshPoint O = new(0, 0, 0);
    private static readonly MeshPoint Z = new(0, 0, 1);
    private static readonly string Sha = new('A', 64);

    private static VerificationFaceReference Face(VerificationSurfaceReference? surface = null,
        string? sha = null, string root = "#1", string id = "#2",
        VerificationFaceSense sense = VerificationFaceSense.Forward) =>
        new(sha ?? Sha, root, id, sense, surface ?? VerificationSurfaceReference.Plane(O, Z));

    private static MeshSnapshot Mesh(MeshLengthUnit unit = MeshLengthUnit.Millimetre,
        bool normals = true, bool faces = true) =>
        new(new Guid("00000000-0000-0000-0000-000000000001"), unit, MeshCoordinateFrame.RightHandedZUp,
            new MeshPoint[] { O, new(1, 0, 0), new(0, 1, 0), new(1, 1, 0) },
            new int[] { 0, 1, 2, 1, 3, 2 },
            normals ? new MeshPoint[] { Z, Z, Z, Z } : Array.Empty<MeshPoint>(),
            faces ? new int[] { 4, 7 } : Array.Empty<int>());

    internal static void PlaneAndCylinder()
    {
        var plane = VerificationSurfaceReference.Plane(O, Z);
        var cylinder = VerificationSurfaceReference.Cylinder(new(1, 2, 3), Z, 2.5);
        Require(plane.Family == VerificationSurfaceFamily.Plane && plane.Direction == Z &&
            plane.RadiusMillimetres is null && plane.SemiAngleRadians is null);
        Require(cylinder.Family == VerificationSurfaceFamily.Cylinder && cylinder.Origin == new MeshPoint(1, 2, 3) &&
            cylinder.RadiusMillimetres == 2.5 && cylinder.SemiAngleRadians is null);
    }

    internal static void SphereAndCone()
    {
        var sphere = VerificationSurfaceReference.Sphere(O, 5);
        var cone = VerificationSurfaceReference.Cone(O, Z, Math.PI / 36);
        Require(sphere.Family == VerificationSurfaceFamily.Sphere && sphere.Direction is null &&
            sphere.RadiusMillimetres == 5 && sphere.SemiAngleRadians is null);
        Require(cone.Family == VerificationSurfaceFamily.Cone && cone.Direction == Z &&
            cone.RadiusMillimetres is null && cone.SemiAngleRadians == Math.PI / 36);
    }

    internal static void InvalidFrame()
    {
        Reject("VERIFY_REFERENCE_ORIGIN", () => VerificationSurfaceReference.Plane(new(double.NaN, 0, 0), Z));
        Reject("VERIFY_REFERENCE_DIRECTION", () => VerificationSurfaceReference.Cylinder(O, O, 1));
        Reject("VERIFY_REFERENCE_DIRECTION", () => VerificationSurfaceReference.Cone(O, new(0, 0, 2), 0.1));
        Reject("VERIFY_REFERENCE_DIRECTION", () => VerificationSurfaceReference.Plane(O, new(double.PositiveInfinity, 0, 0)));
    }

    internal static void InvalidSupportParameters()
    {
        Reject("VERIFY_REFERENCE_RADIUS", () => VerificationSurfaceReference.Cylinder(O, Z, 0));
        Reject("VERIFY_REFERENCE_RADIUS", () => VerificationSurfaceReference.Sphere(O, double.PositiveInfinity));
        Reject("VERIFY_REFERENCE_SEMI_ANGLE", () => VerificationSurfaceReference.Cone(O, Z, Math.PI / 2));
        Reject("VERIFY_REFERENCE_SEMI_ANGLE", () => VerificationSurfaceReference.Cone(O, Z, double.NaN));
        Reject("VERIFY_REFERENCE_SEMI_ANGLE", () => VerificationSurfaceReference.Cone(O, Z, -0.1));
    }

    internal static void SourceIdentityAndSense()
    {
        var first = Face();
        var second = Face(id: "#3", sense: VerificationFaceSense.Reversed);
        Require(first.SourceSha256 == Sha && first.SourceRootId == "#1" && first.SourceFaceId == "#2");
        Require(second.SourceFaceId == "#3" && second.Sense == VerificationFaceSense.Reversed);
        Reject("VERIFY_REFERENCE_SOURCE", () => Face(sha: new string('a', 64)));
        Reject("VERIFY_REFERENCE_SOURCE", () => Face(sha: "A"));
        Reject("VERIFY_REFERENCE_SENSE", () => Face(sense: 0));
    }

    internal static void InvalidStepIdentifiers()
    {
        foreach (string id in new[] { "2", "#0", "#01", "#1", "#-2", "#2x", "#1234567890" })
            Reject("VERIFY_REFERENCE_ID", () => Face(id: id));
        Reject("VERIFY_REFERENCE_ID", () => Face(root: "#", id: "#2"));
    }

    internal static void MixedFaceSelection()
    {
        var mesh = Mesh();
        var profile = new ParametricMeshProfile(0.1, 0.01);
        var plane = new VerificationTriangleQuery(Face(), mesh, profile, 4, 0);
        var curved = new VerificationTriangleQuery(Face(VerificationSurfaceReference.Cylinder(O, Z, 1), id: "#3"),
            mesh, profile, 7, 1);
        Require(ReferenceEquals(mesh, plane.Mesh) && ReferenceEquals(profile, curved.Profile));
        Require(plane.A == O && plane.B == new MeshPoint(1, 0, 0) && plane.C == new MeshPoint(0, 1, 0));
        Require(curved.A == new MeshPoint(1, 0, 0) && curved.B == new MeshPoint(1, 1, 0) &&
            curved.C == plane.C && curved.NormalA == Z && curved.NormalB == Z && curved.NormalC == Z);
        Require(curved.Face.Surface.Family == VerificationSurfaceFamily.Cylinder &&
            curved.Face.SourceFaceId != plane.Face.SourceFaceId);
        // Selection only: these triangles are not certified as a cylinder or a closed body.
    }

    internal static void RejectWrongAssociation()
    {
        var mesh = Mesh();
        var p = new ParametricMeshProfile(1, 0.01);
        Reject("VERIFY_QUERY_ASSOCIATION", () => new VerificationTriangleQuery(Face(), mesh, p, 7, 0));
        Reject("VERIFY_QUERY_ASSOCIATION", () => new VerificationTriangleQuery(Face(), mesh, p, 4, 1));
        Reject("VERIFY_QUERY_ASSOCIATION", () => new VerificationTriangleQuery(Face(), mesh, p, 4, -1));
        Reject("VERIFY_QUERY_ASSOCIATION", () => new VerificationTriangleQuery(Face(), mesh, p, 4, 2));
    }

    internal static void RejectIncompleteMesh()
    {
        var p = new ParametricMeshProfile(1, 0.01);
        Reject("VERIFY_QUERY_MESH", () => new VerificationTriangleQuery(Face(), Mesh(normals: false), p, 4, 0));
        Reject("VERIFY_QUERY_MESH", () => new VerificationTriangleQuery(Face(), Mesh(faces: false), p, 4, 0));
        Reject("VERIFY_QUERY_MESH", () => new VerificationTriangleQuery(Face(), Mesh(MeshLengthUnit.Metre), p, 4, 0));
    }

    internal static void OracleSeamAndProfile()
    {
        IVerificationSurfaceOracle oracle = new UnqualifiedPlane();
        var profile = new ParametricMeshProfile(0.1, 0.01);
        var query = new VerificationTriangleQuery(Face(), Mesh(), profile, 4, 0);
        Require(oracle.Family == query.Face.Surface.Family && query.Profile.MaximumFacetNormalDeviationRadians is null);
        var dev = oracle.VerifySupportDeviation(query);
        var normal = oracle.VerifyNormalField(query);
        Require(dev.Check == VerificationCheck.SupportDeviation && dev.Outcome == VerificationOutcome.Inconclusive &&
            normal.Check == VerificationCheck.NormalField && normal.Outcome == VerificationOutcome.Inconclusive);
        Require(VerificationResult.Combine(dev, normal, new(VerificationCheck.TrimCoverage, VerificationOutcome.Certified),
            new(VerificationCheck.Topology, VerificationOutcome.Certified)) == VerificationOutcome.Inconclusive);
    }

    // Test seam only: demonstrates interface usage without asserting mathematics.
    private sealed class UnqualifiedPlane : IVerificationSurfaceOracle
    {
        public VerificationSurfaceFamily Family => VerificationSurfaceFamily.Plane;
        public VerificationResult VerifySupportDeviation(VerificationTriangleQuery query) =>
            new(VerificationCheck.SupportDeviation, VerificationOutcome.Inconclusive);
        public VerificationResult VerifyNormalField(VerificationTriangleQuery query) =>
            new(VerificationCheck.NormalField, VerificationOutcome.Inconclusive);
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (ArgumentException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }

    private static void Require(bool ok)
    {
        if (!ok) throw new InvalidOperationException("VC01_FACE_ASSERTION");
    }
}
