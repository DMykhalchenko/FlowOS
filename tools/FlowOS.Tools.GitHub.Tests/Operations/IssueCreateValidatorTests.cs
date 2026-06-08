using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Operations;

public sealed class IssueCreateValidatorTests
{
    private static readonly string[] CompleteLabels = { "type:chore", "priority:P2", "domain:documentation" };

    [Fact]
    public void Validate_ReturnsNoErrors_WhenAllRequiredPresent()
    {
        var errors = IssueCreateValidator.Validate("A title", CompleteLabels, "M5 - Practitioner Platform");
        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_RequiresDomainLabel_SoOwnerRoleInferenceWorks()
    {
        var errors = IssueCreateValidator.Validate("A title", new[] { "type:chore", "priority:P2" }, "M5");
        Assert.Contains(errors, e => e.Contains("domain:", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RequiresTypeLabel()
    {
        var errors = IssueCreateValidator.Validate("A title", new[] { "priority:P2", "domain:documentation" }, "M5");
        Assert.Contains(errors, e => e.Contains("type:", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RequiresPriorityLabel()
    {
        var errors = IssueCreateValidator.Validate("A title", new[] { "type:chore", "domain:documentation" }, "M5");
        Assert.Contains(errors, e => e.Contains("priority:P", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RequiresMilestone()
    {
        var errors = IssueCreateValidator.Validate("A title", CompleteLabels, milestone: null);
        Assert.Contains(errors, e => e.Contains("milestone", System.StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_RequiresTitle()
    {
        var errors = IssueCreateValidator.Validate("   ", CompleteLabels, "M5");
        Assert.Contains(errors, e => e.Contains("Title", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_RequiresSeverity_ForBugs()
    {
        var errors = IssueCreateValidator.Validate("A bug", new[] { "type:bug", "priority:P2", "domain:booking" }, "M5");
        Assert.Contains(errors, e => e.Contains("severity:S", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_PassesBug_WhenSeverityPresent()
    {
        var errors = IssueCreateValidator.Validate("A bug", new[] { "type:bug", "priority:P2", "domain:booking", "severity:S2" }, "M5");
        Assert.Empty(errors);
    }
}
