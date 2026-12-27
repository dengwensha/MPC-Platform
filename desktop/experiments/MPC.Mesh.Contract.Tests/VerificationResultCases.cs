using System;
using MPC.Mesh.Contract;

namespace MPC.Mesh.Contract.Tests;

internal static class VerificationResultCases
{
    private static VerificationResult Deviation() =>
        new(VerificationCheck.SupportDeviation, VerificationOutcome.Certified,
            new(VerificationMetric.SignedSupportResidualMillimetres, -0.01, 0.02));

    private static VerificationResult Normal() =>
        new(VerificationCheck.NormalField, VerificationOutcome.Certified,
            new(VerificationMetric.FacetNormalDot, 0.5, 1));

    private static VerificationResult Trim(VerificationOutcome outcome = VerificationOutcome.Certified) =>
        new(VerificationCheck.TrimCoverage, outcome);

    private static VerificationResult Topology(VerificationOutcome outcome = VerificationOutcome.Certified) =>
        new(VerificationCheck.Topology, outcome);

    internal static void CertifiedComplete()
    {
        Require(VerificationResult.Combine(Deviation(), Topology(), Trim(), Normal()) == VerificationOutcome.Certified);
        Require(Deviation().Enclosure!.Lower == -0.01 && Deviation().Enclosure!.Upper == 0.02);
        Require(Normal().Enclosure!.Metric == VerificationMetric.FacetNormalDot);
    }

    internal static void InconclusiveDefault()
    {
        Require(default(VerificationOutcome) == VerificationOutcome.Inconclusive);
        var incomplete = new VerificationResult(VerificationCheck.SupportDeviation, default);
        Require(VerificationResult.Combine(incomplete, Normal(), Trim(), Topology()) == VerificationOutcome.Inconclusive);
    }

    internal static void ViolationDominates()
    {
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(VerificationOutcome.Inconclusive),
            Topology(VerificationOutcome.Violation)) == VerificationOutcome.Violation);
    }

    internal static void MissingOrDuplicate()
    {
        Require(VerificationResult.Combine() == VerificationOutcome.Inconclusive);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim()) == VerificationOutcome.Inconclusive);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(), Trim()) == VerificationOutcome.Inconclusive);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(), Topology(), Topology()) == VerificationOutcome.Inconclusive);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(), null!) == VerificationOutcome.Inconclusive);
    }

    internal static void UnknownValues()
    {
        Reject("VERIFY_CHECK", () => new VerificationResult(0, VerificationOutcome.Certified));
        Reject("VERIFY_OUTCOME", () => new VerificationResult(VerificationCheck.Topology, (VerificationOutcome)99));
        Reject("VERIFY_METRIC", () => new VerificationEnclosure(0, 0, 1));
    }

    internal static void InvalidEnclosure()
    {
        Reject("VERIFY_ENCLOSURE", () => new VerificationEnclosure(VerificationMetric.SignedSupportResidualMillimetres, 1, 0));
        Reject("VERIFY_ENCLOSURE", () => new VerificationEnclosure(VerificationMetric.SignedSupportResidualMillimetres, double.NaN, 1));
        Reject("VERIFY_ENCLOSURE", () => new VerificationEnclosure(VerificationMetric.SignedSupportResidualMillimetres, 0, double.PositiveInfinity));
        Reject("VERIFY_DOT_RANGE", () => new VerificationEnclosure(VerificationMetric.FacetNormalDot, -1.01, 1));
        Reject("VERIFY_DOT_RANGE", () => new VerificationEnclosure(VerificationMetric.FacetNormalDot, 0, 1.01));
    }

    internal static void MetricMismatch()
    {
        Reject("VERIFY_ENCLOSURE_METRIC", () => new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Certified, Deviation().Enclosure));
        Reject("VERIFY_ENCLOSURE_METRIC", () => new VerificationResult(VerificationCheck.TrimCoverage, VerificationOutcome.Certified, Normal().Enclosure));
        Reject("VERIFY_ENCLOSURE_METRIC", () => new VerificationResult(VerificationCheck.SupportDeviation, VerificationOutcome.Violation, Normal().Enclosure));
    }

    internal static void RequiredNumericEvidence()
    {
        Reject("VERIFY_ENCLOSURE_REQUIRED", () => new VerificationResult(VerificationCheck.SupportDeviation, VerificationOutcome.Certified));
        Reject("VERIFY_ENCLOSURE_REQUIRED", () => new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Certified));
        Require(new VerificationResult(VerificationCheck.SupportDeviation, VerificationOutcome.Violation).Enclosure is null);
        Require(new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Inconclusive).Enclosure is null);
    }

    internal static void WindingNotAngle()
    {
        Reject("VERIFY_NORMAL_WINDING", () => new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Certified,
            new(VerificationMetric.FacetNormalDot, 0, 1)));
        Reject("VERIFY_NORMAL_WINDING", () => new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Certified,
            new(VerificationMetric.FacetNormalDot, -1, 1)));
        Require(Normal().Outcome == VerificationOutcome.Certified); // no hidden 0.9995 or default angle
        Require(new VerificationResult(VerificationCheck.NormalField, VerificationOutcome.Violation,
            new(VerificationMetric.FacetNormalDot, -1, 0)).Outcome == VerificationOutcome.Violation);
    }

    internal static void DiscreteEvidence()
    {
        Require(Trim().Enclosure is null && Topology().Enclosure is null);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(VerificationOutcome.Violation), Topology()) ==
            VerificationOutcome.Violation);
        Require(VerificationResult.Combine(Deviation(), Normal(), Trim(), Topology(VerificationOutcome.Inconclusive)) ==
            VerificationOutcome.Inconclusive);
    }

    private static void Reject(string code, Action action)
    {
        try { action(); }
        catch (ArgumentException ex) when (ex.Message == code) { return; }
        throw new InvalidOperationException("Expected " + code);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException("VC01_RESULT_ASSERTION");
    }
}
