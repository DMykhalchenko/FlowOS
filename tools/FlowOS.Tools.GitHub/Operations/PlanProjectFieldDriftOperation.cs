using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.ProjectFields.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record PlanProjectFieldDriftCommand(ProjectFieldDriftReport DriftReport);

public sealed class PlanProjectFieldDriftOperation
{
    // Fields approved for automatic apply in Phase 2A (label-derived, deterministic).
    internal static readonly HashSet<string> Phase2AAllowList = new(StringComparer.OrdinalIgnoreCase)
    {
        "Work Type", "Priority", "Domain", "Size",
    };

    private static readonly Dictionary<string, string> DeferralReasons = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Target Milestone"] = "Target Milestone strategy is pending (Text mirror vs SingleSelect). Deferred from Phase 2A.",
        ["Trace IDs"]        = "Trace IDs field is deferred from Phase 2A. Resolve placeholder values and await explicit approval.",
        ["Readiness"]        = "Readiness field is deferred from Phase 2A. Inference rule not yet defined.",
        ["Risk"]             = "Risk field is deferred from Phase 2A. Inference rule not yet defined.",
        ["Owner Role"]       = "Owner Role field is deferred from Phase 2A. Requires human assignment confirmation.",
        ["Team"]             = "Team field is deferred from Phase 2A. Inference rule not yet defined.",
        ["Iteration"]        = "Iteration field is deferred from Phase 2A. Sprint assignment must not be automated.",
        ["Quarter"]          = "Quarter field is deferred from Phase 2A. Derives from roadmap decisions, not labels.",
    };

    public Task<Result<ProjectFieldDriftPlan>> ExecuteAsync(
        PlanProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        var actions = command.DriftReport.Findings
            .Select(Classify)
            .OrderBy(a => a.IssueNumber)
            .ThenBy(a => a.FieldName)
            .ToArray();

        var plan = new ProjectFieldDriftPlan
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.DriftReport.Owner,
            Repository = command.DriftReport.Repository,
            ProjectTitle = command.DriftReport.ProjectTitle,
            ProjectNodeId = command.DriftReport.ProjectNodeId,
            Actions = actions,
        };

        return Task.FromResult(Result<ProjectFieldDriftPlan>.Success(plan));
    }

    private static ProjectFieldDriftAction Classify(ProjectFieldDriftFinding finding)
    {
        var (classification, reason) = ClassifyCore(finding);

        return new ProjectFieldDriftAction
        {
            IssueNumber = finding.IssueNumber,
            ProjectItemId = finding.ProjectItemId,
            FieldName = finding.FieldName,
            FindingType = finding.FindingType,
            Classification = classification,
            ExpectedValue = finding.ExpectedValue,
            ActualValue = finding.ActualValue,
            Description = finding.Message,
            ClassificationReason = reason,
        };
    }

    private static (ProjectFieldActionClassification, string) ClassifyCore(ProjectFieldDriftFinding finding)
    {
        // Unsupported field type is always ManualOnly.
        if (finding.FindingType == ProjectFieldFindingType.Unsupported)
            return (ProjectFieldActionClassification.ManualOnly,
                    "Field type is not supported in Phase 1. Set manually in GitHub UI.");

        // Mismatch on a Phase 2A field requires confirmation before overwriting.
        if (finding.FindingType == ProjectFieldFindingType.Mismatch && Phase2AAllowList.Contains(finding.FieldName))
            return (ProjectFieldActionClassification.RequiresConfirmation,
                    "Field has an existing value that differs from the inferred value — human review required before overwriting.");

        // Phase 2A approved fields with a missing value are safe to apply.
        if (finding.FindingType == ProjectFieldFindingType.Missing && Phase2AAllowList.Contains(finding.FieldName))
            return (ProjectFieldActionClassification.SafeToApply,
                    "Field is empty and expected value can be inferred from a label. Approved for Phase 2A apply.");

        // Trace IDs: placeholder suppression.
        if (string.Equals(finding.FieldName, "Trace IDs", StringComparison.OrdinalIgnoreCase))
            return ClassifyTraceIds(finding.ExpectedValue);

        // Known deferred fields.
        if (DeferralReasons.TryGetValue(finding.FieldName, out var deferralReason))
            return (ProjectFieldActionClassification.ManualOnly, deferralReason);

        // Any other field not in the allowlist is deferred.
        return (ProjectFieldActionClassification.ManualOnly,
                $"Field '{finding.FieldName}' is not in the Phase 2A approved list. Set manually or await explicit approval.");
    }

    private static (ProjectFieldActionClassification, string) ClassifyTraceIds(string? expectedValue)
    {
        if (string.IsNullOrWhiteSpace(expectedValue))
            return (ProjectFieldActionClassification.ManualOnly,
                    "Trace IDs value is empty. Set manually.");

        var tokens = expectedValue
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var placeholderCount = tokens.Count(t => t.StartsWith("TRC-TBD-", StringComparison.OrdinalIgnoreCase));

        if (placeholderCount == tokens.Length)
            return (ProjectFieldActionClassification.ManualOnly,
                    "Trace IDs contain only TRC-TBD-* placeholder values. Resolve to real TRC-NNN identifiers before apply.");

        if (placeholderCount > 0)
            return (ProjectFieldActionClassification.RequiresConfirmation,
                    "Trace IDs contain a mix of real TRC-NNN and TRC-TBD-* placeholder values. Strip placeholders and confirm before apply.");

        // Real TRC-NNN only — still deferred from Phase 2A, awaiting field approval.
        return (ProjectFieldActionClassification.ManualOnly,
                "Trace IDs field is deferred from Phase 2A. Real TRC-NNN values present; await explicit field approval before apply.");
    }
}
