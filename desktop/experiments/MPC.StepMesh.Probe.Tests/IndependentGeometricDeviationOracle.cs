using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Test-only independent oracle: exact extrema of radial distance over a
// triangle (in real arithmetic), not a sample grid or producer tolerance claim.
// Limited to the canonical sphere and Z-aligned cylinder families in S01.
internal static class IndependentGeometricDeviationOracle
{
    internal readonly record struct Deviation(double Inward, double Outward)
    {
        internal double Maximum => Math.Max(Inward, Outward);
    }

    internal static Deviation Sphere(MeshPoint a, MeshPoint b, MeshPoint c,
        MeshPoint center, double radius) =>
        Measure(Sub(a, center), Sub(b, center), Sub(c, center), radius);

    internal static Deviation ZCylinder(MeshPoint a, MeshPoint b, MeshPoint c,
        MeshPoint axisOrigin, double radius)
    {
        MeshPoint Radial(MeshPoint p) => new(p.X - axisOrigin.X, p.Y - axisOrigin.Y, 0);
        return Measure(Radial(a), Radial(b), Radial(c), radius);
    }

    private static Deviation Measure(MeshPoint a, MeshPoint b, MeshPoint c, double radius)
    {
        // Finite, bounded fixture arithmetic; do not let invalid metrics pass.
        if (!double.IsFinite(radius) || radius <= 0 ||
            !Finite(a) || !Finite(b) || !Finite(c))
            throw new ArgumentException("ORACLE_INVALID_GEOMETRY");

        // Norm is convex: the maximum over the filled triangle is at a vertex.
        double maximumSquared = Math.Max(Dot(a, a), Math.Max(Dot(b, b), Dot(c, c)));

        // A minimum is either on an edge or at the perpendicular projection
        // onto the triangle plane. A degenerate radial projection (cylinder
        // side) is a segment/point, completely covered by the edge candidates.
        double minimumSquared = Math.Min(SegmentMinimum(a, b),
            Math.Min(SegmentMinimum(b, c), SegmentMinimum(c, a)));
        var n = Cross(Sub(b, a), Sub(c, a));
        double nn = Dot(n, n);
        if (nn > 0)
        {
            var projected = Scale(n, Dot(a, n) / nn);
            if (Inside(a, b, projected, n) && Inside(b, c, projected, n) &&
                Inside(c, a, projected, n))
                minimumSquared = Math.Min(minimumSquared, Dot(projected, projected));
        }

        if (!double.IsFinite(minimumSquared) || !double.IsFinite(maximumSquared) ||
            !double.IsFinite(nn) || minimumSquared < 0 || minimumSquared > maximumSquared)
            throw new ArgumentException("ORACLE_INVALID_METRIC");

        return new(Math.Max(0, radius - Math.Sqrt(minimumSquared)),
            Math.Max(0, Math.Sqrt(maximumSquared) - radius));
    }

    private static double SegmentMinimum(MeshPoint a, MeshPoint b)
    {
        var d = Sub(b, a);
        double dd = Dot(d, d);
        if (dd == 0) return Dot(a, a);
        double t = Math.Clamp(-Dot(a, d) / dd, 0, 1);
        var closest = new MeshPoint(a.X + t*d.X, a.Y + t*d.Y, a.Z + t*d.Z);
        return Dot(closest, closest);
    }

    private static bool Inside(MeshPoint a, MeshPoint b, MeshPoint p, MeshPoint n) =>
        Dot(Cross(Sub(b, a), Sub(p, a)), n) >= 0;

    private static bool Finite(MeshPoint p) =>
        double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);

    private static MeshPoint Sub(MeshPoint a, MeshPoint b) => new(a.X-b.X, a.Y-b.Y, a.Z-b.Z);
    private static MeshPoint Scale(MeshPoint a, double s) => new(a.X*s, a.Y*s, a.Z*s);
    private static MeshPoint Cross(MeshPoint a, MeshPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y, a.Z*b.X-a.X*b.Z, a.X*b.Y-a.Y*b.X);
    private static double Dot(MeshPoint a, MeshPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
