namespace FlowOS.Tools.GitHub.Delivery.Models;

public sealed record IterationPlan
{
    public IReadOnlyList<IterationCandidate> Selected { get; init; } = Array.Empty<IterationCandidate>();
    public IReadOnlyList<IterationCandidate> Overflow { get; init; } = Array.Empty<IterationCandidate>();
    public int TotalSelectedPoints { get; init; }
    public int CapacityLimit { get; init; }
}

public sealed record IterationCandidate
{
    public int IssueNumber { get; init; }
    public string Title { get; init; } = string.Empty;
    public int Priority { get; init; }
    public string? Readiness { get; init; }
    public int SizePoints { get; init; }
    public int Rank { get; init; }
    public bool SizeMissing { get; init; }
}
