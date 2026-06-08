using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record EvaluateIterationCandidatesCommand(FlowOSGitHubStateSnapshot Snapshot);

public sealed class EvaluateIterationCandidatesOperation
{
    private static readonly IReadOnlyDictionary<string, int> PriorityOrder =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["priority:p0"] = 0,
            ["priority:p1"] = 1,
            ["priority:p2"] = 2,
            ["priority:p3"] = 3,
        };

    public Result<IReadOnlyList<IterationCandidate>> Execute(EvaluateIterationCandidatesCommand command)
    {
        var snapshot = command.Snapshot;

        var projectFieldsByIssue = snapshot.ProjectItems
            .Where(p => p.IssueNumber > 0)
            .ToDictionary(
                p => p.IssueNumber,
                p => p.Fields.ToDictionary(f => f.Name, f => f.Value, StringComparer.OrdinalIgnoreCase));

        var candidates = new List<IterationCandidate>();

        foreach (var issue in snapshot.Issues)
        {
            if (!string.Equals(issue.State, "OPEN", StringComparison.OrdinalIgnoreCase))
                continue;

            // Exclude dependency-blocked issues
            if (issue.Labels.Any(l => string.Equals(l, "status:blocked", StringComparison.OrdinalIgnoreCase)))
                continue;

            projectFieldsByIssue.TryGetValue(issue.Number, out var fields);

            // Exclude issues already assigned to an iteration
            var targetMilestone = fields is not null && fields.TryGetValue("Target Milestone", out var tm) ? tm : null;
            if (!string.IsNullOrWhiteSpace(targetMilestone))
                continue;

            // Exclude issues with Readiness = Blocked
            var readiness = fields is not null && fields.TryGetValue("Readiness", out var r) ? r : null;
            if (string.Equals(readiness, "Blocked", StringComparison.OrdinalIgnoreCase))
                continue;

            // Only ready candidates: Readiness = Ready, or status:ready label, or no status label at all
            var statusLabels = issue.Labels
                .Where(l => l.StartsWith("status:", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            var isReady = string.Equals(readiness, "Ready", StringComparison.OrdinalIgnoreCase)
                || statusLabels.Any(l => string.Equals(l, "status:ready", StringComparison.OrdinalIgnoreCase))
                || statusLabels.Length == 0;

            if (!isReady)
                continue;

            var priority = issue.Labels
                .Select(l => PriorityOrder.TryGetValue(l, out var p) ? p : (int?)null)
                .Where(p => p is not null)
                .Select(p => p!.Value)
                .DefaultIfEmpty(99)
                .Min();

            var sizeValue = fields is not null && fields.TryGetValue("Size", out var sv) ? sv : null;
            var sizeMissing = !SizePoints.TryGet(sizeValue, out var sizePoints);
            if (sizeMissing)
                sizePoints = SizePoints.DefaultPoints;

            candidates.Add(new IterationCandidate
            {
                IssueNumber = issue.Number,
                Title = issue.Title,
                Priority = priority,
                Readiness = readiness,
                SizePoints = sizePoints,
                SizeMissing = sizeMissing,
            });
        }

        // Rank: priority asc, then readiness (Ready first), then size asc (smaller fits more iterations)
        var ranked = candidates
            .OrderBy(c => c.Priority)
            .ThenBy(c => string.Equals(c.Readiness, "Ready", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(c => c.SizePoints)
            .Select((c, i) => c with { Rank = i + 1 })
            .ToArray();

        return Result<IReadOnlyList<IterationCandidate>>.Success(ranked);
    }
}
