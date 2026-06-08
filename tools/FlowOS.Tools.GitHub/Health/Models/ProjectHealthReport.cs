namespace FlowOS.Tools.GitHub.Health.Models;

public sealed record ProjectHealthReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Snapshot { get; init; } = string.Empty;
    public ProjectHealthSummary Summary { get; init; } = new();
    public IReadOnlyList<HealthFinding> MissingParentRelations { get; init; } = [];
    public IReadOnlyList<HealthFinding> MissingTraceability { get; init; } = [];
    public IReadOnlyList<HealthFinding> MissingMilestones { get; init; } = [];
    public IReadOnlyList<HealthFinding> MissingProjectAssignments { get; init; } = [];
    public IReadOnlyList<HealthFinding> BlockedIssues { get; init; } = [];
    public IReadOnlyList<HealthFinding> StaleIssues { get; init; } = [];
    public IReadOnlyList<HealthFinding> IssuesInClosedMilestones { get; init; } = [];
    public IReadOnlyList<HealthFinding> OrphanedPullRequests { get; init; } = [];

    public bool HasCritical => Summary.CriticalCount > 0;
}

public sealed record ProjectHealthSummary
{
    public int TotalOpenIssues { get; init; }
    public int TotalOpenPullRequests { get; init; }
    public int CriticalCount { get; init; }
    public int WarningCount { get; init; }
    public HealthVerdict Verdict { get; init; }
}

public enum HealthVerdict { Healthy, NeedsAttention, Critical }

public sealed record HealthFinding(
    int? IssueNumber,
    string? Title,
    HealthSeverity Severity,
    string Category,
    string Detail);

public enum HealthSeverity { Critical, Warning, Info }
