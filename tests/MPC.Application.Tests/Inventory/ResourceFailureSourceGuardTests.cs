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
        // Preserve the independently reviewed N03 snapshot. M10-A01 adds exactly
        // this extraction/stream entry point and no other source change.
        // This is a development candidate delta, not independent approval;
        // the reader still requires eligibility-impact review before merge.
        const string anchor = "        var headerMatch =\n            HeaderSectionRegex.Match(content);";
        const string captureDelta = """
                    return ReadContent(content);
                }

                /// <summary>Reads a caller-owned capture from its current position, without
                /// a path or reopening a file. Leaves the stream open and uses the same
                /// UTF-8 fallback and BOM detection as Read(path). Stream access failures
                /// propagate to the owner; this entry point does not issue capture evidence.</summary>
                public CadConnectorResult<StepHeaderInfo> ReadCaptured(Stream capture)
                {
                    ArgumentNullException.ThrowIfNull(capture);
                    using var text = new StreamReader(capture, Encoding.UTF8,
                        detectEncodingFromByteOrderMarks: true, bufferSize: 1024, leaveOpen: true);
                    return ReadContent(text.ReadToEnd());
                }

                private static CadConnectorResult<StepHeaderInfo> ReadContent(string content)
                {
            """ + "\n";
        int index = reviewed.IndexOf(anchor, StringComparison.Ordinal);
        Assert.True(index >= 0);
        Assert.Equal(index, reviewed.LastIndexOf(anchor, StringComparison.Ordinal));
        // Raw string literal newlines follow the compiler's source checkout.
        // Normalize the explicit delta, just like the two pinned source texts.
        Assert.Equal(reviewed.Insert(index, captureDelta.Replace("\r\n", "\n", StringComparison.Ordinal)), source);
    }
}
