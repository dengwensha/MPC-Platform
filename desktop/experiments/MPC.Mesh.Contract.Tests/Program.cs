using System;
using System.Collections.Generic;
using MPC.Mesh.Contract;
using MPC.Mesh.Fixtures;

namespace MPC.Mesh.Contract.Tests;

internal static class Program
{
    private static Guid Revision => ReferenceCube.Revision;
    private static MeshPoint[] CubePoints() => ReferenceCube.CubePoints();
    private static int[] CubeIndices() => ReferenceCube.CubeIndices();
    private static int[] CubeFaces() => ReferenceCube.CubeFaces();

    private static MeshSnapshot Create(
        MeshPoint[]? points = null, int[]? indices = null,
        MeshPoint[]? normals = null, int[]? faces = null,
        MeshLengthUnit unit = MeshLengthUnit.UnitlessSynthetic,
        MeshCoordinateFrame frame = MeshCoordinateFrame.RightHandedZUp,
        Guid? revision = null) =>
        new(revision ?? Revision, unit, frame, points ?? CubePoints(), indices ?? CubeIndices(),
            normals ?? Array.Empty<MeshPoint>(), faces ?? Array.Empty<int>());

    private const int ExpectedCaseCount = 65;

    private static int Main(string[] args)
    {
        bool missingCaseControl = args.Length == 1 && args[0] == "--verify-missing-case";
        if (args.Length != 0 && !missingCaseControl)
        {
            Console.Error.WriteLine("MESH_CONTRACT_UNKNOWN_ARGUMENT");
            return 2;
        }
        (string Name, Action Run)[] cases =
        [
            ("synthetic cube counts, bounds, association and winding", VerifyCube),
            ("owned immutable buffers", VerifyOwnership),
            ("optional normal and association omission", VerifyOptional),
            ("invalid revision", () => Reject("MESH_REVISION", () => Create(revision: Guid.Empty))),
            ("unknown unit", () => Reject("MESH_UNIT", () => Create(unit: 0))),
            ("unknown frame", () => Reject("MESH_FRAME", () => Create(frame: 0))),
            ("missing positions", () => Reject("MESH_POSITION_COUNT", () => Create(points: []))),
            ("position limit", () => Reject("MESH_POSITION_COUNT",
                () => Create(points: new MeshPoint[MeshSnapshot.MaxPositions + 1]))),
            ("missing indices", () => Reject("MESH_INDEX_COUNT", () => Create(indices: []))),
            ("incomplete triangle", () => Reject("MESH_INDEX_COUNT", () => Create(indices: [0, 1]))),
            ("triangle limit", () => Reject("MESH_INDEX_COUNT",
                () => Create(indices: new int[(MeshSnapshot.MaxTriangles + 1) * 3]))),
            ("NaN position", () => Reject("MESH_NONFINITE_POSITION",
                () => Create(points: [new(double.NaN, 0, 0), new(1, 0, 0), new(0, 1, 0)], indices: [0, 1, 2]))),
            ("infinite position", () => Reject("MESH_NONFINITE_POSITION",
                () => Create(points: [new(double.PositiveInfinity, 0, 0), new(1, 0, 0), new(0, 1, 0)], indices: [0, 1, 2]))),
            ("negative index", () => Reject("MESH_INDEX_RANGE", () => Create(indices: [-1, 1, 2]))),
            ("out of range index", () => Reject("MESH_INDEX_RANGE", () => Create(indices: [0, 1, 8]))),
            ("repeated index", () => Reject("MESH_DUPLICATE_INDEX", () => Create(indices: [0, 0, 1]))),
            ("collinear triangle", () => Reject("MESH_DEGENERATE_TRIANGLE",
                () => Create(points: [new(0, 0, 0), new(1, 0, 0), new(2, 0, 0)], indices: [0, 1, 2]))),
            ("unrepresentable triangle", () => Reject("MESH_DEGENERATE_TRIANGLE",
                () => Create(points: [new(-double.MaxValue, 0, 0), new(double.MaxValue, 0, 0), new(0, 1, 0)], indices: [0, 1, 2]))),
            ("partial normals", () => Reject("MESH_NORMAL_COUNT", () => Create(normals: [new(0, 0, 1)]))),
            ("zero normal", () => Reject("MESH_INVALID_NORMAL", () => Create(normals: new MeshPoint[8]))),
            ("nonfinite normal", () => Reject("MESH_INVALID_NORMAL", () =>
            {
                var normals = CubePoints();
                normals[0] = new(0, double.NaN, 1);
                _ = Create(normals: normals);
            })),
            ("partial associations", () => Reject("MESH_FACE_COUNT", () => Create(faces: [0]))),
            ("negative association", () => Reject("MESH_INVALID_FACE", () =>
            {
                var faces = CubeFaces();
                faces[0] = -1;
                _ = Create(faces: faces);
            })),
            ("legacy snapshots have no provenance", () => Require(Create().Provenance is null, "legacy provenance absence")),
            ("tagged planar policy", VerifyPlanarProvenance),
            ("tagged dense curved policy", VerifyDenseProvenance),
            ("invalid producer id", () => Reject("MESH_PROVENANCE_PRODUCER", () => Provenance(id: "bad path/"))),
            ("invalid producer version", () => Reject("MESH_PROVENANCE_VERSION", () => Provenance(version: ""))),
            ("unknown normal policy", () => Reject("MESH_PROVENANCE_NORMAL_POLICY", () => Provenance(normal: 0))),
            ("unknown deviation policy", () => Reject("MESH_PROVENANCE_DEVIATION_POLICY", () => Provenance(deviation: 0))),
            ("planar cannot declare chordal deviation", () => Reject("MESH_PROVENANCE_DEVIATION", () => Provenance(chord: 0.01))),
            ("bounded chordal requires positive finite deviation", VerifyChordalRejections),
            ("tagged mesh requires millimetres", () => Reject("MESH_PROVENANCE_UNIT", () => Tagged(Provenance(), scale: MeshLengthUnit.UnitlessSynthetic))),
            ("tagged mesh requires explicit normals", () => Reject("MESH_PROVENANCE_NORMALS", () => Tagged(Provenance(), normals: []))),
            ("explicit tagged overload rejects null", () => Reject("MESH_PROVENANCE_REQUIRED", () => Tagged(null!))),
            ("VC01 CertifiedComplete", VerificationResultCases.CertifiedComplete),
            ("VC01 InconclusiveDefault", VerificationResultCases.InconclusiveDefault),
            ("VC01 ViolationDominates", VerificationResultCases.ViolationDominates),
            ("VC01 MissingOrDuplicate", VerificationResultCases.MissingOrDuplicate),
            ("VC01 UnknownValues", VerificationResultCases.UnknownValues),
            ("VC01 InvalidEnclosure", VerificationResultCases.InvalidEnclosure),
            ("VC01 MetricMismatch", VerificationResultCases.MetricMismatch),
            ("VC01 RequiredNumericEvidence", VerificationResultCases.RequiredNumericEvidence),
            ("VC01 WindingNotAngle", VerificationResultCases.WindingNotAngle),
            ("VC01 DiscreteEvidence", VerificationResultCases.DiscreteEvidence),
            ("VC01 PlaneAndCylinder", VerificationFaceCases.PlaneAndCylinder),
            ("VC01 SphereAndCone", VerificationFaceCases.SphereAndCone),
            ("VC01 InvalidFrame", VerificationFaceCases.InvalidFrame),
            ("VC01 InvalidSupportParameters", VerificationFaceCases.InvalidSupportParameters),
            ("VC01 SourceIdentityAndSense", VerificationFaceCases.SourceIdentityAndSense),
            ("VC01 InvalidStepIdentifiers", VerificationFaceCases.InvalidStepIdentifiers),
            ("VC01 MixedFaceSelection", VerificationFaceCases.MixedFaceSelection),
            ("VC01 RejectWrongAssociation", VerificationFaceCases.RejectWrongAssociation),
            ("VC01 RejectIncompleteMesh", VerificationFaceCases.RejectIncompleteMesh),
            ("VC01 OracleSeamAndProfile", VerificationFaceCases.OracleSeamAndProfile),
            ("VC01 ManifestMixedSupportReference", VerificationManifestCases.MixedSupportReference),
            ("VC01 ManifestDigestPin", VerificationManifestCases.DigestPin),
            ("VC01 ManifestCapturedByteMatch", VerificationManifestCases.CapturedByteMatch),
            ("VC01 ManifestImmutableOwnership", VerificationManifestCases.ImmutableOwnership),
            ("VC01 ManifestVersionAndFields", VerificationManifestCases.VersionAndFields),
            ("VC01 ManifestDuplicateIdentities", VerificationManifestCases.DuplicateIdentities),
            ("VC01 ManifestStrictSurfaceFields", VerificationManifestCases.StrictSurfaceFields),
            ("VC01 ManifestInvalidValues", VerificationManifestCases.InvalidValues),
            ("VC01 ManifestBounds", VerificationManifestCases.Bounds),
            ("VC01 ManifestMultipleSources", VerificationManifestCases.MultipleSources)
        ];

        // Negative control exercises the same case-count gate as normal execution.
        if (missingCaseControl) cases = cases[..^1];
        if (cases.Length != ExpectedCaseCount)
        {
            Console.Error.WriteLine($"MESH_CONTRACT_CASE_COUNT_MISMATCH expected={ExpectedCaseCount} actual={cases.Length}");
            return 1;
        }

        int passed = 0;
        foreach (var (name, run) in cases)
        {
            try
            {
                run();
                Console.WriteLine($"PASS {name}");
                passed++;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"FAIL {name}: {ex}");
            }
        }
        Console.WriteLine($"MESH_CONTRACT {(passed == ExpectedCaseCount ? "PASS" : "FAIL")} {passed}/{ExpectedCaseCount}");
        return passed == ExpectedCaseCount ? 0 : 1;
    }

    private static MeshProvenance Provenance(string id = "mpc.planar", string version = "1",
        MeshNormalPolicy normal = MeshNormalPolicy.Flat,
        MeshSurfaceDeviationPolicy deviation = MeshSurfaceDeviationPolicy.PlanarNotApplicable,
        double? chord = null) => new(id, version, normal, deviation, chord);

    private static MeshSnapshot Tagged(MeshProvenance provenance,
        MeshLengthUnit scale = MeshLengthUnit.Millimetre, MeshPoint[]? normals = null) =>
        new(Revision, scale, MeshCoordinateFrame.RightHandedZUp, CubePoints(), CubeIndices(),
            normals ?? CubePoints(), CubeFaces(), provenance);

    private static void VerifyPlanarProvenance()
    {
        var provenance = Provenance();
        var mesh = Tagged(provenance);
        Require(ReferenceEquals(mesh.Provenance, provenance) && provenance.ProducerId == "mpc.planar" &&
            provenance.ProducerVersion == "1" && provenance.NormalPolicy == MeshNormalPolicy.Flat &&
            provenance.SurfaceDeviationPolicy == MeshSurfaceDeviationPolicy.PlanarNotApplicable &&
            provenance.MaximumChordalDeviationMillimetres is null && MeshProvenance.SchemaVersion == 1 &&
            mesh.TriangleCount == 12, "declared planar provenance");
    }

    private static void VerifyDenseProvenance()
    {
        var provenance = Provenance(id: "mpc.sphere", normal: MeshNormalPolicy.Smooth,
            deviation: MeshSurfaceDeviationPolicy.BoundedChordal, chord: 0.01);
        var mesh = MeshSnapshot.CreateDensePrototype(Revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, CubePoints(), CubeIndices(), CubePoints(), CubeFaces(), provenance);
        Require(ReferenceEquals(mesh.Provenance, provenance) && provenance.NormalPolicy == MeshNormalPolicy.Smooth &&
            provenance.MaximumChordalDeviationMillimetres == 0.01 && mesh.TriangleCount == 12,
            "declared dense provenance; synthetic buffers do not prove curved accuracy");
        Require(MeshSnapshot.CreateDensePrototype(Revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, CubePoints(), CubeIndices(), [], []).Provenance is null,
            "legacy dense provenance absence");
    }

    private static void VerifyChordalRejections()
    {
        foreach (double? chord in new double?[] { null, 0, -0.01, double.NaN, double.PositiveInfinity })
            Reject("MESH_PROVENANCE_DEVIATION", () =>
                Provenance(deviation: MeshSurfaceDeviationPolicy.BoundedChordal, chord: chord));
    }

    private static void VerifyCube()
    {
        var mesh = ReferenceCube.Create();
        Require(mesh.Positions.Count == 8 && mesh.TriangleCount == 12 &&
            mesh.TriangleIndices.Count == 36, "cube counts");
        Require(mesh.Bounds == new MeshBounds(new(-1, -1, -1), new(1, 1, 1)), "cube bounds");
        Require(mesh.Revision == Revision && mesh.Unit == MeshLengthUnit.UnitlessSynthetic &&
            mesh.Frame == MeshCoordinateFrame.RightHandedZUp && MeshSnapshot.FormatVersion == 1,
            "snapshot metadata");
        MeshPoint[] outward =
        [
            new(0, 0, -1), new(0, 0, 1), new(0, -1, 0),
            new(1, 0, 0), new(0, 1, 0), new(-1, 0, 0)
        ];
        for (int i = 0; i < mesh.TriangleCount; i++)
        {
            int k = i * 3;
            var a = mesh.Positions[mesh.TriangleIndices[k]];
            var b = mesh.Positions[mesh.TriangleIndices[k + 1]];
            var c = mesh.Positions[mesh.TriangleIndices[k + 2]];
            var n = outward[i / 2];
            Require(mesh.FaceIndices[i] == i / 2, "face association");
            Require(a.X * n.X + a.Y * n.Y + a.Z * n.Z == 1 &&
                b.X * n.X + b.Y * n.Y + b.Z * n.Z == 1 &&
                c.X * n.X + c.Y * n.Y + c.Z * n.Z == 1, "triangle on expected cube face");
            var ab = new MeshPoint(b.X - a.X, b.Y - a.Y, b.Z - a.Z);
            var ac = new MeshPoint(c.X - a.X, c.Y - a.Y, c.Z - a.Z);
            double signedAreaDouble =
                (ab.Y * ac.Z - ab.Z * ac.Y) * n.X +
                (ab.Z * ac.X - ab.X * ac.Z) * n.Y +
                (ab.X * ac.Y - ab.Y * ac.X) * n.Z;
            Require(signedAreaDouble == 4, "outward winding and expected triangle area");
        }
        Console.WriteLine("CUBE vertices=8 triangles=12 indices=36 bounds=[-1,1]^3 faces=6");
    }

    private static void VerifyOwnership()
    {
        var points = CubePoints();
        var indices = CubeIndices();
        var normals = CubePoints();
        var faces = CubeFaces();
        var mesh = Create(points, indices, normals, faces);
        points[0] = new(99, 99, 99);
        indices[0] = 7;
        normals[0] = new(0, 0, 1);
        faces[0] = 7;
        Require(mesh.Positions[0] == new MeshPoint(-1, -1, -1) &&
            mesh.TriangleIndices[0] == 0 && mesh.Normals[0] == new MeshPoint(-1, -1, -1) &&
            mesh.FaceIndices[0] == 0, "caller mutation isolation");
        RejectMutation(mesh.Positions, new MeshPoint(0, 0, 0));
        RejectMutation(mesh.TriangleIndices, 7);
        RejectMutation(mesh.Normals, new MeshPoint(0, 0, 1));
        RejectMutation(mesh.FaceIndices, 7);
    }

    private static void VerifyOptional()
    {
        var mesh = Create();
        Require(mesh.Normals.Count == 0 && mesh.FaceIndices.Count == 0, "omitted optional buffers");
    }

    private static void RejectMutation<T>(IReadOnlyList<T> values, T replacement)
    {
        if (values is not IList<T> list) return;
        try { list[0] = replacement; }
        catch (NotSupportedException) { return; }
        throw new InvalidOperationException("Mutable public buffer");
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (ArgumentException ex) when (ex.Message == new ArgumentException(code, ex.ParamName).Message) { return; }
        throw new InvalidOperationException($"Expected {code}");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
