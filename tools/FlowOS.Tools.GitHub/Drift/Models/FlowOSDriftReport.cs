namespace FlowOS.Tools.GitHub.Drift.Models;

public sealed record FlowOSDriftReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSDriftFinding> Findings { get; init; } = Array.Empty<FlowOSDriftFinding>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public int ErrorCount => Findings.Count(f => f.Severity == FlowOSDriftSeverity.Error);
    public int WarningCount => Findings.Count(f => f.Severity == FlowOSDriftSeverity.Warning);
    public int InfoCount => Findings.Count(f => f.Severity == FlowOSDriftSeverity.Info);
}

public sealed record FlowOSDriftFinding
{
    public FlowOSDriftCategory Category { get; init; }
    public FlowOSDriftSeverity Severity { get; init; }
    public string Message { get; init; } = string.Empty;
    public int? IssueNumber { get; init; }
    public string? Field { get; init; }
    public FlowOSDriftEvidence? Evidence { get; init; }
    public FlowOSDriftRecommendedAction RecommendedAction { get; init; }
}

public sealed record FlowOSDriftEvidence
{
    public string? ExpectedValue { get; init; }
    public string? ActualValue { get; init; }
    public string? SourceFile { get; init; }
}

public enum FlowOSDriftSeverity
{
    Info,
    Warning,
    Error,
    ManualVerificationRequired,
}

public enum FlowOSDriftCategory
{
    LabelMissing,
    LabelDescriptionMismatch,
    LabelColorMismatch,
    MilestoneMissing,
    IssueMissingProject,
    ProjectFieldMissing,
    ProjectFieldMismatch,
    ParentRelationMissing,
    ParentRelationConflict,
    ParentRelationCoveredByBodyMirror,
    TemplateFieldMissing,
    TraceabilityIncomplete,
    NoMilestoneJustificationStale,
    UnknownIssueType,
    MissingPriorityLabel,
    MissingTypeLabel,
    LabelTaxonomyConflict,
    MissingProjectFieldConfiguration,
}

public enum FlowOSDriftRecommendedAction
{
    None,
    CreateLabel,
    UpdateLabelDescription,
    UpdateLabelColor,
    CreateMilestone,
    AddIssueToProject,
    SetProjectField,
    AddParentRelation,
    ManualReview,
    Unsupported,
}
