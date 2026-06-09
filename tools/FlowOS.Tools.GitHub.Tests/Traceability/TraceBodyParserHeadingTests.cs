using FlowOS.Tools.GitHub.Traceability;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Traceability;

/// <summary>
/// Regression for #757: extraction must accept the GitHub issue-form heading format
/// (## Label / ### Label, value on the next line), not only inline "Label: value".
/// </summary>
public class TraceBodyParserHeadingTests
{
    [Fact]
    public void HeadingForm_TraceIds_IsExtracted()
    {
        var body = "## Summary\nx\n\n## Trace IDs\nTRC-SEO-001\n\n## Invariants Covered\nINV-1\n";
        var fields = TraceBodyParser.Parse(body);
        Assert.Equal("TRC-SEO-001", fields.TraceIds);
        Assert.Equal("INV-1", fields.InvariantsCovered);
    }

    [Fact]
    public void TripleHashHeading_IsExtracted()
    {
        var fields = TraceBodyParser.Parse("### Trace IDs\n\nTRC-CD-001\n");
        Assert.Equal("TRC-CD-001", fields.TraceIds);
    }

    [Fact]
    public void InlineForm_StillWorks()
    {
        var fields = TraceBodyParser.Parse("Trace IDs: TRC-001\nEvents Affected: FooHappened\n");
        Assert.Equal("TRC-001", fields.TraceIds);
        Assert.Equal("FooHappened", fields.EventsAffected);
    }

    [Fact]
    public void SingularTraceIdLabel_IsAccepted()
        => Assert.Equal("TRC-9", TraceBodyParser.Parse("Trace ID: TRC-9").TraceIds);

    [Fact]
    public void HeadingWithNoValue_IsNull()
        => Assert.Null(TraceBodyParser.Parse("## Trace IDs\n\n## Next\nx").TraceIds);

    [Fact]
    public void Missing_IsNull()
        => Assert.Null(TraceBodyParser.Parse("## Summary\nno trace here").TraceIds);

    [Fact]
    public void NAValue_IsCapturedThenTreatedAsMissingByHelper()
    {
        var fields = TraceBodyParser.Parse("## Trace IDs\nN/A\n");
        Assert.Equal("N/A", fields.TraceIds);
        Assert.True(TraceBodyParser.IsMissing(fields.TraceIds));
    }

    [Fact]
    public void CommandQueryScope_HeadingForm_IsExtracted()
        => Assert.Equal("DoThing", TraceBodyParser.Parse("## Command/Query Scope\nDoThing\n").CommandQueryScope);
}
