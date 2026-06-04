namespace FlowOS.Tools.GitHub.ProjectFields.Models;

public sealed record ProjectFieldDriftPlan
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public string ProjectTitle { get; init; } = string.Empty;
    /// <summary>GitHub Project V2 node ID (PVT_…). Carried from the drift report; required by apply to resolve field IDs.</summary>
    public string? ProjectNodeId { get; init; }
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
    /// <summary>
    /// GitHub Projects V2 field node ID, carried from the drift finding.
    /// When set on all candidates, apply skips the ProjectFieldsWithOptions API call.
    /// </summary>
    public string? FieldNodeId { get; init; }
    /// <summary>
    /// Option name → GitHub Projects V2 option ID, carried from the drift finding.
    /// Only populated for SingleSelect fields.
    /// </summary>
    public IReadOnlyDictionary<string, string> OptionNodeIds { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public enum ProjectFieldActionClassification
{
    SafeToApply,
    RequiresConfirmation,
    ManualOnly,
}
