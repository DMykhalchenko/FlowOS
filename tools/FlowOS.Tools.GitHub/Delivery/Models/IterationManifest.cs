namespace FlowOS.Tools.GitHub.Delivery.Models;

public sealed record IterationManifest
{
    public string Milestone { get; init; } = string.Empty;
    public int Capacity { get; init; }
    public string? Start { get; init; }
    public string? End { get; init; }
    public string CreatedAt { get; init; } = string.Empty;
    public IReadOnlyList<int> Issues { get; init; } = Array.Empty<int>();
}
