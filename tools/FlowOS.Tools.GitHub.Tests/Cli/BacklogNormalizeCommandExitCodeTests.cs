using FlowOS.Tools.GitHub.Cli;
using FlowOS.Tools.GitHub.Cli.Commands;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Cli;

/// <summary>
/// Tests for BacklogNormalizeCommand exit-code semantics.
///
/// Exit codes:
///   0 = success: report generated, no drift errors (or --report-only suppresses exit 2)
///   1 = tool/runtime failure
///   2 = drift errors or manual-only relations found (default and --strict modes)
///
/// --report-only: always exit 0 when report generation succeeds. Intended for scheduled
///               governance workflows where failing on drift is incorrect.
/// --strict:      exit 2 when drift errors exist. Explicit form of the default behaviour,
///               intended for blocking validation workflows.
/// (no flag):     same as --strict for backwards compatibility.
/// </summary>
public sealed class BacklogNormalizeCommandExitCodeTests
{
    // --- ComputeExitCode unit tests ---

    [Theory]
    [InlineData(0, 0, false, 0)]  // no drift, default -> 0
    [InlineData(5, 0, false, 2)]  // drift errors, default -> 2
    [InlineData(0, 3, false, 2)]  // manual-only, default -> 2
    [InlineData(5, 3, false, 2)]  // both, default -> 2
    [InlineData(0, 0, true,  0)]  // no drift, report-only -> 0
    [InlineData(5, 0, true,  0)]  // drift errors, report-only -> 0 (suppressed)
    [InlineData(0, 3, true,  0)]  // manual-only, report-only -> 0 (suppressed)
    [InlineData(5, 3, true,  0)]  // both, report-only -> 0 (suppressed)
    public void ComputeExitCode_ReturnsExpected(int driftErrors, int manualOnly, bool reportOnly, int expected)
    {
        var actual = BacklogNormalizeCommand.ComputeExitCode(driftErrors, manualOnly, reportOnly);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ComputeExitCode_Zero_WhenNoDrift_RegardlessOfFlag()
    {
        Assert.Equal(0, BacklogNormalizeCommand.ComputeExitCode(0, 0, reportOnly: false));
        Assert.Equal(0, BacklogNormalizeCommand.ComputeExitCode(0, 0, reportOnly: true));
    }

    [Fact]
    public void ComputeExitCode_Two_WhenDriftErrors_AndNotReportOnly()
    {
        Assert.Equal(2, BacklogNormalizeCommand.ComputeExitCode(1, 0, reportOnly: false));
        Assert.Equal(2, BacklogNormalizeCommand.ComputeExitCode(0, 1, reportOnly: false));
    }

    [Fact]
    public void ComputeExitCode_Zero_WhenDriftErrors_AndReportOnly()
    {
        // --report-only suppresses exit 2 so scheduled audit workflows do not fail on findings
        Assert.Equal(0, BacklogNormalizeCommand.ComputeExitCode(50, 0, reportOnly: true));
        Assert.Equal(0, BacklogNormalizeCommand.ComputeExitCode(0, 10, reportOnly: true));
    }

    // --- Flag parsing tests ---

    [Fact]
    public void ReportOnly_Flag_IsDetected()
    {
        var withFlag = new[] { "backlog", "normalize", "--report-only" };
        var withoutFlag = new[] { "backlog", "normalize" };
        var withStrict = new[] { "backlog", "normalize", "--strict" };

        Assert.True(CommandHelper.HasFlag(withFlag, "--report-only"));
        Assert.False(CommandHelper.HasFlag(withoutFlag, "--report-only"));
        Assert.False(CommandHelper.HasFlag(withStrict, "--report-only"));
    }

    [Fact]
    public void Strict_Flag_IsDetected()
    {
        var withFlag = new[] { "backlog", "normalize", "--strict" };
        var withoutFlag = new[] { "backlog", "normalize" };
        var withReportOnly = new[] { "backlog", "normalize", "--report-only" };

        Assert.True(CommandHelper.HasFlag(withFlag, "--strict"));
        Assert.False(CommandHelper.HasFlag(withoutFlag, "--strict"));
        Assert.False(CommandHelper.HasFlag(withReportOnly, "--strict"));
    }

    [Fact]
    public void Flags_AreCaseInsensitive()
    {
        Assert.True(CommandHelper.HasFlag(new[] { "--REPORT-ONLY" }, "--report-only"));
        Assert.True(CommandHelper.HasFlag(new[] { "--Report-Only" }, "--report-only"));
        Assert.True(CommandHelper.HasFlag(new[] { "--STRICT" }, "--strict"));
    }

    // --- Scheduled workflow command test ---

    [Fact]
    public void GovernanceAuditWorkflow_UsesReportOnlyFlag()
    {
        // Regression guard: verify the scheduled audit workflow passes --report-only
        // so drift findings do not cause the workflow to fail.
        var workflowPath = Path.Combine("..", "..", "..", "..", "..", "..", ".github",
            "workflows", "flowos-governance-audit.yml");
        var absolutePath = Path.GetFullPath(workflowPath);

        if (!File.Exists(absolutePath))
        {
            // Allow test to pass in isolated environments where the workflow file is not present.
            return;
        }

        var content = File.ReadAllText(absolutePath);
        Assert.Contains("backlog normalize --report-only", content);
        Assert.DoesNotContain("backlog normalize --apply", content);
        Assert.DoesNotContain("backlog normalize --confirm", content);
    }
}
