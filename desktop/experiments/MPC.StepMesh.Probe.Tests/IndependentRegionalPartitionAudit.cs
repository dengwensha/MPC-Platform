using MPC.Mesh.Contract;
using MPC.Viewer.Rendering;
using static MPC.StepMesh.Probe.Tests.IndependentRegionalPrecisionOracle;

namespace MPC.StepMesh.Probe.Tests;

// Untrusted candidate record with explicit source-triangle/face and region identities.
// Vertex order is source triangle order, not an independently generated triangle.
internal readonly record struct RegionalTriangleCandidate(int RegionOrdinal, int TriangleOrdinal,
    int FaceOrdinal, RegionalOracleVertex A, RegionalOracleVertex B, RegionalOracleVertex C);

// Test-only oracle; never calls the producer or adapter and never builds geometry.
internal static class IndependentRegionalPartitionAudit
{
    internal static string? Audit(MeshSnapshot expected, RegionalCoordinatePlan plan,
        ReadOnlySpan<RegionalTriangleCandidate> candidates)
    {
        if (!ReferenceEquals(expected,plan.Source))
            return "REGION_AUDIT_SOURCE";
        if (candidates.Length != expected.TriangleCount)
            return "REGION_AUDIT_COVERAGE";

        // Reconstruct the expected assignments from the source-bound plan.
        var assignment = new int[expected.TriangleCount];
        Array.Fill(assignment,-1);
        for (int region = 0; region < plan.Regions.Count; region++)
            foreach (int ordinal in plan.Regions[region].TriangleOrdinals)
            {
                if ((uint)ordinal >= (uint)assignment.Length || assignment[ordinal] != -1)
                    return "REGION_AUDIT_PLAN";
                assignment[ordinal] = region;
            }

        var seen = new bool[expected.TriangleCount];
        // Include exact coincident source positions even when source indices differ
        // (e.g. hard-normal face boundaries). No proximity welding or topology inference.
        var bySourcePosition = new Dictionary<MeshPoint, RegionalOracleVertex>();
        foreach (var candidate in candidates)
        {
            int triangle = candidate.TriangleOrdinal;
            if ((uint)triangle >= (uint)seen.Length)
                return "REGION_AUDIT_TRIANGLE_RANGE";
            if (seen[triangle])
                return "REGION_AUDIT_DUPLICATE";
            seen[triangle] = true;
            if ((uint)candidate.RegionOrdinal >= (uint)plan.Regions.Count ||
                candidate.RegionOrdinal != assignment[triangle])
                return "REGION_AUDIT_REGION";
            if (candidate.FaceOrdinal != expected.FaceIndices[triangle])
                return "REGION_AUDIT_FACE";

            var origin = plan.Regions[candidate.RegionOrdinal].Origin;
            if (candidate.A.Origin != origin || candidate.B.Origin != origin || candidate.C.Origin != origin)
                return "REGION_AUDIT_ORIGIN";

            int at = 3*triangle;
            var a = expected.Positions[expected.TriangleIndices[at]];
            var b = expected.Positions[expected.TriangleIndices[at+1]];
            var c = expected.Positions[expected.TriangleIndices[at+2]];
            if (!PositionWithinBudget(a,candidate.A) || !PositionWithinBudget(b,candidate.B) ||
                !PositionWithinBudget(c,candidate.C))
                return "REGION_AUDIT_POSITION";
            if (!PreservesOrientation(a,b,c,candidate.A,candidate.B,candidate.C))
                return "REGION_AUDIT_WINDING";
            if (!Observe(a,candidate.A) || !Observe(b,candidate.B) || !Observe(c,candidate.C))
                return "REGION_AUDIT_SEAM";
        }

        return seen.All(value => value) ? null : "REGION_AUDIT_COVERAGE";

        bool Observe(MeshPoint source, RegionalOracleVertex vertex)
        {
            if (bySourcePosition.TryGetValue(source,out var prior))
                return SameReconstructedPoint(prior,vertex);
            bySourcePosition.Add(source,vertex);
            return true;
        }
    }
}
