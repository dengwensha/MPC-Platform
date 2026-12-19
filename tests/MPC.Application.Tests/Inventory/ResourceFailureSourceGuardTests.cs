namespace MPC.Application.Tests.Inventory;

public sealed class ResourceFailureSourceGuardTests
{
    [Fact]
    public void HeaderReader_MatchesReviewedSourceIncludingBothResourceFilters()
    {
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "ResourceAudit", "StepHeaderReader.cs.txt")).Replace("\r\n", "\n", StringComparison.Ordinal);
        string reviewed = File.ReadAllText(Path.Combine(AppContext.BaseDirectory,
            "ResourceAudit", "StepHeaderReader.reviewed.txt")).Replace("\r\n", "\n", StringComparison.Ordinal);
        // Snapshot updated only after independent MPC-UI-SR01-DR02 review of e3aeee9.
        Assert.Equal(reviewed, source);
    }
}
