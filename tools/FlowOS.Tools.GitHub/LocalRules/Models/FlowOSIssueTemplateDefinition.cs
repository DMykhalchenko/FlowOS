namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSIssueTemplateDefinition
{
    public string FileName { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public IReadOnlyList<string> DefaultLabels { get; init; } = Array.Empty<string>();
    public IReadOnlyList<FlowOSIssueTemplateFieldDefinition> Fields { get; init; } = Array.Empty<FlowOSIssueTemplateFieldDefinition>();
}

public sealed record FlowOSIssueTemplateFieldDefinition
{
    public string Id { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string FieldType { get; init; } = string.Empty;
    public bool Required { get; init; }
}
