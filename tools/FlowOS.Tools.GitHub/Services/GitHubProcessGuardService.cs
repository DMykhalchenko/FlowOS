using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Services;

internal sealed class GitHubProcessGuardService : IGitHubProcessGuardService
{
    public Task<FlowOSProcessResult> ValidateIssueReadinessAsync(GitHubIssueDetails issue, CancellationToken cancellationToken)
    {
        var violations = new List<FlowOSProcessViolation>();
        var warnings = new List<string>();
        var fixes = new List<string>();

        var labels = issue.LabelNames.ToArray();
        var typeLabel = labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
        var priorityLabel = labels.FirstOrDefault(l => l.StartsWith("priority:", StringComparison.OrdinalIgnoreCase));

        if (typeLabel is null)
        {
            violations.Add(new FlowOSProcessViolation("MissingTypeLabel", "Issue is missing a type:* label.", "labels"));
            fixes.Add("Add a type:* label such as type:Feature or type:Bug.");
        }

        if (priorityLabel is null)
        {
            violations.Add(new FlowOSProcessViolation("MissingPriorityLabel", "Issue is missing a priority:* label.", "labels"));
            fixes.Add("Add a priority:* label such as priority:P1 or priority:P2.");
        }

        if (string.IsNullOrWhiteSpace(issue.Milestone?.Title))
        {
            violations.Add(new FlowOSProcessViolation("MissingMilestone", "Issue does not have a milestone assigned.", "milestone"));
            fixes.Add("Assign a FlowOS milestone or provide explicit no-milestone justification.");
        }

        if (!issue.ProjectItems.Any())
        {
            violations.Add(new FlowOSProcessViolation("MissingProject", "Issue is not assigned to any GitHub project.", "project"));
            fixes.Add("Add the issue to a FlowOS project.");
        }

        var issueType = ParseIssueType(issue.Title, typeLabel);
        if (issueType == FlowOSIssueType.Unknown)
        {
            violations.Add(new FlowOSProcessViolation("UnknownIssueType", "Issue title or type label does not identify Epic/Feature/Task/Bug.", "title"));
            fixes.Add("Prefix the title with [Epic], [Feature], [Task], or [Bug] and use a matching type label.");
        }

        var requiresManualVerification = violations.Any(v => v.Code.Contains("Missing") || v.Code.Contains("Unknown"));
        return Task.FromResult(new FlowOSProcessResult
        {
            IsSuccess = !violations.Any(),
            Violations = violations,
            Warnings = warnings,
            RecommendedFixes = fixes,
            RequiresManualVerification = requiresManualVerification
        });
    }

    public Task<FlowOSProcessResult> ValidatePullRequestReadinessAsync(GitHubPullRequestDetails pullRequest, CancellationToken cancellationToken)
    {
        var violations = new List<FlowOSProcessViolation>();
        var warnings = new List<string>();
        var fixes = new List<string>();

        if (string.IsNullOrWhiteSpace(pullRequest.Title))
        {
            violations.Add(new FlowOSProcessViolation("MissingPRTitle", "Pull request title is empty.", "title"));
        }

        if (pullRequest.Labels.Count == 0)
        {
            warnings.Add("PR has no labels. Use labels to describe status and scope.");
        }

        if (string.IsNullOrWhiteSpace(pullRequest.Milestone?.Title))
        {
            warnings.Add("PR does not have a milestone assigned.");
        }

        if (!pullRequest.ProjectItems.Any())
        {
            warnings.Add("PR is not assigned to any project.");
        }

        return Task.FromResult(new FlowOSProcessResult
        {
            IsSuccess = !violations.Any(),
            Violations = violations,
            Warnings = warnings,
            RecommendedFixes = fixes,
            RequiresManualVerification = violations.Any()
        });
    }

    private static FlowOSIssueType ParseIssueType(string title, string? typeLabel)
    {
        if (typeLabel is not null)
        {
            return typeLabel.Contains("Epic", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
                typeLabel.Contains("Feature", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
                typeLabel.Contains("Task", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
                typeLabel.Contains("Bug", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug : FlowOSIssueType.Unknown;
        }

        return title.StartsWith("[Epic]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Epic :
            title.StartsWith("[Feature]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Feature :
            title.StartsWith("[Task]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Task :
            title.StartsWith("[Bug]", StringComparison.OrdinalIgnoreCase) ? FlowOSIssueType.Bug : FlowOSIssueType.Unknown;
    }
}
