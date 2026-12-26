using System;

namespace MPC.Mesh.Contract;

// A result value, not an authentication token or authorization to publish a mesh.
public enum VerificationOutcome
{
    Inconclusive = 0,
    Certified = 1,
    Violation = 2
}

public enum VerificationCheck
{
    SupportDeviation = 1,
    NormalField = 2,
    TrimCoverage = 3,
    Topology = 4
}

public enum VerificationMetric
{
    SignedSupportResidualMillimetres = 1,
    FacetNormalDot = 2
}

// Conservative enclosure, not a sampled extremum or a measured deviation.
// The producing oracle is responsible for numerical soundness and its scope.
public sealed class VerificationEnclosure
{
    public VerificationMetric Metric { get; }
    public double Lower { get; }
    public double Upper { get; }

    public VerificationEnclosure(VerificationMetric metric, double lower, double upper)
    {
        if (!Enum.IsDefined(metric))
            throw new ArgumentException("VERIFY_METRIC");
        if (!double.IsFinite(lower) || !double.IsFinite(upper) || lower > upper)
            throw new ArgumentException("VERIFY_ENCLOSURE");
        if (metric == VerificationMetric.FacetNormalDot && (lower < -1 || upper > 1))
            throw new ArgumentException("VERIFY_DOT_RANGE");
        Metric = metric;
        Lower = lower;
        Upper = upper;
    }
}

// Family-independent, immutable report for one required check of one scope.
// Certified is an oracle claim: the caller must separately bind trusted source,
// profile, face/scope and mesh, verify the applicable limits, and prove coverage.
// No new angle, chord or machining policy is defined here.
public sealed class VerificationResult
{
    public VerificationCheck Check { get; }
    public VerificationOutcome Outcome { get; }
    public VerificationEnclosure? Enclosure { get; }

    public VerificationResult(VerificationCheck check, VerificationOutcome outcome,
        VerificationEnclosure? enclosure = null)
    {
        if (!Enum.IsDefined(check))
            throw new ArgumentException("VERIFY_CHECK");
        if (!Enum.IsDefined(outcome))
            throw new ArgumentException("VERIFY_OUTCOME");

        VerificationMetric? expected = check switch
        {
            VerificationCheck.SupportDeviation => VerificationMetric.SignedSupportResidualMillimetres,
            VerificationCheck.NormalField => VerificationMetric.FacetNormalDot,
            _ => null
        };

        if (enclosure is not null && enclosure.Metric != expected)
            throw new ArgumentException("VERIFY_ENCLOSURE_METRIC");
        if (outcome == VerificationOutcome.Certified && expected.HasValue && enclosure is null)
            throw new ArgumentException("VERIFY_ENCLOSURE_REQUIRED");
        // Positive winding is mandatory, not an angular smoothness tolerance.
        if (outcome == VerificationOutcome.Certified &&
            check == VerificationCheck.NormalField && enclosure!.Lower <= 0)
            throw new ArgumentException("VERIFY_NORMAL_WINDING");

        Check = check;
        Outcome = outcome;
        Enclosure = enclosure;
    }

    // Structural rollup for exactly one result per required check within the
    // SAME already-bound verification scope. Not a face association or mesh gate.
    // Malformed or incomplete sets are inconclusive; in a complete set a
    // proved violation dominates inconclusive, and only four Certified pass.
    public static VerificationOutcome Combine(params VerificationResult[] results)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (results.Length != 4)
            return VerificationOutcome.Inconclusive;

        int seen = 0;
        bool violation = false, unresolved = false;
        foreach (var result in results)
        {
            if (result is null)
                return VerificationOutcome.Inconclusive;
            int bit = 1 << ((int)result.Check - 1);
            if ((seen & bit) != 0)
                return VerificationOutcome.Inconclusive;
            seen |= bit;
            violation |= result.Outcome == VerificationOutcome.Violation;
            unresolved |= result.Outcome != VerificationOutcome.Certified;
        }

        if (seen != 15)
            return VerificationOutcome.Inconclusive;
        return violation ? VerificationOutcome.Violation :
            unresolved ? VerificationOutcome.Inconclusive : VerificationOutcome.Certified;
    }
}
