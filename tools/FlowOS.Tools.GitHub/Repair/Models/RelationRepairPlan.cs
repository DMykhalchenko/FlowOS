using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Repair.Models;

public sealed record RelationRepairPlan
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public IReadOnlyList<RelationRepairAction> Actions { get; init; } = Array.Empty<RelationRepairAction>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    public int SafeToApplyCount => Actions.Count(a => a.Classification == RelationRepairClassification.SafeToApply);
    public int ManualOnlyCount => Actions.Count(a => a.Classification == RelationRepairClassification.ManualOnly);
    public int AlreadyPresentCount => Actions.Count(a => a.Classification == RelationRepairClassification.AlreadyPresent);
    public int SkippedCount => Actions.Count(a => a.Classification == RelationRepairClassification.SkippedNotFound);
}

public sealed record RelationRepairAction
{
    public int ParentIssueNumber { get; init; }
    public int ChildIssueNumber { get; init; }
    public RelationRepairClassification Classification { get; init; }
    public string Reason { get; init; } = string.Empty;
    public RelationEvidenceSource EvidenceSource { get; init; }
    public string? ProposedAddition { get; init; }
}

public enum RelationRepairClassification
{
    SafeToApply,
    ManualOnly,
    AlreadyPresent,
    SkippedNotFound,
}
