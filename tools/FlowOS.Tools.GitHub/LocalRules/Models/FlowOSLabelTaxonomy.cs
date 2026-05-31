namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSLabelTaxonomy
{
    public IReadOnlyList<FlowOSLabelDefinition> Labels { get; init; } = Array.Empty<FlowOSLabelDefinition>();
}

public sealed record FlowOSLabelDefinition
{
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
    public string? Description { get; init; }
    public string Category { get; init; } = string.Empty;
}
