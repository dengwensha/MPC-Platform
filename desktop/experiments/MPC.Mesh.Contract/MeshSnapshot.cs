using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace MPC.Mesh.Contract;

public enum MeshLengthUnit
{
    UnitlessSynthetic = 1,
    Millimetre = 2,
    Metre = 3
}

public enum MeshCoordinateFrame
{
    RightHandedZUp = 1
}

public readonly record struct MeshPoint(double X, double Y, double Z);
public readonly record struct MeshBounds(MeshPoint Minimum, MeshPoint Maximum);

// Experimental, presentation-neutral snapshot. It carries declared metadata,
// not proof of physical dimensions or canonical topology validity.
public sealed class MeshSnapshot
{
    public const int FormatVersion = 1;
    // Deliberately small synthetic-probe limits, not product capacity budgets.
    public const int MaxPositions = 4096;
    public const int MaxTriangles = 8192;
    // Explicit opt-in for the bounded dense headless prototype. Existing constructors retain their original cap.
    public const int DensePrototypeMaxPositions = 65536;
    public const int DensePrototypeMaxTriangles = 131072;

    private readonly ReadOnlyCollection<MeshPoint> _positions;
    private readonly ReadOnlyCollection<int> _triangleIndices;
    private readonly ReadOnlyCollection<MeshPoint> _normals;
    private readonly ReadOnlyCollection<int> _faceIndices;

    public Guid Revision { get; }
    public MeshLengthUnit Unit { get; }
    public MeshCoordinateFrame Frame { get; }
    public IReadOnlyList<MeshPoint> Positions => _positions;
    public IReadOnlyList<int> TriangleIndices => _triangleIndices;
    public IReadOnlyList<MeshPoint> Normals => _normals;
    // Nonnegative snapshot-local association, never a persistent CAD identity.
    public IReadOnlyList<int> FaceIndices => _faceIndices;
    public MeshBounds Bounds { get; }
    // Null identifies a legacy/synthetic snapshot; never an implicit verified policy.
    public MeshProvenance? Provenance { get; }
    public int TriangleCount => _triangleIndices.Count / 3;

    public MeshSnapshot(
        Guid revision, MeshLengthUnit unit, MeshCoordinateFrame frame,
        ReadOnlySpan<MeshPoint> positions, ReadOnlySpan<int> triangleIndices,
        ReadOnlySpan<MeshPoint> normals = default, ReadOnlySpan<int> faceIndices = default)
        : this(revision, unit, frame, positions, triangleIndices, normals, faceIndices, MaxPositions, MaxTriangles, null)
    {
    }

    // Explicit tagged overload retains the existing untagged constructor.
    public MeshSnapshot(
        Guid revision, MeshLengthUnit unit, MeshCoordinateFrame frame,
        ReadOnlySpan<MeshPoint> positions, ReadOnlySpan<int> triangleIndices,
        ReadOnlySpan<MeshPoint> normals, ReadOnlySpan<int> faceIndices, MeshProvenance provenance)
        : this(revision, unit, frame, positions, triangleIndices, normals, faceIndices,
            MaxPositions, MaxTriangles, provenance ?? throw new ArgumentException("MESH_PROVENANCE_REQUIRED", nameof(provenance)))
    {
    }

    public static MeshSnapshot CreateDensePrototype(
        Guid revision, MeshLengthUnit unit, MeshCoordinateFrame frame,
        ReadOnlySpan<MeshPoint> positions, ReadOnlySpan<int> triangleIndices,
        ReadOnlySpan<MeshPoint> normals, ReadOnlySpan<int> faceIndices) =>
        new(revision, unit, frame, positions, triangleIndices, normals, faceIndices,
            DensePrototypeMaxPositions, DensePrototypeMaxTriangles, null);

    public static MeshSnapshot CreateDensePrototype(
        Guid revision, MeshLengthUnit unit, MeshCoordinateFrame frame,
        ReadOnlySpan<MeshPoint> positions, ReadOnlySpan<int> triangleIndices,
        ReadOnlySpan<MeshPoint> normals, ReadOnlySpan<int> faceIndices, MeshProvenance provenance) =>
        new(revision, unit, frame, positions, triangleIndices, normals, faceIndices,
            DensePrototypeMaxPositions, DensePrototypeMaxTriangles,
            provenance ?? throw new ArgumentException("MESH_PROVENANCE_REQUIRED", nameof(provenance)));

