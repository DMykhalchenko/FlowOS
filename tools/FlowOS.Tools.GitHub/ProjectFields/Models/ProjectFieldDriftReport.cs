namespace FlowOS.Tools.GitHub.ProjectFields.Models;

public sealed record ProjectFieldDriftReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public string ProjectTitle { get; init; } = string.Empty;
    /// <summary>GitHub Project V2 node ID (PVT_…). Populated by detect; used by apply to fetch field definitions.</summary>
    public string? ProjectNodeId { get; init; }
    public IReadOnlyList<ProjectFieldDriftFinding> Findings { get; init; } = Array.Empty<ProjectFieldDriftFinding>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public int MissingCount => Findings.Count(f => f.FindingType == ProjectFieldFindingType.Missing);
    public int MismatchCount => Findings.Count(f => f.FindingType == ProjectFieldFindingType.Mismatch);
    public int UnsupportedCount => Findings.Count(f => f.FindingType == ProjectFieldFindingType.Unsupported);
}

public sealed record ProjectFieldDriftFinding
{
    public int IssueNumber { get; init; }
    public string IssueTitle { get; init; } = string.Empty;
    public string? ProjectItemId { get; init; }
    public string FieldName { get; init; } = string.Empty;
    public string FieldType { get; init; } = string.Empty;
    public ProjectFieldFindingType FindingType { get; init; }
    public string? ExpectedValue { get; init; }
    public string? ActualValue { get; init; }
    public string Message { get; init; } = string.Empty;
    /// <summary>
    /// GitHub Projects V2 field node ID (PVTSSF_… or PVTF_…), populated from embedded defaults.
    /// Carried through to the plan so apply can skip the field-resolution API call.
    /// </summary>
    public string? FieldNodeId { get; init; }
    /// <summary>
    /// Option name → GitHub Projects V2 option ID, populated from embedded defaults.
    /// Only relevant for SingleSelect fields.
    /// </summary>
    public IReadOnlyDictionary<string, string> OptionNodeIds { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}

public enum ProjectFieldFindingType
{
    Missing,
    Mismatch,
    Unsupported,
}
