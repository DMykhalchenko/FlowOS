using FlowOS.Tools.GitHub.Ci;

namespace FlowOS.Tools.GitHub.Tests.Ci;

public sealed class CiFailedTestParsingTests
{
    private const string Output = """
          Failed FlowOS.Tests.Unit.Booking.Application.BookingHandlerTests.MarkPresent_IsIdempotent [5 ms]
          Error Message:
           Assert.True() Failure
           Expected: True
          Stack Trace:
             at FlowOS...
          Failed FlowOS.Tests.Component.ClientListPageTests.Renders_Search [2 ms]
          Error Message:
           Expected markup to contain 'flow-button-secondary'
        Passed!  - Failed: 2, Passed: 5, Skipped: 0, Total: 7
        """;

    [Fact]
    public void ParseFailedTests_ExtractsNamesAndFirstErrorLine()
    {
        var failed = CiTestOperation.ParseFailedTests(Output);

        Assert.Equal(2, failed.Count);
        Assert.Equal("FlowOS.Tests.Unit.Booking.Application.BookingHandlerTests.MarkPresent_IsIdempotent", failed[0].Name);
        Assert.Equal("Assert.True() Failure", failed[0].Reason);
        Assert.Equal("Expected markup to contain 'flow-button-secondary'", failed[1].Reason);
    }

    [Fact]
    public void ParseFailedTests_IgnoresSummaryLine_AndDedups()
    {
        var withDup = Output + "\n  Failed FlowOS.Tests.Component.ClientListPageTests.Renders_Search [2 ms]";
        var failed = CiTestOperation.ParseFailedTests(withDup);

        Assert.Equal(2, failed.Count);
        Assert.DoesNotContain(failed, f => f.Name.StartsWith("!", StringComparison.Ordinal));
    }

    [Fact]
    public void ParseFailedTests_Empty_WhenAllPassed()
        => Assert.Empty(CiTestOperation.ParseFailedTests("Passed!  - Failed: 0, Passed: 5, Skipped: 0, Total: 5"));
}
