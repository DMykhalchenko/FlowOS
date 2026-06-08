using FlowOS.Tools.GitHub.Health.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Tests.Health;

public sealed class GenerateProjectHealthReportOperationTests
{
    private readonly GenerateProjectHealthReportOperation _operation = new();

    [Fact]
    public void Execute_ReturnsHealthy_WhenSnapshotIsClean()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [FullyTracedFeature(10)],
            Milestones = [new() { Title = "M1", State = "OPEN" }],
            ProjectItems = [new() { IssueNumber = 10, ProjectTitle = "FlowOS Roadmap" }],
            Relations = [new() { ParentIssueNumber = 5, ChildIssueNumber = 10 }],
        };

        var result = _operation.Execute(new GenerateProjectHealthReportCommand(snapshot, "snap.json"));

        Assert.True(result.IsSuccess);
        Assert.Equal(HealthVerdict.Healthy, result.Value!.Summary.Verdict);
        Assert.False(result.Value!.HasCritical);
    }

    [Fact]
    public void Execute_Critical_WhenFeatureHasNoParentRelation()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-GOV-001", "M1")]);

        var report = Execute(snapshot);

        Assert.Contains(report.MissingParentRelations, f => f.IssueNumber == 10);
        Assert.Equal(HealthVerdict.Critical, report.Summary.Verdict);
    }

    [Fact]
    public void Execute_NoCritical_WhenFeatureHasBodyMirrorRelation()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-GOV-001\nParent relation: #5", "M1")]);

        var report = Execute(snapshot);

        Assert.DoesNotContain(report.MissingParentRelations, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Critical_WhenIssueIsInClosedMilestone()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [Feature(10, "Trace IDs: TRC-GOV-001\nParent relation: #5", "M0")],
            Milestones = [new() { Title = "M0", State = "CLOSED" }],
        };

        var report = Execute(snapshot);

        Assert.Contains(report.IssuesInClosedMilestones, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Critical_WhenIssueIsBlocked()
    {
        var snapshot = BuildSnapshot([BlockedFeature(10)]);

        var report = Execute(snapshot);

        Assert.Contains(report.BlockedIssues, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenIssueHasNoMilestone()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-001\nParent relation: #5", null)]);

        var report = Execute(snapshot);

        Assert.Contains(report.MissingMilestones, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenIssueHasNoProjectAssignment()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-001\nParent relation: #5", "M1")]);

        var report = Execute(snapshot);

        Assert.Contains(report.MissingProjectAssignments, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenIssueHasMissingTraceId()
    {
        var snapshot = BuildSnapshot([Feature(10, "Parent relation: #5", "M1")]);

        var report = Execute(snapshot);

        Assert.Contains(report.MissingTraceability, f => f.IssueNumber == 10 && f.Category == "MissingTraceId");
    }

    [Fact]
    public void Execute_Warning_WhenIssueHasTrcTbdTraceId()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-TBD-GOV\nParent relation: #5", "M1")]);

        var report = Execute(snapshot);

        Assert.Contains(report.MissingTraceability, f => f.IssueNumber == 10 && f.Category == "UnresolvedTraceId");
    }

    [Fact]
    public void Execute_Warning_WhenNeedsInfoLabel()
    {
        var snapshot = BuildSnapshot([StaleIssue(10)]);

        var report = Execute(snapshot);

        Assert.Contains(report.StaleIssues, f => f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenOpenPrHasNoLinkedIssues()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            PullRequests = [new() { Number = 55, Title = "PR 55", State = "OPEN", LinkedIssueNumbers = [] }],
        };

        var report = Execute(snapshot);

        Assert.Contains(report.OrphanedPullRequests, f => f.IssueNumber == 55);
    }

    [Fact]
    public void Execute_NoOrphan_WhenClosedPrHasNoLinkedIssues()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            PullRequests = [new() { Number = 55, Title = "PR 55", State = "CLOSED", LinkedIssueNumbers = [] }],
        };

        var report = Execute(snapshot);

        Assert.Empty(report.OrphanedPullRequests);
    }

    [Fact]
    public void Execute_SummaryCounts_AreCorrect()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues =
            [
                Feature(10, "Trace IDs: TRC-001", "M1"),   // no parent relation → critical
                BlockedFeature(11),                          // blocked → critical
            ],
            PullRequests = [new() { Number = 55, Title = "PR", State = "OPEN", LinkedIssueNumbers = [] }],
        };

        var report = Execute(snapshot);

        Assert.Equal(2, report.Summary.CriticalCount); // missing parent for #10 + blocked #11
        Assert.True(report.Summary.WarningCount > 0);
    }

    // ── Builders ─────────────────────────────────────────────────────────────

    private ProjectHealthReport Execute(FlowOSGitHubStateSnapshot snapshot)
        => _operation.Execute(new GenerateProjectHealthReportCommand(snapshot, "snap.json")).Value!;

    private static FlowOSGitHubStateSnapshot BuildSnapshot(FlowOSGitHubIssueSnapshot[] issues)
        => new() { Issues = issues };

    private static FlowOSGitHubIssueSnapshot Feature(int number, string body, string? milestone) =>
        new() { Number = number, Title = $"[Feature] F{number}", State = "OPEN", Body = body, Labels = ["type:feature"], Milestone = milestone };

    private static FlowOSGitHubIssueSnapshot FullyTracedFeature(int number) =>
        new()
        {
            Number = number, Title = $"[Feature] F{number}", State = "OPEN",
            Body = "Trace IDs: TRC-001\nParent relation: #5",
            Labels = ["type:feature"],
            Milestone = "M1",
            HasProjectAssignment = true,
        };

    private static FlowOSGitHubIssueSnapshot BlockedFeature(int number) =>
        new() { Number = number, Title = $"[Feature] F{number}", State = "OPEN", Body = "Trace IDs: TRC-001\nParent relation: #5", Labels = ["type:feature", "status:blocked"], Milestone = "M1" };

    private static FlowOSGitHubIssueSnapshot StaleIssue(int number) =>
        new() { Number = number, Title = $"[Task] T{number}", State = "OPEN", Body = "Trace IDs: TRC-001\nParent relation: #5", Labels = ["type:task", "status:needs-info"], Milestone = "M1" };
}
