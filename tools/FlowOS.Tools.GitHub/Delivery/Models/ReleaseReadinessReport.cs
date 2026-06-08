namespace FlowOS.Tools.GitHub.Delivery.Models;

public enum ReleaseVerdict { Ready, NotReady, NeedsReview }

public sealed record ReleaseReadinessReport
{
    public string Milestone { get; init; } = string.Empty;
    public ReleaseVerdict Verdict { get; init; }
    public IReadOnlyList<ReleaseGateResult> Gates { get; init; } = Array.Empty<ReleaseGateResult>();
    public IReadOnlyList<ReleaseReadinessItem> BlockingItems { get; init; } = Array.Empty<ReleaseReadinessItem>();
    public IReadOnlyList<ReleaseReadinessItem> WarningItems { get; init; } = Array.Empty<ReleaseReadinessItem>();
}

public sealed record ReleaseGateResult(string Gate, bool Passed, string Description);

public sealed record ReleaseReadinessItem(int? IssueNumber, string Category, string Detail);
