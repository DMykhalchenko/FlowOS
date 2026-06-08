using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.StateExport.Models;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Delivery;

public sealed class ForecastDeliveryCapacityOperationTests
{
    private static FlowOSGitHubProjectItemSnapshot ProjectItem(int issueNumber, string? size, string? targetMilestone)
    {
        var fields = new List<FlowOSGitHubProjectFieldSnapshot>();
        if (size is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Size", Value = size });
        if (targetMilestone is not null)
            fields.Add(new FlowOSGitHubProjectFieldSnapshot { Name = "Target Milestone", Value = targetMilestone });
        return new FlowOSGitHubProjectItemSnapshot { IssueNumber = issueNumber, Fields = fields };
    }

    private static FlowOSGitHubMilestoneSnapshot Milestone(string title, string state)
        => new() { Title = title, State = state };

    private readonly ForecastDeliveryCapacityOperation _operation = new();

    [Fact]
    public void Execute_ReturnsFailure_WhenFutureIterationCountIsNegative()
    {
        var snapshot = new FlowOSGitHubStateSnapshot();
        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, -1));

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Execute_ReturnsEmptyForecast_WhenZeroIterationsRequested()
    {
        var snapshot = new FlowOSGitHubStateSnapshot();
        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 0));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Iterations);
    }

    [Fact]
    public void Execute_WarnsAndDefaultsToZero_WhenNoClosedMilestones()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M4", "open")],
            ProjectItems = [ProjectItem(1, "M", "M4")],
        };

        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 2));

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.AverageThroughputPerIteration);
        Assert.Equal(0, result.Value.HistoricalIterationCount);
        Assert.NotEmpty(result.Value.Warnings);
        Assert.All(result.Value.Iterations, i => Assert.Equal(0, i.ForecastedCapacity));
    }

    [Fact]
    public void Execute_CalculatesAverageThroughputFromSingleClosedMilestone()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M1", "closed")],
            ProjectItems =
            [
                ProjectItem(1, "M", "M1"),  // 3
                ProjectItem(2, "L", "M1"),  // 5
            ],
        };

        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 3));

        Assert.True(result.IsSuccess);
        Assert.Equal(8.0, result.Value!.AverageThroughputPerIteration);
        Assert.Equal(1, result.Value.HistoricalIterationCount);
        Assert.Equal(3, result.Value.Iterations.Count);
        Assert.All(result.Value.Iterations, i => Assert.Equal(8.0, i.ForecastedCapacity));
    }

    [Fact]
    public void Execute_AveragesAcrossMultipleClosedMilestones()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M1", "closed"), Milestone("M2", "closed")],
            ProjectItems =
            [
                ProjectItem(1, "M", "M1"),  // 3
                ProjectItem(2, "L", "M2"),  // 5
            ],
        };

        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 1));

        Assert.True(result.IsSuccess);
        Assert.Equal(4.0, result.Value!.AverageThroughputPerIteration); // (3+5)/2
        Assert.Equal(2, result.Value.HistoricalIterationCount);
    }

    [Fact]
    public void Execute_IgnoresOpenMilestonesForHistoricalThroughput()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M1", "closed"), Milestone("M2", "open")],
            ProjectItems =
            [
                ProjectItem(1, "M", "M1"),  // 3 — counts
                ProjectItem(2, "XL", "M2"), // 8 — excluded (open milestone)
            ],
        };

        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 1));

        Assert.True(result.IsSuccess);
        Assert.Equal(3.0, result.Value!.AverageThroughputPerIteration);
        Assert.Equal(1, result.Value.HistoricalIterationCount);
    }

    [Fact]
    public void Execute_DefaultsMissingSizeToThreePoints_InHistoricalCalculation()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M1", "closed")],
            ProjectItems = [ProjectItem(1, size: null, "M1")],
        };

        var result = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 1));

        Assert.True(result.IsSuccess);
        Assert.Equal(3.0, result.Value!.AverageThroughputPerIteration);
    }

    [Fact]
    public void Execute_ProducesDeterministicOutputFromIdenticalSnapshot()
    {
        var snapshot = new FlowOSGitHubStateSnapshot
        {
            Milestones = [Milestone("M1", "closed")],
            ProjectItems = [ProjectItem(1, "L", "M1")],
        };

        var first = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 2));
        var second = _operation.Execute(new ForecastDeliveryCapacityCommand(snapshot, 2));

        Assert.Equal(first.Value!.AverageThroughputPerIteration, second.Value!.AverageThroughputPerIteration);
        Assert.Equal(first.Value.HistoricalIterationCount, second.Value.HistoricalIterationCount);
    }
}
