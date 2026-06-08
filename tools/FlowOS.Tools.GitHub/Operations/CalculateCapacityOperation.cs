using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record CalculateCapacityCommand(FlowOSGitHubStateSnapshot Snapshot);

public sealed class CalculateCapacityOperation
{
    public Result<CapacityReport> Execute(CalculateCapacityCommand command)
    {
        var snapshot = command.Snapshot;
        var warnings = new List<CapacityWarning>();

        // Build lookup: issue number → project item fields
        var projectFieldsByIssue = snapshot.ProjectItems
            .Where(p => p.IssueNumber > 0)
            .ToDictionary(
                p => p.IssueNumber,
                p => p.Fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase));

        int totalPoints = 0;
        int count = 0;

        foreach (var issue in snapshot.Issues)
        {
            if (!string.Equals(issue.State, "OPEN", StringComparison.OrdinalIgnoreCase))
                continue;

            projectFieldsByIssue.TryGetValue(issue.Number, out var fields);

            // Skip issues already assigned to an iteration (Target Milestone set)
            var targetMilestone = fields is not null && fields.TryGetValue("Target Milestone", out var tm) ? tm : null;
            if (!string.IsNullOrWhiteSpace(targetMilestone))
                continue;

            var sizeValue = fields is not null && fields.TryGetValue("Size", out var sv) ? sv : null;

            int points;
            if (!SizePoints.TryGet(sizeValue, out points))
            {
                points = SizePoints.DefaultPoints;
                warnings.Add(new CapacityWarning(issue.Number, $"Missing size label; defaulting to {SizePoints.DefaultPoints} points (M)."));
            }

            totalPoints += points;
            count++;
        }

        return Result<CapacityReport>.Success(new CapacityReport
        {
            TotalSizePoints = totalPoints,
            IssueCount = count,
            Warnings = warnings,
        });
    }
}
