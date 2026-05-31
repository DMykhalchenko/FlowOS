namespace FlowOS.Tools.GitHub.Drift.Models;

public sealed record FlowOSDriftApplyPlan
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string SourceDriftReportPath { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSDriftApplyAction> Actions { get; init; } = Array.Empty<FlowOSDriftApplyAction>();
    public int SafeToApplyCount => Actions.Count(a => a.Classification == FlowOSDriftApplyClassification.SafeToApply);
    public int RequiresConfirmationCount => Actions.Count(a => a.Classification == FlowOSDriftApplyClassification.RequiresConfirmation);
    public int ManualOnlyCount => Actions.Count(a => a.Classification == FlowOSDriftApplyClassification.ManualOnly);
    public int UnsupportedCount => Actions.Count(a => a.Classification == FlowOSDriftApplyClassification.Unsupported);
}

public sealed record FlowOSDriftApplyAction
{
    public FlowOSDriftCategory Category { get; init; }
    public FlowOSDriftApplyClassification Classification { get; init; }
    public string Description { get; init; } = string.Empty;
    public int? IssueNumber { get; init; }
    public string? Field { get; init; }
    public string? ExpectedValue { get; init; }
    public string? ClassificationReason { get; init; }
}

public enum FlowOSDriftApplyClassification
{
    SafeToApply,
    RequiresConfirmation,
    ManualOnly,
    Unsupported,
}
