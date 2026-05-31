using FlowOS.Tools.GitHub.Drift.Models;

namespace FlowOS.Tools.GitHub.Repair.Models;

public sealed record BacklogNormalizeReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public FlowOSDriftReport? DriftReport { get; init; }
    public FlowOSDriftApplyPlan? DriftApplyPlan { get; init; }
    public RelationRepairPlan? RelationRepairPlan { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();

    public int TotalDriftErrors => DriftReport?.ErrorCount ?? 0;
    public int TotalDriftWarnings => DriftReport?.WarningCount ?? 0;
    public int RelationSafeToApply => RelationRepairPlan?.SafeToApplyCount ?? 0;
    public int RelationManualOnly => RelationRepairPlan?.ManualOnlyCount ?? 0;
}
