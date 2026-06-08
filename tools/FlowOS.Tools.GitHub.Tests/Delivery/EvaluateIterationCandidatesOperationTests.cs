using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Delivery;

public sealed class EvaluateIterationCandidatesOperationTests
{
    private static FlowOSGitHubIssueSnapshot OpenIssue(
        int number, string title = "Issue", params string[] labels)
        => new() { Number = number, Title = title, State = "OPEN", Labels = labels };

    private static FlowOSGitHubProjectItemSnapshot ProjectItem(
        int issueNumber, string? size = "M", string? targetMilestone = null, string? readiness = null, string? status = null)
    {
        var fields = new List<FlowOSGitHubProjectFieldSnapshot>();
        if (size is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Size", Value = size });
        if (targetMilestone is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Target Milestone", Value = targetMilestone });
        if (readiness is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Readiness", Value = readiness });
        if (status is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Status", Value = status });
        return new FlowOSGitHubProjectItemSnapshot { IssueNumber = issueNumber, Fields = fields };
    }

    private readonly EvaluateIterationCandidatesOperation _operation = new();

    [Fact]
    public void Execute_ExcludesClosedIssues()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [new() { Number = 1, State = "CLOSED" }],
            ProjectItems = [ProjectItem(1)],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void Execute_ExcludesBlockedByLabel()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "Blocked", "status:blocked", "priority:p1")],
            ProjectItems = [ProjectItem(1)],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void Execute_ExcludesIssuesWithTargetMilestoneSet()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "Planned")],
            ProjectItems = [ProjectItem(1, targetMilestone: "M4 - SaaS Hardening")],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void Execute_ExcludesReadinessBlocked()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "Dep blocked")],
            ProjectItems = [ProjectItem(1, readiness: "Blocked")],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!);
    }

    [Fact]
    public void Execute_IncludesIssuesWithNoStatusLabels()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "No status")],
            ProjectItems = [ProjectItem(1)],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Single(result.Value!);
    }

    [Fact]
    public void Execute_RanksByPriorityAscending()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues =
            [
                OpenIssue(2, "P2 issue", "priority:p2"),
                OpenIssue(1, "P0 issue", "priority:p0"),
                OpenIssue(3, "P1 issue", "priority:p1"),
            ],
            ProjectItems = [ProjectItem(1), ProjectItem(2), ProjectItem(3)],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        var candidates = result.Value!;
        Assert.Equal([1, 3, 2], candidates.Select(c => c.IssueNumber));
    }

    [Fact]
    public void Execute_RanksByReadinessReadyBeforeOthers_WhenSamePriority()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "P1 draft", "priority:p1"), OpenIssue(2, "P1 ready", "priority:p1")],
            ProjectItems =
            [
                ProjectItem(1, readiness: "Draft"),
                ProjectItem(2, readiness: "Ready"),
            ],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        var candidates = result.Value!;
        Assert.Equal(2, candidates[0].IssueNumber); // Ready first
    }

    [Fact]
    public void Execute_DefaultsSizeMissingToThreePoints_AndMarksMissing()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "No size")],
            ProjectItems = [ProjectItem(1, size: null)],
        };

        var result = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.True(result.IsSuccess);
        var candidate = Assert.Single(result.Value!);
        Assert.Equal(3, candidate.SizePoints);
        Assert.True(candidate.SizeMissing);
    }

    [Fact]
    public void Execute_ProducesDeterministicOutputFromIdenticalSnapshot()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [OpenIssue(1, "A", "priority:p1"), OpenIssue(2, "B", "priority:p2")],
            ProjectItems = [ProjectItem(1), ProjectItem(2)],
        };

        var first = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));
        var second = _operation.Execute(new EvaluateIterationCandidatesCommand(snapshot));

        Assert.Equal(
            first.Value!.Select(c => c.IssueNumber),
            second.Value!.Select(c => c.IssueNumber));
    }
}
