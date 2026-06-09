using FlowOS.Tools.GitHub.Cli.Report;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

public class SpectreReportRendererTests
{
    [Theory]
    [InlineData(ReportSeverity.Critical, "red")]
    [InlineData(ReportSeverity.Warning, "yellow")]
    [InlineData(ReportSeverity.Ok, "green")]
    [InlineData(ReportSeverity.Info, "grey")]
    public void Color_MapsSeverityToMarkupColour(ReportSeverity severity, string expected)
        => Assert.Equal(expected, SpectreReportRenderer.Color(severity));
}