    private MeshSnapshot(
        Guid revision, MeshLengthUnit unit, MeshCoordinateFrame frame,
        ReadOnlySpan<MeshPoint> positions, ReadOnlySpan<int> triangleIndices,
        ReadOnlySpan<MeshPoint> normals, ReadOnlySpan<int> faceIndices, int maxPositions, int maxTriangles, MeshProvenance? provenance)
    {
        if (revision == Guid.Empty)
            throw new ArgumentException("MESH_REVISION", nameof(revision));
        if (!Enum.IsDefined(unit))
            throw new ArgumentException("MESH_UNIT", nameof(unit));
        if (!Enum.IsDefined(frame))
            throw new ArgumentException("MESH_FRAME", nameof(frame));

        if (positions.Length < 3 || positions.Length > maxPositions)
            throw new ArgumentException("MESH_POSITION_COUNT", nameof(positions));
        if (triangleIndices.Length == 0 || triangleIndices.Length % 3 != 0 ||
            triangleIndices.Length > maxTriangles * 3)
            throw new ArgumentException("MESH_INDEX_COUNT", nameof(triangleIndices));
        if (!normals.IsEmpty && normals.Length != positions.Length)
            throw new ArgumentException("MESH_NORMAL_COUNT", nameof(normals));
        if (!faceIndices.IsEmpty && faceIndices.Length != triangleIndices.Length / 3)
            throw new ArgumentException("MESH_FACE_COUNT", nameof(faceIndices));

        if (provenance is not null && unit != MeshLengthUnit.Millimetre)
            throw new ArgumentException("MESH_PROVENANCE_UNIT", nameof(unit));
        if (provenance is not null && normals.IsEmpty)
            throw new ArgumentException("MESH_PROVENANCE_NORMALS", nameof(normals));

        // Check sizes before allocation, then validate only owned copies.
        var points = positions.ToArray();
        var indices = triangleIndices.ToArray();
        var normalValues = normals.ToArray();
        var associations = faceIndices.ToArray();

        foreach (var point in points)
            if (!IsFinite(point))
                throw new ArgumentException("MESH_NONFINITE_POSITION", nameof(positions));
        foreach (var normal in normalValues)
            if (!IsFinite(normal) || IsZero(normal))
                throw new ArgumentException("MESH_INVALID_NORMAL", nameof(normals));
        foreach (int face in associations)
            if (face < 0)
                throw new ArgumentException("MESH_INVALID_FACE", nameof(faceIndices));

        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i], b = indices[i + 1], c = indices[i + 2];
            if ((uint)a >= (uint)points.Length || (uint)b >= (uint)points.Length ||
                (uint)c >= (uint)points.Length)
                throw new ArgumentException("MESH_INDEX_RANGE", nameof(triangleIndices));
            if (a == b || b == c || a == c)
                throw new ArgumentException("MESH_DUPLICATE_INDEX", nameof(triangleIndices));

            // Reject zero or unrepresentable cross products; no geometric healing.
            var ab = Subtract(points[b], points[a]);
            var ac = Subtract(points[c], points[a]);
            var cross = new MeshPoint(
                ab.Y * ac.Z - ab.Z * ac.Y,
                ab.Z * ac.X - ab.X * ac.Z,
                ab.X * ac.Y - ab.Y * ac.X);
            if (!IsFinite(cross) || IsZero(cross))
                throw new ArgumentException("MESH_DEGENERATE_TRIANGLE", nameof(triangleIndices));
        }

        Revision = revision;
        Unit = unit;
        Frame = frame;
        Provenance = provenance;
        _positions = Array.AsReadOnly(points);
        _triangleIndices = Array.AsReadOnly(indices);
        _normals = Array.AsReadOnly(normalValues);
        _faceIndices = Array.AsReadOnly(associations);
        Bounds = CalculateBounds(points);
    }

    private static bool IsFinite(MeshPoint p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);

    private static bool IsZero(MeshPoint p) => p.X == 0 && p.Y == 0 && p.Z == 0;

    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    private static MeshBounds CalculateBounds(MeshPoint[] points)
    {
        MeshPoint min = points[0], max = points[0];
        foreach (var p in points)
        {
            min = new(Math.Min(min.X, p.X), Math.Min(min.Y, p.Y), Math.Min(min.Z, p.Z));
            max = new(Math.Max(max.X, p.X), Math.Max(max.Y, p.Y), Math.Max(max.Z, p.Z));
        }
        return new(min, max);
    }
}
