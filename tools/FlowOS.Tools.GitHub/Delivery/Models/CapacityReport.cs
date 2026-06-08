namespace FlowOS.Tools.GitHub.Delivery.Models;

public sealed record CapacityReport
{
    public int TotalSizePoints { get; init; }
    public int IssueCount { get; init; }
    public IReadOnlyList<CapacityWarning> Warnings { get; init; } = Array.Empty<CapacityWarning>();
}

public sealed record CapacityWarning(int IssueNumber, string Message);
