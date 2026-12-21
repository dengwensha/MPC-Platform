using System;
using System.Numerics;
using HelixToolkit.SharpDX;
using MPC.Mesh.Contract;

namespace MPC.Renderer.Probe;

// Probe-only assertions; not part of the reusable adapter.
internal static class MeshAdapterProbeAssertions
{
    // Fixed fixture assertions independent of the adapter's cross-product implementation.
    internal static void VerifyReferenceCube(MeshSnapshot snapshot, MeshGeometry3D geometry)
    {
        var positions = geometry.Positions ?? throw new InvalidOperationException("Missing render positions.");
        var indices = geometry.Indices ?? throw new InvalidOperationException("Missing render indices.");
        var normals = geometry.Normals ?? throw new InvalidOperationException("Missing render normals.");
        if (snapshot.Positions.Count != 8 || snapshot.TriangleCount != 12 ||
            snapshot.FaceIndices.Count != 12 || positions.Count != 36 ||
            indices.Count != 36 || normals.Count != 36)
            throw new InvalidOperationException("Unexpected adapter cube cardinality.");

        Vector3[] expected =
        [
            -Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitY,
            Vector3.UnitX, Vector3.UnitY, -Vector3.UnitX
        ];
        for (int i = 0; i < indices.Count; i++)
        {
            var p = snapshot.Positions[snapshot.TriangleIndices[i]];
            if (indices[i] != i || positions[i] != new Vector3((float)p.X, (float)p.Y, (float)p.Z) ||
                snapshot.FaceIndices[i / 3] != i / 6 || normals[i] != expected[i / 6])
                throw new InvalidOperationException("Adapter cube coordinates, ordering or normals differ.");
        }
    }

