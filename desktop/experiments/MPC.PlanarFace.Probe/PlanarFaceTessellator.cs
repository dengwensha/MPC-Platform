using MPC.Geometry.Primitives;
using MPC.Mesh.Contract;
using MPC.Topology;
using MPC.Topology.Primitives;

namespace MPC.PlanarFace.Probe;

// Only synthetic, bounded planar triangle/quad faces. No product API.
internal static class PlanarFaceTessellator
{
    internal const double Limit = 1e6;
    internal const double DistanceTolerance = 1e-8;
    internal const double TurnTolerance = 1e-10;

    internal static MeshSnapshot Create(Face face, Guid revision, int faceIndex)
    {
        ArgumentNullException.ThrowIfNull(face);
        Require(revision != Guid.Empty && faceIndex >= 0, "PLANAR_ID");
        Require(Enum.IsDefined(face.Orientation), "PLANAR_ORIENTATION");
        if (face.Surface is not Plane3D plane)
            throw new ArgumentException("PLANAR_SURFACE");
        Require(face.InnerLoopUses.Count == 0, "PLANAR_HOLES");
        var uses = face.OuterLoopUse.Loop.EdgeUses;
        Require(uses.Count is 3 or 4, "PLANAR_EDGE_COUNT");

        var origin = Convert(plane.Origin);
        var surfaceNormal = Convert(plane.Normal);
        var normal = face.Orientation == FaceOrientation.Forward
            ? surfaceNormal : Scale(surfaceNormal, -1);
        Require(IsBounded(origin), "PLANAR_COORDINATE");
        var points = new MeshPoint[uses.Count];
        for (int i = 0; i < uses.Count; i++)
        {
            var use = uses[i];
            if (use.Edge.Curve is not Line3D line)
                throw new ArgumentException("PLANAR_EDGE_CURVE");
            var a = Convert(use.StartVertex.Position);
            var b = Convert(use.EndVertex.Position);
            var lineOrigin = Convert(line.Origin);
            var lineDirection = Convert(line.Direction);
            Require(IsBounded(a) && IsBounded(b) && IsBounded(lineOrigin), "PLANAR_COORDINATE");
            Require(Length(Subtract(b, a)) > DistanceTolerance, "PLANAR_DUPLICATE");
            Require(Math.Abs(Dot(Subtract(a, origin), surfaceNormal)) <= DistanceTolerance &&
                    Math.Abs(Dot(Subtract(b, origin), surfaceNormal)) <= DistanceTolerance, "PLANAR_COPLANAR");
            Require(Length(Cross(Subtract(a, lineOrigin), lineDirection)) <= DistanceTolerance &&
                    Length(Cross(Subtract(b, lineOrigin), lineDirection)) <= DistanceTolerance, "PLANAR_EDGE_GEOMETRY");
            points[i] = a;
        }
        if (face.OuterLoopUse.Direction == LoopUseDirection.Reversed)
            Array.Reverse(points);

        for (int i = 0; i < points.Length; i++)
            for (int j = i + 1; j < points.Length; j++)
                Require(Length(Subtract(points[i], points[j])) > DistanceTolerance, "PLANAR_DUPLICATE");

        // For a triangle or quadrilateral, uniformly strict positive turns
        // relative to the face normal establish simple, convex, oriented order.
        // Opposite winding is rejected, not silently healed.
        for (int i = 0; i < points.Length; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Length];
            var c = points[(i + 2) % points.Length];
            Require(Dot(Cross(Subtract(b, a), Subtract(c, b)), normal) > TurnTolerance,
                "PLANAR_CONVEX_OR_WINDING");
        }

        int[] indices = points.Length == 3 ? [0, 1, 2] : [0, 1, 2, 0, 2, 3];
        for (int i = 0; i < indices.Length; i += 3)
            Require(Dot(Cross(Subtract(points[indices[i + 1]], points[indices[i]]),
                Subtract(points[indices[i + 2]], points[indices[i]])), normal) > TurnTolerance,
                "PLANAR_TRIANGLE");
        return new MeshSnapshot(revision, MeshLengthUnit.UnitlessSynthetic,
            MeshCoordinateFrame.RightHandedZUp, points, indices,
            Enumerable.Repeat(normal, points.Length).ToArray(),
            Enumerable.Repeat(faceIndex, indices.Length / 3).ToArray());
    }

    private static void Require(bool condition, string code)
    {
        if (!condition) throw new ArgumentException(code);
    }
    private static MeshPoint Convert(Point3D p) => new(p.X, p.Y, p.Z);
    private static MeshPoint Convert(Vector3D p) => new(p.X, p.Y, p.Z);
    private static bool IsBounded(MeshPoint p) =>
        Math.Abs(p.X) <= Limit && Math.Abs(p.Y) <= Limit && Math.Abs(p.Z) <= Limit;
    private static MeshPoint Subtract(MeshPoint a, MeshPoint b) =>
        new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    private static MeshPoint Scale(MeshPoint a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);
    private static double Length(MeshPoint a) => Math.Sqrt(Dot(a, a));
}
