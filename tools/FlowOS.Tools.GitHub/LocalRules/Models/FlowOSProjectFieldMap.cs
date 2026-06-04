namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSProjectFieldMap
{
    public string ProjectTitle { get; init; } = string.Empty;
    /// <summary>
    /// GitHub Projects V2 node ID (PVT_…). When set, detect skips the project-title resolution
    /// API call and uses this ID directly. Falls back to title lookup when null or empty.
    /// </summary>
    public string? ProjectNodeId { get; init; }
    public IReadOnlyList<FlowOSProjectFieldDefinition> Fields { get; init; } = Array.Empty<FlowOSProjectFieldDefinition>();
}

public sealed record FlowOSProjectFieldDefinition
{
    public string Name { get; init; } = string.Empty;
    public string FieldType { get; init; } = string.Empty;
    public bool Required { get; init; }
    public IReadOnlyList<string> AllowedValues { get; init; } = Array.Empty<string>();
    /// <summary>
    /// GitHub Projects V2 field node ID (PVTSSF_…). When set, apply skips the
    /// ProjectFieldsWithOptions API call and uses this ID directly.
    /// </summary>
    public string? FieldNodeId { get; init; }
    /// <summary>
    /// Maps option name → GitHub Projects V2 option node ID. Only relevant for SingleSelect fields.
    /// When all required option IDs are present, apply skips the field resolution API call.
    /// </summary>
    public IReadOnlyDictionary<string, string> OptionNodeIds { get; init; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