    internal static void VerifyRejections()
    {
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        var revision = new Guid("a55a23b2-1b98-45df-9abe-c5e572bd41ed");
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, points, indices,
            [new(0, 0, 1), new(0, 0, 1), new(0, 0, 1)]), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        points[1] = new MeshPoint(0.1, 0, 0);
        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, points, indices), "MESH_ADAPTER_PRECISION");
    }

    // Independent non-T001 input: inclined triangle with fractional mm coordinates.
    // Verify both buffers and guards without STEP evidence or environment variables.
    internal static void VerifyGeneralMillimetreInput()
    {
        var revision = new Guid("d6f4865e-f706-442c-8cc8-2be702caed2e");
        MeshPoint[] points = [new(0.1, 0, 0), new(1.1, 0, 0), new(0.1, 1, 1)];
        int[] indices = [0, 1, 2];
        double component = 1 / Math.Sqrt(2);
        MeshPoint n = new(0, -component, component);
        MeshPoint[] normals = [n, n, n];
        MeshSnapshot Create(MeshPoint[] p, int[] i, MeshPoint[] ns,
            MeshLengthUnit unit = MeshLengthUnit.Millimetre) =>
            unit == MeshLengthUnit.Millimetre
                ? new(revision, unit, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [7],
                    new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable))
                : new(revision, unit, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [7]);

        var snapshot = Create(points, indices, normals);
        var geometry = NeutralMeshAdapter.Convert(snapshot, out double error);
        var rp = geometry.Positions ?? throw new InvalidOperationException("Missing positions.");
        var ri = geometry.Indices ?? throw new InvalidOperationException("Missing indices.");
        var rn = geometry.Normals ?? throw new InvalidOperationException("Missing normals.");
        double expectedError = Math.Max(Math.Abs((double)(float)0.1 - 0.1),
            Math.Abs((double)(float)1.1 - 1.1));
        if (rp.Count != 3 || ri.Count != 3 || rn.Count != 3 ||
            error != expectedError || error <= 0 || error > 1e-5 ||
            snapshot.Revision != revision || snapshot.FaceIndices[0] != 7)
            throw new InvalidOperationException("GENERAL_ADAPTER_CARDINALITY");
        for (int i = 0; i < 3; i++)
        {
            var point = points[i];
            if (rp[i] != new Vector3((float)point.X, (float)point.Y, (float)point.Z) ||
                ri[i] != indices[i] || rn[i] != new Vector3(0, (float)-component, (float)component) ||
                snapshot.Positions[i] != point || snapshot.Normals[i] != n ||
                snapshot.TriangleIndices[i] != indices[i])
                throw new InvalidOperationException("GENERAL_ADAPTER_BUFFER");
        }

        ExpectRejection(Create(points, [0, 2, 1], normals), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(points, indices, [n, n, new(0, 0, 1)]), "STEP_ADAPTER_NORMAL_POLICY");
        ExpectRejection(Create(points, indices, [new(0, 0, 2), new(0, 0, 2), new(0, 0, 2)]),
            "STEP_ADAPTER_INVALID_NORMAL");
        ExpectRejection(Create([new(1024.00003, 0, 0), new(1025, 0, 0), new(1024, 1, 1)],
            indices, normals), "STEP_ADAPTER_PRECISION");
        ExpectRejection(Create([new(1, 0, 0), new(1.00000001, 0, 0), new(1, 1, 1)],
            indices, normals), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(points, indices, normals, MeshLengthUnit.Metre),
            "MESH_ADAPTER_UNSUPPORTED_INPUT");
        Console.WriteLine("GENERAL_MESH_ADAPTER_PASS positive=1 negative=6");
        VerifySmoothMillimetreInput();
        VerifyDeclaredNormalPolicy();
        VerifyParametricDeclaration();
        VerifySmallRadiusNormalBoundary();
    }

    // Independent triangle: preserve the supplied non-identical unit normals.
    // Explicitly reject excessive slope, reverse winding and a tilted flat normal.
    private static void VerifySmoothMillimetreInput()
    {
        var revision = new Guid("bb0eeb26-301c-49bc-9dbc-c882c5d75030");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        double z = Math.Sqrt(1 - 0.02 * 0.02);
        MeshPoint n = new(0, 0, 1), left = new(-0.02, 0, z), right = new(0.02, 0, z);
        MeshSnapshot Create(MeshPoint[] ns, int[]? order = null) =>
            new(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
                points, order ?? indices, ns, [7],
                new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal, 0.01));
        MeshPoint[] smooth = [n, left, right];
        var snapshot = Create(smooth);
        var geometry = NeutralMeshAdapter.Convert(snapshot, out double error);
        var rp = geometry.Positions ?? throw new InvalidOperationException("Missing positions.");
        var ri = geometry.Indices ?? throw new InvalidOperationException("Missing indices.");
        var rn = geometry.Normals ?? throw new InvalidOperationException("Missing normals.");
        if (error != 0 || rp.Count != 3 || ri.Count != 3 || rn.Count != 3 ||
            snapshot.Revision != revision || snapshot.FaceIndices[0] != 7)
            throw new InvalidOperationException("SMOOTH_ADAPTER_CARDINALITY");
        for (int i = 0; i < 3; i++)
        {
            var p = points[i];
            var normal = smooth[i];
            if (rp[i] != new Vector3((float)p.X, (float)p.Y, (float)p.Z) ||
                ri[i] != indices[i] ||
                rn[i] != new Vector3((float)normal.X, (float)normal.Y, (float)normal.Z) ||
                snapshot.Normals[i] != normal || snapshot.Positions[i] != p ||
                snapshot.TriangleIndices[i] != indices[i])
                throw new InvalidOperationException("SMOOTH_ADAPTER_BUFFER");
        }
        ExpectRejection(Create([right, right, right]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, new(0, 0, -1), right]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, left, new(0.1, 0, Math.Sqrt(0.99))]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create(smooth, [0, 2, 1]), "STEP_ADAPTER_FLOAT_WINDING");
        ExpectRejection(Create([n, left, new(0, 0, 2)]), "STEP_ADAPTER_INVALID_NORMAL");
        Console.WriteLine("SMOOTH_MESH_ADAPTER_PASS positive=1 negative=5");
    }

    private static void VerifyDeclaredNormalPolicy()
    {
        var revision = new Guid("e1f976e0-45f6-4ee4-aea0-4ea7dde2bcf5");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        int[] indices = [0, 1, 2];
        MeshPoint n = new(0, 0, 1), left = new(-0.02, 0, Math.Sqrt(1 - 0.02 * 0.02));
        var flat = new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        var smooth = new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.BoundedChordal, 0.01);
        var incompatible = new MeshProvenance("probe.invalid", "1", MeshNormalPolicy.Smooth, MeshSurfaceDeviationPolicy.PlanarNotApplicable);
        MeshSnapshot Tagged(MeshProvenance p, MeshPoint[] ns) => new(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices, ns, [7], p);

        // Identical normals are legal under either policy (smooth caps stay flat).
        foreach (var p in new[] { flat, smooth })
        {
            var result = NeutralMeshAdapter.Convert(Tagged(p, [n,n,n]), out double error);
            var values = result.Normals;
            if (error != 0 || values is null || values.Count != 3 ||
                values[0] != Vector3.UnitZ || values[1] != Vector3.UnitZ || values[2] != Vector3.UnitZ)
                throw new InvalidOperationException("DECLARED_NORMAL_POLICY_BUFFER");
        }

        ExpectRejection(new MeshSnapshot(revision, MeshLengthUnit.Millimetre,
            MeshCoordinateFrame.RightHandedZUp, points, indices, [n,n,n], [7]),
            "STEP_ADAPTER_PROVENANCE_REQUIRED");
        // This would pass the prior smooth dot threshold; the flat declaration prohibits it.
        ExpectRejection(Tagged(flat, [n,left,n]), "STEP_ADAPTER_NORMAL_POLICY");
        // Distinct doubles collapse to the same float; still reject the flat-policy violation.
        ExpectRejection(Tagged(flat, [n,new(1e-50,0,1),n]), "STEP_ADAPTER_NORMAL_POLICY");
        ExpectRejection(Tagged(incompatible, [n,n,n]), "STEP_ADAPTER_NORMAL_POLICY");
        Console.WriteLine("DECLARED_NORMAL_POLICY_PASS positive=2 negative=4");
    }

    // Schema 2 keeps its declaration separate from the untagged geometry snapshot.
    // The same float precision, winding and normal guards must still apply.
    private static void VerifyParametricDeclaration()
    {
        var revision = new Guid("889fa146-0175-47eb-8085-1dd3eeb1a8fd");
        MeshPoint[] points = [new(0, 0, 0), new(1, 0, 0), new(0, 1, 0)];
        MeshPoint n = new(0, 0, 1), tilted = new(0.1, 0, Math.Sqrt(0.99));
        int[] indices = [0, 1, 2];
        var declaration = new ParametricMeshProvenance(ParametricMeshProvenance.PrototypeProducerId,
            ParametricMeshProvenance.PrototypeProducerVersion, new ParametricMeshProfile(2, 0.01), 0.01);
        MeshSnapshot Snapshot(MeshPoint[] p, int[] i, MeshPoint[] ns) =>
            new(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [0]);
        var mesh = Snapshot(points, indices, [n,n,n]);
        var result = NeutralMeshAdapter.ConvertParametric(mesh, declaration, out double error);
        if (mesh.Provenance is not null || error != 0 || result.Positions?.Count != 3 ||
            result.Indices?.Count != 3 || result.Normals?.Count != 3)
            throw new InvalidOperationException("PARAMETRIC_ADAPTER_BUFFER");

        // Legacy path must continue to reject an untagged v2 snapshot.
        ExpectRejection(mesh, "STEP_ADAPTER_PROVENANCE_REQUIRED");
        var legacy = new MeshSnapshot(revision, MeshLengthUnit.Millimetre, MeshCoordinateFrame.RightHandedZUp,
            points, indices, [n,n,n], [0], new MeshProvenance("probe.flat", "1", MeshNormalPolicy.Flat,
                MeshSurfaceDeviationPolicy.PlanarNotApplicable));
        Reject(legacy, "STEP_ADAPTER_PROVENANCE_CONFLICT");
        Reject(Snapshot(points, [0,2,1], [n,n,n]), "STEP_ADAPTER_FLOAT_WINDING");
        Reject(Snapshot(points, indices, [n,n,tilted]), "STEP_ADAPTER_FLOAT_WINDING");
        Reject(Snapshot([new(1024.00003,0,0),new(1025,0,0),new(1024,1,0)], indices, [n,n,n]),
            "STEP_ADAPTER_PRECISION");
        Reject(Snapshot(points, indices, [n,n,new(0,0,2)]), "STEP_ADAPTER_INVALID_NORMAL");
        Reject(Snapshot(points, indices, []), "MESH_ADAPTER_UNSUPPORTED_INPUT");
        Console.WriteLine("PARAMETRIC_ADAPTER_PASS positive=1 negative=7");

        void Reject(MeshSnapshot candidate, string code)
        {
            try { _ = NeutralMeshAdapter.ConvertParametric(candidate, declaration, out _); }
            catch (InvalidOperationException ex) when (ex.Message == code) { return; }
            throw new InvalidOperationException("Expected parametric adapter rejection: " + code);
        }
    }

    // Exact analytic chord at s=0.01 mm. Correct radial normals and outward
    // winding still fail today's fixed smooth gate for R2 and R5. This is a
    // characterization of DR6-N02, not a relaxation or an admission change.
    private static void VerifySmallRadiusNormalBoundary()
    {
        foreach (double radius in new[] { 2d, 5d })
        {
            const double sagitta = 0.01;
            double x = radius - sagitta;
            double y = Math.Sqrt(radius*radius-x*x);
            MeshPoint[] points = [new(x,-y,0),new(x,y,0),new(x,y,1)];
            MeshPoint[] normals = [new(x/radius,-y/radius,0),new(x/radius,y/radius,0),new(x/radius,y/radius,0)];
            var snapshot = new MeshSnapshot(Guid.NewGuid(), MeshLengthUnit.Millimetre,
                MeshCoordinateFrame.RightHandedZUp, points, [0,1,2], normals, [0],
                new MeshProvenance("probe.curved", "1", MeshNormalPolicy.Smooth,
                    MeshSurfaceDeviationPolicy.BoundedChordal, sagitta));
            ExpectRejection(snapshot,"STEP_ADAPTER_FLOAT_WINDING");
        }
        Console.WriteLine("SMALL_RADIUS_NORMAL_BOUNDARY_PASS rejected=2");
    }

    private static void ExpectRejection(MeshSnapshot snapshot, string code)
    {
        try { _ = NeutralMeshAdapter.Convert(snapshot, out _); }
        catch (InvalidOperationException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException($"Expected adapter rejection: {code}");
    }
}
