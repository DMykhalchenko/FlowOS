using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Delivery;

public sealed class GenerateIterationPlanOperationTests
{
    private static IterationCandidate Candidate(int number, int points, int rank)
        => new() { IssueNumber = number, SizePoints = points, Rank = rank, Priority = 1 };

    private readonly GenerateIterationPlanOperation _operation = new();

    [Fact]
    public void Execute_ReturnsFailure_WhenCapacityIsNegative()
    {
        var result = _operation.Execute(new GenerateIterationPlanCommand([], -1));

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void Execute_ReturnsEmptyPlan_WhenCapacityIsZero()
    {
        var candidates = new[] { Candidate(1, 3, 1) };
        var result = _operation.Execute(new GenerateIterationPlanCommand(candidates, 0));

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Selected);
        Assert.Single(result.Value.Overflow);
    }

    [Fact]
    public void Execute_SelectsCandidatesThatFitWithinCapacity()
    {
        var candidates = new[] { Candidate(1, 2, 1), Candidate(2, 3, 2), Candidate(3, 5, 3) };
        var result = _operation.Execute(new GenerateIterationPlanCommand(candidates, 5));

        Assert.True(result.IsSuccess);
        var plan = result.Value!;
        Assert.Equal([1, 2], plan.Selected.Select(c => c.IssueNumber));
        Assert.Equal([3], plan.Overflow.Select(c => c.IssueNumber));
        Assert.Equal(5, plan.TotalSelectedPoints);
    }

    [Fact]
    public void Execute_RespectsRankOrder_NotInsertionOrder()
    {
        // Rank 2 candidate comes before rank 1 in the list — should still respect rank
        var candidates = new[] { Candidate(2, 2, 2), Candidate(1, 2, 1) };
        var result = _operation.Execute(new GenerateIterationPlanCommand(candidates, 3));

        Assert.True(result.IsSuccess);
        var selected = result.Value!.Selected;
        Assert.Equal(1, selected[0].IssueNumber); // rank 1 first
    }

    [Fact]
    public void Execute_IncludesAllCandidates_WhenCapacityCoversAll()
    {
        var candidates = new[] { Candidate(1, 1, 1), Candidate(2, 2, 2), Candidate(3, 3, 3) };
        var result = _operation.Execute(new GenerateIterationPlanCommand(candidates, 100));

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value!.Selected.Count);
        Assert.Empty(result.Value.Overflow);
    }

    [Fact]
    public void Execute_ProducesDeterministicOutputFromIdenticalInput()
    {
        var candidates = new[] { Candidate(1, 3, 1), Candidate(2, 5, 2) };

        var first = _operation.Execute(new GenerateIterationPlanCommand(candidates, 8));
        var second = _operation.Execute(new GenerateIterationPlanCommand(candidates, 8));

        Assert.Equal(
            first.Value!.Selected.Select(c => c.IssueNumber),
            second.Value!.Selected.Select(c => c.IssueNumber));
    }
}
