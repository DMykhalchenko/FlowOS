using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Delivery;

public sealed class EvaluateReleaseReadinessOperationTests
{
    private const string TestMilestone = "M4 - SaaS Hardening";

    private static FlowOSGitHubIssueSnapshot Issue(
        int number, string state, string? milestone = null, string? body = null, string title = "Issue")
        => new() { Number = number, Title = title, State = state, Milestone = milestone, Body = body ?? string.Empty };

    private static FlowOSGitHubProjectItemSnapshot ProjectItem(int issueNumber, string? status = null, string? targetMilestone = null)
    {
        var fields = new List<FlowOSGitHubProjectFieldSnapshot>();
        if (status is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Status", Value = status });
        if (targetMilestone is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Target Milestone", Value = targetMilestone });
        return new FlowOSGitHubProjectItemSnapshot { IssueNumber = issueNumber, Fields = fields };
    }

    private readonly EvaluateReleaseReadinessOperation _operation = new();

    [Fact]
    public void Execute_ReturnsFailure_WhenMilestoneIsEmpty()
    {
        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(new FlowOSGitHubStateSnapshot(), ""));
        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Execute_ReturnsReady_WhenNoMilestoneIssuesExist()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(1, "OPEN", milestone: "Other")],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.Ready, result.Value!.Verdict);
    }

    [Fact]
    public void Execute_GateOpenIssues_BlocksWhenOpenIssueNotDone()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(1, "OPEN", milestone: TestMilestone)],
            ProjectItems = [ProjectItem(1, status: "In Progress")],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NotReady, result.Value!.Verdict);
        Assert.Contains(result.Value.BlockingItems, i => i.Category == "OpenIssue" && i.IssueNumber == 1);
    }

    [Fact]
    public void Execute_GateOpenIssues_PassesWhenOpenIssueIsDone()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(1, "OPEN", milestone: TestMilestone)],
            ProjectItems = [ProjectItem(1, status: "Done")],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value!.BlockingItems, i => i.Category == "OpenIssue");
    }

    [Fact]
    public void Execute_GateTrcTbd_BlocksWhenIssueHasTrcTbdTraceId()
    {
        var body = "Trace IDs: TRC-TBD-DELIVERY-AUTOMATION";
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(2, "CLOSED", milestone: TestMilestone, body: body)],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NotReady, result.Value!.Verdict);
        Assert.Contains(result.Value.BlockingItems, i => i.Category == "TrcTbd" && i.IssueNumber == 2);
    }

    [Fact]
    public void Execute_GateTrcTbd_PassesWhenIssueHasRealTraceId()
    {
        var body = "Trace IDs: TRC-DELIVERY-001";
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(2, "CLOSED", milestone: TestMilestone, body: body)],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.DoesNotContain(result.Value!.BlockingItems, i => i.Category == "TrcTbd");
    }

    [Fact]
    public void Execute_WarningNoTraceId_WhenIssueHasNoTraceId()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(3, "CLOSED", milestone: TestMilestone, body: "Some body without trace")],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NeedsReview, result.Value!.Verdict);
        Assert.Contains(result.Value.WarningItems, i => i.Category == "NoTraceId" && i.IssueNumber == 3);
    }

    [Fact]
    public void Execute_WarningDriftErrors_WhenDriftReportHasErrors()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(4, "CLOSED", milestone: TestMilestone, body: "Trace IDs: TRC-GOV-001")],
        };
        var drift = new FlowOSDriftReport
        {
            Findings = [new FlowOSDriftFinding { Severity = FlowOSDriftSeverity.Error, Message = "Missing label", IssueNumber = 4 }],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone, drift));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NeedsReview, result.Value!.Verdict);
        Assert.Contains(result.Value.WarningItems, i => i.Category == "DriftError");
    }

    [Fact]
    public void Execute_WarningOpenPR_WhenOpenPRLinkedToMilestoneIssue()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(5, "CLOSED", milestone: TestMilestone, body: "Trace IDs: TRC-GOV-001")],
            PullRequests = [new FlowOSGitHubPullRequestSnapshot { Number = 99, State = "OPEN", Title = "My PR", LinkedIssueNumbers = [5] }],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NeedsReview, result.Value!.Verdict);
        Assert.Contains(result.Value.WarningItems, i => i.Category == "OpenPR");
    }

    [Fact]
    public void Execute_VerdictIsReady_WhenNoBlockersAndNoWarnings()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(6, "CLOSED", milestone: TestMilestone, body: "Trace IDs: TRC-GOV-001")],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.Ready, result.Value!.Verdict);
    }

    [Fact]
    public void Execute_MatchesIssuesByTargetMilestoneProjectField()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(7, "OPEN")], // no milestone label
            ProjectItems = [ProjectItem(7, status: "In Progress", targetMilestone: TestMilestone)],
        };

        var result = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.True(result.IsSuccess);
        Assert.Equal(ReleaseVerdict.NotReady, result.Value!.Verdict);
        Assert.Contains(result.Value.BlockingItems, i => i.IssueNumber == 7);
    }

    [Fact]
    public void Execute_ProducesDeterministicOutputFromIdenticalSnapshot()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Issue(8, "CLOSED", milestone: TestMilestone, body: "Trace IDs: TRC-GOV-001")],
        };

        var first = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));
        var second = _operation.Execute(new EvaluateReleaseReadinessCommand(snapshot, TestMilestone));

        Assert.Equal(first.Value!.Verdict, second.Value!.Verdict);
        Assert.Equal(first.Value.BlockingItems.Count, second.Value.BlockingItems.Count);
    }
}
