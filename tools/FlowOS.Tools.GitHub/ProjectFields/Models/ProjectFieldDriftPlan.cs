namespace FlowOS.Tools.GitHub.ProjectFields.Models;

public sealed record ProjectFieldDriftPlan
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string ProjectTitle { get; init; } = string.Empty;
    public IReadOnlyList<ProjectFieldDriftAction> Actions { get; init; } = Array.Empty<ProjectFieldDriftAction>();
    public int SafeToApplyCount => Actions.Count(a => a.Classification == ProjectFieldActionClassification.SafeToApply);
    public int RequiresConfirmationCount => Actions.Count(a => a.Classification == ProjectFieldActionClassification.RequiresConfirmation);
    public int ManualOnlyCount => Actions.Count(a => a.Classification == ProjectFieldActionClassification.ManualOnly);
}

public sealed record ProjectFieldDriftAction
{
    public int IssueNumber { get; init; }
    public string? ProjectItemId { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public ProjectFieldFindingType FindingType { get; init; }
    public ProjectFieldActionClassification Classification { get; init; }
    public string? ExpectedValue { get; init; }
    public string? ActualValue { get; init; }
    public string Description { get; init; } = string.Empty;
    public string? ClassificationReason { get; init; }
}

public enum ProjectFieldActionClassification
{
    SafeToApply,
    RequiresConfirmation,
    ManualOnly,
}
