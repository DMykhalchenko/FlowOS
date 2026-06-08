using System.Text.RegularExpressions;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Pipeline;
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

        ValidateBodyFields(issue, issueType, labels, violations, fixes);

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

    public Task<FlowOSProcessResult> ValidateBodyFieldsOnlyAsync(GitHubIssueDetails issue, CancellationToken cancellationToken)
    {
        var violations = new List<FlowOSProcessViolation>();
        var fixes = new List<string>();

        var labels = issue.LabelNames.ToArray();
        var typeLabel = labels.FirstOrDefault(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase));
        if (!labels.Any(l => l.StartsWith("type:", StringComparison.OrdinalIgnoreCase)))
        {
            violations.Add(new FlowOSProcessViolation("MissingTypeLabel", "Issue is missing a type:* label.", "labels"));
        }
        if (!labels.Any(l => l.StartsWith("priority:", StringComparison.OrdinalIgnoreCase)))
        {
            violations.Add(new FlowOSProcessViolation("MissingPriorityLabel", "Issue is missing a priority:* label.", "labels"));
        }

        var issueType = ParseIssueType(issue.Title, typeLabel);
        ValidateBodyFields(issue, issueType, labels, violations, fixes);

        return Task.FromResult(new FlowOSProcessResult
        {
            IsSuccess = !violations.Any(),
            Violations = violations,
            Warnings = [],
            RecommendedFixes = fixes,
            RequiresManualVerification = violations.Count > 0
        });
    }

    private static void ValidateBodyFields(GitHubIssueDetails issue, FlowOSIssueType issueType, string[] labels, List<FlowOSProcessViolation> violations, List<string> fixes)
    {
        var body = issue.Body ?? string.Empty;

        switch (issueType)
        {
            case FlowOSIssueType.Epic:
                if (!ContainsField(body, "Trace Scope"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingTraceScope", "Epic is missing 'Trace Scope:' field in body.", "body"));
                    fixes.Add("Add 'Trace Scope: <scope description>' to the issue body.");
                }
                if (!ContainsField(body, "Coverage Goal"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingCoverageGoal", "Epic is missing 'Coverage Goal:' field in body.", "body"));
                    fixes.Add("Add 'Coverage Goal: <goal description>' to the issue body.");
                }
                break;

            case FlowOSIssueType.Feature:
                if (!Regex.IsMatch(body, @"(Parent relation|Parent Epic link)", RegexOptions.IgnoreCase))
                {
                    violations.Add(new FlowOSProcessViolation("MissingParentRelation", "Feature is missing 'Parent relation' or 'Parent Epic link' in body.", "body"));
                    fixes.Add("Add 'Parent relation: #<number>' to the issue body.");
                }
                if (!ContainsField(body, "Trace IDs"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingTraceIds", "Feature is missing 'Trace IDs:' field in body.", "body"));
                    fixes.Add("Add 'Trace IDs: TRC-<id>' to the issue body.");
                }
                if (!ContainsField(body, "Invariants Covered"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingInvariantsCovered", "Feature is missing 'Invariants Covered:' field in body.", "body"));
                    fixes.Add("Add 'Invariants Covered: <invariants or N/A>' to the issue body.");
                }
                if (!ContainsField(body, "Events Affected"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingEventsAffected", "Feature is missing 'Events Affected:' field in body.", "body"));
                    fixes.Add("Add 'Events Affected: <events or None>' to the issue body.");
                }
                break;

            case FlowOSIssueType.Task:
                if (!Regex.IsMatch(body, @"(Parent relation|Parent issue link)", RegexOptions.IgnoreCase))
                {
                    violations.Add(new FlowOSProcessViolation("MissingParentRelation", "Task is missing 'Parent relation' or 'Parent issue link' in body.", "body"));
                    fixes.Add("Add 'Parent relation: #<number>' to the issue body.");
                }
                if (!ContainsField(body, "Trace IDs"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingTraceIds", "Task is missing 'Trace IDs:' field in body.", "body"));
                    fixes.Add("Add 'Trace IDs: TRC-<id>' to the issue body.");
                }
                if (!ContainsField(body, "Command/Query Scope"))
                {
                    violations.Add(new FlowOSProcessViolation("MissingCommandQueryScope", "Task is missing 'Command/Query Scope:' field in body.", "body"));
                    fixes.Add("Add 'Command/Query Scope: <commands>' to the issue body.");
                }
                break;

            case FlowOSIssueType.Bug:
                if (!labels.Any(l => Regex.IsMatch(l, @"^severity:S[1-4]$", RegexOptions.IgnoreCase)))
                {
                    violations.Add(new FlowOSProcessViolation("MissingSeverityLabel", "Bug is missing a severity:S1–S4 label.", "labels"));
                    fixes.Add("Add a severity:S1, S2, S3, or S4 label.");
                }
                if (!Regex.IsMatch(body, @"Regression Test Needed", RegexOptions.IgnoreCase))
                {
                    violations.Add(new FlowOSProcessViolation("MissingRegressionTestNeeded", "Bug is missing 'Regression Test Needed' field in body.", "body"));
                    fixes.Add("Add 'Regression Test Needed: yes/no' to the issue body.");
                }
                break;
        }
    }

    private static readonly string[] RequiredPrBodySections =
        ["Summary", "Related Issues", "Scope / Impact", "Validation", "Traceability"];

    private static readonly Regex PrIssueLinkPattern = new(
        @"(close[sd]?|fix(e[sd])?|resolve[sd]?)\s+#\d+|related:\s*#\d+|github\.com/[^\s]+/issues/\d+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public async Task<ProcessPipelineResult> ValidatePullRequestReadinessAsync(
        GitHubPullRequestDetails pullRequest, CancellationToken cancellationToken)
    {
        var pipeline = new ProcessPipeline();

        if (string.IsNullOrWhiteSpace(pullRequest.Title))
        {
            pipeline.Add(
                code: "MissingPRTitle",
                message: "Pull request title is empty.",
                @class: ProcessFindingClass.ManualOnly,
                field: "title",
                fix: "Set a descriptive PR title.");
        }

        var body = pullRequest.Body ?? string.Empty;

        foreach (var section in RequiredPrBodySections)
        {
            if (!body.Contains($"## {section}", StringComparison.OrdinalIgnoreCase))
            {
                pipeline.Add(
                    code: $"MissingSection_{section.Replace(" ", "", StringComparison.Ordinal).Replace("/", "", StringComparison.Ordinal)}",
                    message: $"PR body is missing required section: `## {section}`.",
                    @class: ProcessFindingClass.ManualOnly,
                    field: "body",
                    fix: $"Add `## {section}` section to the PR body.");
            }
        }

        if (!body.Contains("Trace IDs:", StringComparison.OrdinalIgnoreCase))
        {
            pipeline.Add(
                code: "MissingTraceIds",
                message: "PR body is missing `Trace IDs:` in the Traceability section.",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Trace IDs: TRC-<id>` under ## Traceability.");
        }

        if (!body.Contains("Commands run / reason not run:", StringComparison.OrdinalIgnoreCase))
        {
            pipeline.Add(
                code: "MissingCommandsRunLine",
                message: "PR body is missing `Commands run / reason not run:` in the Validation section.",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Commands run / reason not run:` under ## Validation.");
        }

        if (!PrIssueLinkPattern.IsMatch(body))
        {
            pipeline.Add(
                code: "MissingIssueLink",
                message: "PR body does not contain a linked issue reference (e.g. `Closes #123` or `Related: #123`).",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Closes #N` or `Related: #N` under ## Related Issues.");
        }

        return await pipeline.RunAsync(cancellationToken).ConfigureAwait(false);
    }

    // Matches both inline format ("Field Name: value") and GitHub form heading format ("## Field Name" / "### Field Name").
    private static bool ContainsField(string body, string fieldName) =>
        Regex.IsMatch(body, @$"(^#+\s*{Regex.Escape(fieldName)}\s*$|{Regex.Escape(fieldName)}\s*:)", RegexOptions.IgnoreCase | RegexOptions.Multiline);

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
