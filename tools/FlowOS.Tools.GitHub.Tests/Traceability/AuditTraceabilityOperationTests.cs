using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Tests.Traceability;

public sealed class AuditTraceabilityOperationTests
{
    private readonly AuditTraceabilityOperation _operation = new();

    [Fact]
    public void Execute_ReturnsNoFindings_WhenAllIssuesAreFullyTraced()
    {
        var snapshot = BuildSnapshot(
        [
            Feature(10, "Trace IDs: TRC-GOV-001\nInvariants Covered: INV-001\nEvents Affected: Ev1\nParent relation: #5"),
            Task(11, "Trace IDs: TRC-GOV-002\nCommand/Query Scope: DoThing\nParent relation: #10"),
        ]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.BlockingErrors);
        Assert.Empty(result.Value!.Warnings);
    }

    [Fact]
    public void Execute_BlockingError_WhenFeatureHasNoTraceId()
    {
        var snapshot = BuildSnapshot([Feature(10, "Parent relation: #5")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.True(result.Value!.HasBlockingErrors);
        Assert.Contains(result.Value!.BlockingErrors, f => f.Code == "TRACE-001" && f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_BlockingError_WhenTraceIdIsTrcTbd()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-TBD-GOVERNANCE\nParent relation: #5\nInvariants Covered: INV-001\nEvents Affected: Ev1")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.True(result.Value!.HasBlockingErrors);
        Assert.Contains(result.Value!.BlockingErrors, f => f.Code == "TRACE-002" && f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_BlockingError_WhenFeatureHasNoParentRelation()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-GOV-001\nInvariants Covered: INV-001\nEvents Affected: Ev1")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.True(result.Value!.HasBlockingErrors);
        Assert.Contains(result.Value!.BlockingErrors, f => f.Code == "TRACE-003" && f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenFeatureMissingInvariantsAndEvents()
    {
        var snapshot = BuildSnapshot([Feature(10, "Trace IDs: TRC-GOV-001\nParent relation: #5")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.Contains(result.Value!.Warnings, f => f.Code == "TRACE-004" && f.IssueNumber == 10);
        Assert.Contains(result.Value!.Warnings, f => f.Code == "TRACE-005" && f.IssueNumber == 10);
    }

    [Fact]
    public void Execute_Warning_WhenTaskMissingCommandQueryScope()
    {
        var snapshot = BuildSnapshot([Task(11, "Trace IDs: TRC-GOV-002\nParent relation: #10")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.Contains(result.Value!.Warnings, f => f.Code == "TRACE-006" && f.IssueNumber == 11);
    }

    [Fact]
    public void Execute_ManualVerification_WhenClosedIssueHasNoLinkedPr()
    {
        var snapshot = BuildSnapshot([ClosedTask(11, "Trace IDs: TRC-GOV-002\nCommand/Query Scope: DoThing\nParent relation: #10")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.Contains(result.Value!.ManualVerificationRequired, f => f.Code == "TRACE-007" && f.IssueNumber == 11);
    }

    [Fact]
    public void Execute_NoTrace007_WhenClosedIssueHasLinkedPr()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Issues = [ClosedTask(11, "Trace IDs: TRC-GOV-002\nCommand/Query Scope: DoThing\nParent relation: #10")],
            PullRequests = [new FlowOSGitHubPullRequestSnapshot { Number = 55, LinkedIssueNumbers = [11] }],
        };

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.DoesNotContain(result.Value!.ManualVerificationRequired, f => f.Code == "TRACE-007");
    }

    [Fact]
    public void Execute_SkipsEpics_FromParentAndCqsChecks()
    {
        var snapshot = BuildSnapshot([Epic(1, "Trace Scope: TRC-GOV-001")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.Empty(result.Value!.BlockingErrors);
    }

    [Fact]
    public void Execute_NoTrace001_WhenEpicHasTraceScope()
    {
        var snapshot = BuildSnapshot([Epic(1, "Trace Scope: TRC-GOV-001\nCoverage Goal: full")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.DoesNotContain(result.Value!.BlockingErrors, f => f.Code == "TRACE-001" && f.IssueNumber == 1);
    }

    [Fact]
    public void Execute_Trace001_WhenEpicHasNoTraceScope()
    {
        var snapshot = BuildSnapshot([Epic(1, "Coverage Goal: full")]);

        var result = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json"));

        Assert.Contains(result.Value!.BlockingErrors, f => f.Code == "TRACE-001" && f.IssueNumber == 1);
    }

    [Fact]
    public void Execute_Coverage_CountsCorrectly()
    {
        var snapshot = BuildSnapshot(
        [
            Feature(10, "Trace IDs: TRC-GOV-001\nInvariants Covered: INV-001\nEvents Affected: Ev1\nParent relation: #5"),
            Feature(11, "Trace IDs: TRC-TBD-GOVERNANCE\nParent relation: #5"),
            Task(12, "Parent relation: #10"),
        ]);

        var cov = _operation.Execute(new AuditTraceabilityCommand(snapshot, "snapshot.json")).Value!.Coverage;

        Assert.Equal(3, cov.Total);
        Assert.Equal(1, cov.WithTraceId);
        Assert.Equal(1, cov.WithTrcTbd);
        Assert.Equal(1, cov.MissingTraceId);
    }

    // ── Builders ─────────────────────────────────────────────────────────────

    private static FlowOSGitHubStateSnapshot BuildSnapshot(FlowOSGitHubIssueSnapshot[] issues)
        => new() { Issues = issues };

    private static FlowOSGitHubIssueSnapshot Feature(int number, string body) =>
        new() { Number = number, Title = $"[Feature] Feature {number}", State = "OPEN", Body = body, Labels = ["type:feature"] };

    private static FlowOSGitHubIssueSnapshot Task(int number, string body) =>
        new() { Number = number, Title = $"[Task] Task {number}", State = "OPEN", Body = body, Labels = ["type:task"] };

    private static FlowOSGitHubIssueSnapshot ClosedTask(int number, string body) =>
        new() { Number = number, Title = $"[Task] Task {number}", State = "CLOSED", Body = body, Labels = ["type:task"] };

    private static FlowOSGitHubIssueSnapshot Epic(int number, string body) =>
        new() { Number = number, Title = $"[Epic] Epic {number}", State = "OPEN", Body = body, Labels = ["type:epic"] };
}
