using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Delivery;

public sealed class CalculateCapacityOperationTests
{
    private static FlowOSGitHubStateSnapshot SnapshotWith(
        IReadOnlyList<FlowOSGitHubIssueSnapshot> issues,
        IReadOnlyList<FlowOSGitHubProjectItemSnapshot>? projectItems = null)
        => new()
        {
            Issues = issues,
            ProjectItems = projectItems ?? Array.Empty<FlowOSGitHubProjectItemSnapshot>(),
        };

    private static FlowOSGitHubProjectItemSnapshot ProjectItem(int issueNumber, string? size = null, string? targetMilestone = null)
    {
        var fields = new List<FlowOSGitHubProjectFieldSnapshot>();
        if (size is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Size", Value = size });
        if (targetMilestone is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Target Milestone", Value = targetMilestone });
        return new FlowOSGitHubProjectItemSnapshot { IssueNumber = issueNumber, Fields = fields };
    }

    private static FlowOSGitHubIssueSnapshot OpenIssue(int number)
        => new() { Number = number, State = "OPEN" };

    private readonly CalculateCapacityOperation _operation = new();

    [Theory]
    [InlineData("XS", 1)]
    [InlineData("S", 2)]
    [InlineData("M", 3)]
    [InlineData("L", 5)]
    [InlineData("XL", 8)]
    public void Execute_MapsSizeLabelsToCorrectPoints(string size, int expectedPoints)
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1)],
            [ProjectItem(1, size)]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(expectedPoints, result.Value!.TotalSizePoints);
    }

    [Fact]
    public void Execute_MissingSizeDefaultsToThreePoints_AndEmitsWarning()
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1)],
            [ProjectItem(1, size: null)]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.TotalSizePoints);
        var warning = Assert.Single(result.Value.Warnings);
        Assert.Equal(1, warning.IssueNumber);
    }

    [Fact]
    public void Execute_ExcludesIssuesWithTargetMilestoneSet()
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1), OpenIssue(2)],
            [
                ProjectItem(1, size: "M", targetMilestone: "M4 - SaaS Hardening"),
                ProjectItem(2, size: "S"),
            ]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.TotalSizePoints); // only issue #2 (S=2)
        Assert.Equal(1, result.Value.IssueCount);
    }

    [Fact]
    public void Execute_SumsPointsAcrossMultipleUnplannedIssues()
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1), OpenIssue(2), OpenIssue(3)],
            [
                ProjectItem(1, size: "XS"),  // 1
                ProjectItem(2, size: "L"),   // 5
                ProjectItem(3, size: "M"),   // 3
            ]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(9, result.Value!.TotalSizePoints);
        Assert.Equal(3, result.Value.IssueCount);
    }

    [Fact]
    public void Execute_IgnoresClosedIssues()
    {
        var closed = new FlowOSGitHubIssueSnapshot { Number = 1, State = "CLOSED" };
        var snapshot = SnapshotWith([closed], [ProjectItem(1, size: "XL")]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.TotalSizePoints);
        Assert.Equal(0, result.Value.IssueCount);
    }

    [Fact]
    public void Execute_IssueSizeIsCaseInsensitive()
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1)],
            [ProjectItem(1, size: "xs")]);

        var result = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.TotalSizePoints);
    }

    [Fact]
    public void Execute_ProducesDeterministicOutputFromIdenticalSnapshot()
    {
        var snapshot = SnapshotWith(
            [OpenIssue(1), OpenIssue(2)],
            [ProjectItem(1, size: "M"), ProjectItem(2, size: "L")]);

        var first = _operation.Execute(new CalculateCapacityCommand(snapshot));
        var second = _operation.Execute(new CalculateCapacityCommand(snapshot));

        Assert.Equal(first.Value!.TotalSizePoints, second.Value!.TotalSizePoints);
        Assert.Equal(first.Value.IssueCount, second.Value.IssueCount);
    }
}
