using System;

namespace MPC.Mesh.Contract;

// Only the proof-contract families already qualified in prototype work.
// Other families require their own proof contract before adding a discriminator.
public enum VerificationSurfaceFamily
{
    Plane = 1,
    Cylinder = 2,
    Sphere = 3,
    Cone = 4
}

public enum VerificationFaceSense
{
    Forward = 1,
    Reversed = 2
}

// Analytic SUPPORT only, in right-handed millimetre coordinates. No trim,
// extent, topology, source import or producer decision is made by this value.
public sealed class VerificationSurfaceReference
{
    public VerificationSurfaceFamily Family { get; }
    public MeshPoint Origin { get; } // plane point / axis point / sphere centre / cone apex
    public MeshPoint? Direction { get; } // plane normal / cylinder or positive-cone axis
    public double? RadiusMillimetres { get; }
    public double? SemiAngleRadians { get; } // geometric cone semi-angle, never tolerance

    private VerificationSurfaceReference(VerificationSurfaceFamily family, MeshPoint origin,
        MeshPoint? direction, double? radius, double? semiAngle)
    {
        if (!Finite(origin)) throw new ArgumentException("VERIFY_REFERENCE_ORIGIN");
        if (direction is MeshPoint d)
        {
            double norm2 = d.X * d.X + d.Y * d.Y + d.Z * d.Z;
            // Numeric reference-frame validation only, no healing or angular tolerance.
            if (!Finite(d) || !double.IsFinite(norm2) || Math.Abs(norm2 - 1) > 1e-10)
                throw new ArgumentException("VERIFY_REFERENCE_DIRECTION");
        }
        if (radius is double r && (!double.IsFinite(r) || r <= 0))
            throw new ArgumentException("VERIFY_REFERENCE_RADIUS");
        if (semiAngle is double angle && (!double.IsFinite(angle) || angle <= 0 || angle >= Math.PI / 2))
            throw new ArgumentException("VERIFY_REFERENCE_SEMI_ANGLE");
        Family = family;
        Origin = origin;
        Direction = direction;
        RadiusMillimetres = radius;
        SemiAngleRadians = semiAngle;
    }

    public static VerificationSurfaceReference Plane(MeshPoint point, MeshPoint normal) =>
        new(VerificationSurfaceFamily.Plane, point, normal, null, null);
    public static VerificationSurfaceReference Cylinder(MeshPoint axisPoint, MeshPoint axis, double radiusMillimetres) =>
        new(VerificationSurfaceFamily.Cylinder, axisPoint, axis, radiusMillimetres, null);
    public static VerificationSurfaceReference Sphere(MeshPoint centre, double radiusMillimetres) =>
        new(VerificationSurfaceFamily.Sphere, centre, null, radiusMillimetres, null);
    public static VerificationSurfaceReference Cone(MeshPoint apex, MeshPoint axis, double semiAngleRadians) =>
        new(VerificationSurfaceFamily.Cone, apex, axis, null, semiAngleRadians);

    private static bool Finite(MeshPoint p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);
}

// Exact-source, source-local STEP identifiers; not canonical CAD GUIDs or a
// general STEP registry. The trusted parent must authenticate source bytes and
// reconcile the reference against an independent import and trim.
public sealed class VerificationFaceReference
{
    public string SourceSha256 { get; }
    public string SourceRootId { get; }
    public string SourceFaceId { get; }
    public VerificationFaceSense Sense { get; }
    public VerificationSurfaceReference Surface { get; }

    public VerificationFaceReference(string sourceSha256, string sourceRootId,
        string sourceFaceId, VerificationFaceSense sense, VerificationSurfaceReference surface)
    {
        if (!IsHash(sourceSha256)) throw new ArgumentException("VERIFY_REFERENCE_SOURCE");
        if (!IsStepId(sourceRootId) || !IsStepId(sourceFaceId) || sourceRootId == sourceFaceId)
            throw new ArgumentException("VERIFY_REFERENCE_ID");
        if (!Enum.IsDefined(sense)) throw new ArgumentException("VERIFY_REFERENCE_SENSE");
        ArgumentNullException.ThrowIfNull(surface);
        SourceSha256 = sourceSha256;
        SourceRootId = sourceRootId;
        SourceFaceId = sourceFaceId;
        Sense = sense;
        Surface = surface;
    }

    private static bool IsHash(string? hash)
    {
        if (hash is null || hash.Length != 64) return false;
        foreach (char c in hash)
            if (!(c is >= '0' and <= '9' or >= 'A' and <= 'F')) return false;
        return true;
    }

    private static bool IsStepId(string? id)
    {
        if (id is null || id.Length is < 2 or > 10 || id[0] != '#' ||
            id[1] is < '1' or > '9') return false;
        for (int i = 2; i < id.Length; i++)
            if (id[i] is < '0' or > '9') return false;
        return true;
    }
}

// A single filled triangle selected from an immutable snapshot. The ordinal
// check only proves local membership, not source-ID correspondence; the
// independent parent must bind that association and prove ALL-face coverage.
public sealed class VerificationTriangleQuery
{
    public VerificationFaceReference Face { get; }
    public MeshSnapshot Mesh { get; }
    public ParametricMeshProfile Profile { get; }
    public int FaceOrdinal { get; }
    public int TriangleIndex { get; }

    public VerificationTriangleQuery(VerificationFaceReference face, MeshSnapshot mesh,
        ParametricMeshProfile profile, int faceOrdinal, int triangleIndex)
    {
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(profile);
        if (mesh.Unit != MeshLengthUnit.Millimetre || mesh.Frame != MeshCoordinateFrame.RightHandedZUp ||
            mesh.Normals.Count != mesh.Positions.Count || mesh.FaceIndices.Count != mesh.TriangleCount)
            throw new ArgumentException("VERIFY_QUERY_MESH");
        if (faceOrdinal < 0 || triangleIndex < 0 || triangleIndex >= mesh.TriangleCount ||
            mesh.FaceIndices[triangleIndex] != faceOrdinal)
            throw new ArgumentException("VERIFY_QUERY_ASSOCIATION");
        Face = face;
        Mesh = mesh;
        Profile = profile;
        FaceOrdinal = faceOrdinal;
        TriangleIndex = triangleIndex;
    }

    private int Vertex(int corner) => Mesh.TriangleIndices[3 * TriangleIndex + corner];
    public MeshPoint A => Mesh.Positions[Vertex(0)];
    public MeshPoint B => Mesh.Positions[Vertex(1)];
    public MeshPoint C => Mesh.Positions[Vertex(2)];
    public MeshPoint NormalA => Mesh.Normals[Vertex(0)];
    public MeshPoint NormalB => Mesh.Normals[Vertex(1)];
    public MeshPoint NormalC => Mesh.Normals[Vertex(2)];
}

// Separate continuous numeric checks on the entire selected triangle.
// The caller must verify the family and returned check kind, bind the
// request/source/face, aggregate results over all triangles, and prove trim
// and topology separately. No implementation or product admission here.
public interface IVerificationSurfaceOracle
{
    VerificationSurfaceFamily Family { get; }
    VerificationResult VerifySupportDeviation(VerificationTriangleQuery query);
    VerificationResult VerifyNormalField(VerificationTriangleQuery query);
}
