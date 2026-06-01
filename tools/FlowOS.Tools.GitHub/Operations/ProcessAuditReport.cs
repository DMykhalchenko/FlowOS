using FlowOS.Tools.GitHub.ProjectFields.Models;
using FlowOS.Tools.GitHub.Repair.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ProcessAuditReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public BacklogNormalizeReport? BacklogReport { get; init; }
    public ProjectFieldDriftReport? FieldDriftReport { get; init; }
    public ProjectFieldDriftPlan? FieldPlan { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    public int BacklogDriftErrors => BacklogReport?.TotalDriftErrors ?? 0;
    public int BacklogRelationIssues => BacklogReport?.RelationManualOnly ?? 0;
    public int FieldMissingCount => FieldDriftReport?.MissingCount ?? 0;
    public int FieldMismatchCount => FieldDriftReport?.MismatchCount ?? 0;
    public int FieldSafeToApply => FieldPlan?.SafeToApplyCount ?? 0;
    public int FieldManualOnly => FieldPlan?.ManualOnlyCount ?? 0;
    public bool HasFindings => BacklogDriftErrors > 0 || FieldMissingCount > 0 || FieldMismatchCount > 0;
}
