namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSBacklogMap
{
    public string Generated { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSBacklogGroup> Groups { get; init; } = Array.Empty<FlowOSBacklogGroup>();
    public IReadOnlyList<FlowOSOpenDecision> OpenDecisions { get; init; } = Array.Empty<FlowOSOpenDecision>();
}

public sealed record FlowOSBacklogGroup
{
    public string Name { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string RecommendedMilestone { get; init; } = string.Empty;
    public string RecommendedWorkType { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSBacklogRelation> Relations { get; init; } = Array.Empty<FlowOSBacklogRelation>();
}

public sealed record FlowOSBacklogRelation
{
    public int Parent { get; init; }
    public IReadOnlyList<int> Children { get; init; } = Array.Empty<int>();
    public string Notes { get; init; } = string.Empty;
}

public sealed record FlowOSOpenDecision
{
    public int Issue { get; init; }
    public string Notes { get; init; } = string.Empty;
}
