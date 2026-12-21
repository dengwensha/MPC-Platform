using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Test-only independent oracle: exact extrema of radial distance over a
// triangle (in real arithmetic), not a sample grid or producer tolerance claim.
// Supporting surfaces only: sphere and right circular cylinder. No trim or admission proof.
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

    // UI-04-A01-S01: bounded analytic verification only. The existing Z path
    // remains unchanged until the generalized verifier is qualified. These
    // are arithmetic-domain limits, not machining or profile acceptance limits.
    private const double MaximumCoordinateMm = 1_000_000;
    internal static Deviation Cylinder(MeshPoint a, MeshPoint b, MeshPoint c,
        MeshPoint axisOrigin, MeshPoint axisDirection, double radius)
    {
        if (!Bounded(a) || !Bounded(b) || !Bounded(c) || !Bounded(axisOrigin) ||
            !double.IsFinite(radius) || radius <= 0 || radius > MaximumCoordinateMm)
            throw new ArgumentException("ORACLE_INVALID_GEOMETRY");

        var n = Unit(axisDirection);
        // Pick the least-aligned world basis vector only to construct a stable
        // transverse orthonormal chart. Distances do not depend on chart choice.
        double nx = Math.Abs(n.X), ny = Math.Abs(n.Y), nz = Math.Abs(n.Z);
        MeshPoint seed = nx <= ny && nx <= nz ? new(1, 0, 0) :
            ny <= nz ? new(0, 1, 0) : new(0, 0, 1);
        var u = Unit(Cross(n, seed));
        var v = Unit(Cross(n, u));
        MeshPoint Radial(MeshPoint p)
        {
            var q = Sub(p, axisOrigin);
            return new(Dot(q, u), Dot(q, v), 0);
        }
        return Measure(Radial(a), Radial(b), Radial(c), radius);
    }

    private static bool Bounded(MeshPoint p) => Finite(p) &&
        Math.Abs(p.X) <= MaximumCoordinateMm && Math.Abs(p.Y) <= MaximumCoordinateMm &&
        Math.Abs(p.Z) <= MaximumCoordinateMm;

    private static MeshPoint Unit(MeshPoint p)
    {
        if (!Finite(p)) throw new ArgumentException("ORACLE_INVALID_GEOMETRY");
        double largest = Math.Max(Math.Abs(p.X), Math.Max(Math.Abs(p.Y), Math.Abs(p.Z)));
        if (!(largest > 0)) throw new ArgumentException("ORACLE_INVALID_GEOMETRY");
        // Divide components directly: avoid overflow/underflow when the axis
        // is supplied with a very large or small finite magnitude.
        var scaled = new MeshPoint(p.X / largest, p.Y / largest, p.Z / largest);
        return Scale(scaled, 1 / Math.Sqrt(Dot(scaled, scaled)));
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
