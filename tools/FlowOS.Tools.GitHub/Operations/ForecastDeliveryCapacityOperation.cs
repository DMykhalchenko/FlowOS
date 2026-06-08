using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ForecastDeliveryCapacityCommand(
    FlowOSGitHubStateSnapshot Snapshot,
    int FutureIterationCount);

public sealed class ForecastDeliveryCapacityOperation
{
    public Result<CapacityForecast> Execute(ForecastDeliveryCapacityCommand command)
    {
        if (command.FutureIterationCount < 0)
            return Result<CapacityForecast>.Failure("FutureIterationCount must be zero or greater.");

        var snapshot = command.Snapshot;
        var warnings = new List<string>();

        var closedMilestones = snapshot.Milestones
            .Where(m => string.Equals(m.State, "closed", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Group project items by Target Milestone field, restricted to closed milestones
        var throughputByMilestone = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in snapshot.ProjectItems.Where(p => p.IssueNumber > 0))
        {
            var fields = item.Fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase);
            if (!fields.TryGetValue("Target Milestone", out var milestone) || string.IsNullOrWhiteSpace(milestone))
                continue;
            if (!closedMilestones.Contains(milestone))
                continue;

            var sizeValue = fields.TryGetValue("Size", out var sv) ? sv : null;
            if (!SizePoints.TryGet(sizeValue, out var points))
                points = SizePoints.DefaultPoints;

            throughputByMilestone.TryGetValue(milestone, out var existing);
            throughputByMilestone[milestone] = existing + points;
        }

        double averageThroughput;
        int historicalCount = throughputByMilestone.Count;

        if (historicalCount == 0)
        {
            warnings.Add("No closed milestones with assigned project items found in snapshot; forecast defaults to 0 capacity per iteration.");
            averageThroughput = 0;
        }
        else
        {
            averageThroughput = throughputByMilestone.Values.Average();
        }

        var iterations = Enumerable.Range(1, command.FutureIterationCount)
            .Select(i => new IterationForecast(i, averageThroughput))
            .ToArray();

        return Result<CapacityForecast>.Success(new CapacityForecast
        {
            AverageThroughputPerIteration = averageThroughput,
            HistoricalIterationCount = historicalCount,
            Iterations = iterations,
            Warnings = warnings,
        });
    }
}
