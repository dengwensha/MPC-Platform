using System;
using System.Numerics;
using MPC.Mesh.Contract;

namespace MPC.StepMesh.Probe.Tests;

// Test-only reference. Treats finite IEEE inputs as exact dyadics; never calls
// the region plan, renderer, producer, float subtraction or double reconstruction.
// Every coordinate is an integer multiple of 2^-1074 mm.
internal readonly record struct RegionalOracleVertex(MeshPoint Origin, float X, float Y, float Z);

internal static class IndependentRegionalPrecisionOracle
{
    private const double ExistingComponentLimit = 1e-5;
    private static readonly BigInteger Limit = Units(ExistingComponentLimit);

    internal static bool PositionWithinBudget(MeshPoint source, RegionalOracleVertex candidate)
    {
        if (!TryPoint(source, out var p) || !TryReconstruct(candidate, out var r))
            return false;
        var delta = r - p;
        return BigInteger.Abs(delta.X) <= Limit && BigInteger.Abs(delta.Y) <= Limit &&
            BigInteger.Abs(delta.Z) <= Limit;
    }

    // Exact agreement in the model frame is stronger than separate position checks.
    // This is NOT a proof of equality after shader/camera/projective arithmetic.
    internal static bool SameReconstructedPoint(RegionalOracleVertex first, RegionalOracleVertex second) =>
        TryReconstruct(first, out var a) && TryReconstruct(second, out var b) && a == b;

    // Independent exact camera expansion check. Float components are widened
    // by the caller; arithmetic here stays in integer dyadic units.
    internal static bool CameraExpansionMatches(RegionalOracleVertex model,MeshPoint anchor,
        MeshPoint high,MeshPoint low) =>
        TryReconstruct(model,out var p) && TryPoint(anchor,out var a) &&
        TryPoint(high,out var h) && TryPoint(low,out var l) && p-a==h+l;

    // Necessary noncollapse and source-relative winding condition only.
    // Normal and explicit-angle policies remain separate mandatory checks.
    internal static bool PreservesOrientation(MeshPoint a, MeshPoint b, MeshPoint c,
        RegionalOracleVertex ra, RegionalOracleVertex rb, RegionalOracleVertex rc)
    {
        if (!TryPoint(a, out var p) || !TryPoint(b, out var q) || !TryPoint(c, out var r) ||
            !TryReconstruct(ra, out var u) || !TryReconstruct(rb, out var v) || !TryReconstruct(rc, out var w))
            return false;
        return Dot(Cross(q-p, r-p), Cross(v-u, w-u)).Sign > 0;
    }

    private static bool TryReconstruct(RegionalOracleVertex candidate, out ExactPoint result)
    {
        result = default;
        if (!TryPoint(candidate.Origin, out var origin) ||
            !float.IsFinite(candidate.X) || !float.IsFinite(candidate.Y) || !float.IsFinite(candidate.Z))
            return false;
        // Binary32 -> binary64 widening is exact, so no numeric error is introduced.
        result = origin + new ExactPoint(Units(candidate.X), Units(candidate.Y), Units(candidate.Z));
        return true;
    }

    private static bool TryPoint(MeshPoint point, out ExactPoint result)
    {
        result = default;
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y) || !double.IsFinite(point.Z))
            return false;
        result = new(Units(point.X), Units(point.Y), Units(point.Z));
        return true;
    }

    private static BigInteger Units(double value)
    {
        long bits = BitConverter.DoubleToInt64Bits(value);
        int exponent = (int)((bits >> 52) & 0x7ff);
        long fraction = bits & 0x000fffffffffffffL;
        if (exponent == 0x7ff)
            throw new ArgumentException("ORACLE_NONFINITE", nameof(value));
        BigInteger result = exponent == 0
            ? new BigInteger(fraction)
            : new BigInteger(fraction | (1L << 52)) << (exponent-1);
        return bits < 0 ? -result : result;
    }

    private readonly record struct ExactPoint(BigInteger X, BigInteger Y, BigInteger Z)
    {
        public static ExactPoint operator +(ExactPoint a, ExactPoint b) => new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static ExactPoint operator -(ExactPoint a, ExactPoint b) => new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
    }

    private static ExactPoint Cross(ExactPoint a, ExactPoint b) =>
        new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    private static BigInteger Dot(ExactPoint a, ExactPoint b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
}
