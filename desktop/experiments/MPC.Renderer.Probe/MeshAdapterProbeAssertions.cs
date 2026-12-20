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
            new(revision, unit, MeshCoordinateFrame.RightHandedZUp, p, i, ns, [7]);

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
        ExpectRejection(Create(points, indices, [n, n, new(0, 0, 1)]), "STEP_ADAPTER_FLOAT_WINDING");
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
                points, order ?? indices, ns, [7]);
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

    private static void ExpectRejection(MeshSnapshot snapshot, string code)
    {
        try { _ = NeutralMeshAdapter.Convert(snapshot, out _); }
        catch (InvalidOperationException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException($"Expected adapter rejection: {code}");
    }
}
