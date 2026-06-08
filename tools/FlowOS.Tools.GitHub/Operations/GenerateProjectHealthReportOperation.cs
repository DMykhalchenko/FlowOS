using System.Text.RegularExpressions;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Health.Models;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record GenerateProjectHealthReportCommand(
    FlowOSGitHubStateSnapshot Snapshot,
    string SnapshotPath);

public sealed class GenerateProjectHealthReportOperation
{
    private static readonly Regex TraceIdPattern =
        new(@"Trace IDs?:\s*(.+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    private static readonly Regex ParentRelationPattern =
        new(@"Parent relation[:\s]+#?\d+", RegexOptions.IgnoreCase | RegexOptions.Multiline);

    public Result<ProjectHealthReport> Execute(GenerateProjectHealthReportCommand command)
    {
        var snapshot = command.Snapshot;

        var openIssues = snapshot.Issues
            .Where(i => i.State.Equals("OPEN", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        var projectAssignedNumbers = snapshot.ProjectItems
            .Select(p => p.IssueNumber)
            .ToHashSet();

        var closedMilestoneTitles = snapshot.Milestones
            .Where(m => m.State.Equals("CLOSED", StringComparison.OrdinalIgnoreCase))
            .Select(m => m.Title)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var relationChildNumbers = snapshot.Relations
            .Select(r => r.ChildIssueNumber)
            .ToHashSet();

        var linkedIssueNumbers = snapshot.PullRequests
            .SelectMany(pr => pr.LinkedIssueNumbers)
            .ToHashSet();

        var missingParent = new List<HealthFinding>();
        var missingTrace = new List<HealthFinding>();
        var missingMilestone = new List<HealthFinding>();
        var missingProject = new List<HealthFinding>();
        var blocked = new List<HealthFinding>();
        var stale = new List<HealthFinding>();
        var inClosedMilestone = new List<HealthFinding>();

        foreach (var issue in openIssues)
        {
            var typeLabel = issue.Labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
            var issueType = ParseIssueType(issue.Title, typeLabel);

            // Missing parent relation (Feature / Task / Bug)
            if (issueType is FlowOSIssueType.Feature or FlowOSIssueType.Task or FlowOSIssueType.Bug)
            {
                var hasRelation = relationChildNumbers.Contains(issue.Number);
                var hasBodyMirror = ParentRelationPattern.IsMatch(issue.Body ?? string.Empty);
                if (!hasRelation && !hasBodyMirror)
                {
                    missingParent.Add(new HealthFinding(issue.Number, issue.Title,
                        HealthSeverity.Critical, "MissingParent",
                        $"#{issue.Number} ({issueType}) has no parent relation."));
                }
            }

            // Missing or unresolved trace ID (Epics use Trace Scope/Coverage Goal — skip)
            var traceMatch = TraceIdPattern.Match(issue.Body ?? string.Empty);
            if (issueType is not FlowOSIssueType.Epic && !traceMatch.Success)
            {
                missingTrace.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Warning, "MissingTraceId",
                    $"#{issue.Number} has no Trace IDs field."));
            }
            else if (issueType is not FlowOSIssueType.Epic
                  && traceMatch.Groups[1].Value.Contains("TRC-TBD", StringComparison.OrdinalIgnoreCase))
            {
                missingTrace.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Warning, "UnresolvedTraceId",
                    $"#{issue.Number} has unresolved TRC-TBD trace ID."));
            }

            // Missing milestone
            if (string.IsNullOrWhiteSpace(issue.Milestone))
            {
                missingMilestone.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Warning, "MissingMilestone",
                    $"#{issue.Number} is not assigned to a milestone."));
            }

            // Missing project assignment
            if (!projectAssignedNumbers.Contains(issue.Number) && !issue.HasProjectAssignment)
            {
                missingProject.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Warning, "MissingProjectAssignment",
                    $"#{issue.Number} is not assigned to any GitHub Project."));
            }

            // Blocked
            if (issue.Labels.Any(l => l.Equals("status:blocked", StringComparison.OrdinalIgnoreCase)))
            {
                blocked.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Critical, "Blocked",
                    $"#{issue.Number} is marked status:blocked."));
            }

            // Stale (needs-info = unresolved process gap, treated as stale)
            if (issue.Labels.Any(l => l.Equals("status:needs-info", StringComparison.OrdinalIgnoreCase)))
            {
                stale.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Warning, "NeedsInfo",
                    $"#{issue.Number} has unresolved status:needs-info (process gap pending resolution)."));
            }

            // Open issue in a closed milestone
            if (!string.IsNullOrWhiteSpace(issue.Milestone)
                && closedMilestoneTitles.Contains(issue.Milestone))
            {
                inClosedMilestone.Add(new HealthFinding(issue.Number, issue.Title,
                    HealthSeverity.Critical, "IssueInClosedMilestone",
                    $"#{issue.Number} is open but assigned to closed milestone '{issue.Milestone}'."));
            }
        }

        // Orphaned PRs (open, no linked issues)
        var orphanedPrs = snapshot.PullRequests
            .Where(pr => pr.State.Equals("OPEN", StringComparison.OrdinalIgnoreCase)
                      && pr.LinkedIssueNumbers.Count == 0)
            .Select(pr => new HealthFinding(pr.Number, pr.Title,
                HealthSeverity.Warning, "OrphanedPR",
                $"PR #{pr.Number} is open with no linked issues."))
            .ToList();

        var criticalCount = missingParent.Count + blocked.Count + inClosedMilestone.Count;
        var warningCount = missingTrace.Count + missingMilestone.Count + missingProject.Count
                         + stale.Count + orphanedPrs.Count;

        var verdict = criticalCount > 0 ? HealthVerdict.Critical
                    : warningCount > 0   ? HealthVerdict.NeedsAttention
                    : HealthVerdict.Healthy;

        var report = new ProjectHealthReport
        {
            GeneratedAt = DateTimeOffset.UtcNow.ToString("O"),
            Snapshot = command.SnapshotPath,
            Summary = new ProjectHealthSummary
            {
                TotalOpenIssues = openIssues.Length,
                TotalOpenPullRequests = snapshot.PullRequests
                    .Count(pr => pr.State.Equals("OPEN", StringComparison.OrdinalIgnoreCase)),
                CriticalCount = criticalCount,
                WarningCount = warningCount,
                Verdict = verdict,
            },
            MissingParentRelations = missingParent,
            MissingTraceability = missingTrace,
            MissingMilestones = missingMilestone,
            MissingProjectAssignments = missingProject,
            BlockedIssues = blocked,
            StaleIssues = stale,
            IssuesInClosedMilestones = inClosedMilestone,
            OrphanedPullRequests = orphanedPrs,
        };

        return Result<ProjectHealthReport>.Success(report);
    }

    private static FlowOSIssueType ParseIssueType(string title, string? typeLabel)
    {
        if (typeLabel is not null)
        {
            return typeLabel.Contains("Epic", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
                typeLabel.Contains("Feature", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
                typeLabel.Contains("Task", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
                typeLabel.Contains("Bug", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug
                : FlowOSIssueType.Unknown;
        }

        return title.StartsWith("[Epic]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
            title.StartsWith("[Feature]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
            title.StartsWith("[Task]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
            title.StartsWith("[Bug]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug
            : FlowOSIssueType.Unknown;
    }
}
