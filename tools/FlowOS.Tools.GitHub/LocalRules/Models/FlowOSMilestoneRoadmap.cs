namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSMilestoneRoadmap
{
    public IReadOnlyList<FlowOSMilestoneDefinition> Milestones { get; init; } = Array.Empty<FlowOSMilestoneDefinition>();
}

public sealed record FlowOSMilestoneDefinition
{
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string? DueDate { get; init; }
}
