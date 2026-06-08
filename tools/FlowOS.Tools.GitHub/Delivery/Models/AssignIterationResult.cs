namespace FlowOS.Tools.GitHub.Delivery.Models;

public sealed record AssignIterationResult
{
    public string Milestone { get; init; } = string.Empty;
    public bool DryRun { get; init; }
    public int Assigned { get; init; }
    public int Skipped { get; init; }
    public int Failed { get; init; }
    public IReadOnlyList<AssignIterationEntry> Entries { get; init; } = Array.Empty<AssignIterationEntry>();
}

public sealed record AssignIterationEntry
{
    public int IssueNumber { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? Reason { get; init; }
}
