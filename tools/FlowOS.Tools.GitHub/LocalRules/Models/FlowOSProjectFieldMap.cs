namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSProjectFieldMap
{
    public string ProjectTitle { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSProjectFieldDefinition> Fields { get; init; } = Array.Empty<FlowOSProjectFieldDefinition>();
}

public sealed record FlowOSProjectFieldDefinition
{
    public string Name { get; init; } = string.Empty;
    public string FieldType { get; init; } = string.Empty;
    public bool Required { get; init; }
    public IReadOnlyList<string> AllowedValues { get; init; } = Array.Empty<string>();
}
