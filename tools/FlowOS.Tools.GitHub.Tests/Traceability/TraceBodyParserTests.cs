using FlowOS.Tools.GitHub.Traceability;

namespace FlowOS.Tools.GitHub.Tests.Traceability;

public sealed class TraceBodyParserTests
{
    [Fact]
    public void Parse_ExtractsAllFields_WhenPresent()
    {
        const string body = """
            Parent relation: #128

            Trace IDs: TRC-GOVERNANCE-001

            Invariants Covered: INV-ARCH-001

            Events Affected: ArchCheckPassed, ArchCheckFailed

            Command/Query Scope: ValidateArchCompliance, GetArchViolations
            """;

        var fields = TraceBodyParser.Parse(body);

        Assert.Equal("TRC-GOVERNANCE-001", fields.TraceIds);
        Assert.Equal("INV-ARCH-001", fields.InvariantsCovered);
        Assert.Equal("ArchCheckPassed, ArchCheckFailed", fields.EventsAffected);
        Assert.Equal("ValidateArchCompliance, GetArchViolations", fields.CommandQueryScope);
        Assert.True(fields.HasParentRelation);
    }

    [Fact]
    public void Parse_ReturnsNulls_WhenBodyIsEmpty()
    {
        var fields = TraceBodyParser.Parse(string.Empty);

        Assert.Null(fields.TraceIds);
        Assert.Null(fields.InvariantsCovered);
        Assert.Null(fields.EventsAffected);
        Assert.Null(fields.CommandQueryScope);
        Assert.False(fields.HasParentRelation);
    }

    [Fact]
    public void IsTrcTbd_ReturnsTrue_WhenValueContainsTrcTbd()
    {
        Assert.True(TraceBodyParser.IsTrcTbd("TRC-TBD-GOVERNANCE"));
        Assert.True(TraceBodyParser.IsTrcTbd("trc-tbd"));
        Assert.False(TraceBodyParser.IsTrcTbd("TRC-GOVERNANCE-001"));
        Assert.False(TraceBodyParser.IsTrcTbd(null));
    }

    [Fact]
    public void HasValidTraceId_ReturnsFalse_ForNullOrTrcTbd()
    {
        Assert.False(TraceBodyParser.HasValidTraceId(null));
        Assert.False(TraceBodyParser.HasValidTraceId(""));
        Assert.False(TraceBodyParser.HasValidTraceId("TRC-TBD-GOVERNANCE"));
        Assert.True(TraceBodyParser.HasValidTraceId("TRC-GOVERNANCE-001"));
    }

    [Fact]
    public void IsMissing_ReturnsTrue_ForNullEmptyNaAndTbd()
    {
        Assert.True(TraceBodyParser.IsMissing(null));
        Assert.True(TraceBodyParser.IsMissing(""));
        Assert.True(TraceBodyParser.IsMissing("N/A"));
        Assert.True(TraceBodyParser.IsMissing("TBD"));
        Assert.False(TraceBodyParser.IsMissing("INV-ARCH-001"));
    }

    [Fact]
    public void Parse_DetectsParentRelation_WithOrWithoutHash()
    {
        Assert.True(TraceBodyParser.Parse("Parent relation: #128").HasParentRelation);
        Assert.True(TraceBodyParser.Parse("Parent relation: 128").HasParentRelation);
        Assert.False(TraceBodyParser.Parse("No parent here").HasParentRelation);
    }

    [Fact]
    public void Parse_ExtractsTraceScope_WhenPresent()
    {
        var fields = TraceBodyParser.Parse("Trace Scope: TRC-GOV-001, TRC-GOV-002");

        Assert.Equal("TRC-GOV-001, TRC-GOV-002", fields.TraceScope);
        Assert.Null(fields.TraceIds);
    }

    [Fact]
    public void Parse_TraceScopeIsNull_WhenAbsent()
    {
        var fields = TraceBodyParser.Parse("Trace IDs: TRC-GOV-001");

        Assert.Null(fields.TraceScope);
    }
}
