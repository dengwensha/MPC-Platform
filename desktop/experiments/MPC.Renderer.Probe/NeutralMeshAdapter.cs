using System;
using System.Numerics;
using HelixToolkit;
using HelixToolkit.SharpDX;
using MPC.Mesh.Contract;

namespace MPC.Renderer.Probe;

// Synthetic experiment only: no general CAD coordinate conversion or tessellation.
internal static class NeutralMeshAdapter
{
    internal static MeshGeometry3D Convert(MeshSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Unit != MeshLengthUnit.UnitlessSynthetic || snapshot.Normals.Count != 0)
            throw new InvalidOperationException("MESH_ADAPTER_UNSUPPORTED_INPUT");

        // Preserve source triangle order and outward winding. Duplicate positions
        // at triangle boundaries to retain flat normals, without mutating the snapshot.
        int count = snapshot.TriangleIndices.Count;
        var positions = new Vector3Collection(count);
        var indices = new IntCollection(count);
        var normals = new Vector3Collection(count);
        for (int i = 0; i < count; i += 3)
        {
            Vector3 a = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i]]);
            Vector3 b = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i + 1]]);
            Vector3 c = ConvertPoint(snapshot.Positions[snapshot.TriangleIndices[i + 2]]);
            Vector3 cross = Vector3.Cross(b - a, c - a);
            float length = cross.Length();
            if (!float.IsFinite(length) || length == 0)
                throw new InvalidOperationException("MESH_ADAPTER_INVALID_NORMAL");

            Vector3 normal = cross / length;
            positions.Add(a);
            positions.Add(b);
            positions.Add(c);
            for (int j = 0; j < 3; j++)
            {
                indices.Add(i + j);
                normals.Add(normal);
            }
        }

        return new MeshGeometry3D
        {
            Positions = positions,
            Indices = indices,
            Normals = normals
        };
    }

    private static Vector3 ConvertPoint(MeshPoint p) =>
        new(ExactSingle(p.X), ExactSingle(p.Y), ExactSingle(p.Z));

    private static float ExactSingle(double value)
    {
        float converted = (float)value;
        if (!float.IsFinite(converted) || (double)converted != value)
            throw new InvalidOperationException("MESH_ADAPTER_PRECISION");
        return converted;
    }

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

    private static void ExpectRejection(MeshSnapshot snapshot, string code)
    {
        try { _ = Convert(snapshot); }
        catch (InvalidOperationException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException($"Expected adapter rejection: {code}");
    }
}
