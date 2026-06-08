namespace FlowOS.Tools.GitHub.Traceability.Models;

public sealed record TraceAuditReport
{
    public string GeneratedAt { get; init; } = string.Empty;
    public string Snapshot { get; init; } = string.Empty;
    public int IssuesAudited { get; init; }
    public TraceCoverage Coverage { get; init; } = new();
    public IReadOnlyList<TraceAuditFinding> BlockingErrors { get; init; } = [];
    public IReadOnlyList<TraceAuditFinding> Warnings { get; init; } = [];
    public IReadOnlyList<TraceAuditFinding> ManualVerificationRequired { get; init; } = [];

    public bool HasBlockingErrors => BlockingErrors.Count > 0;
}

public sealed record TraceAuditFinding(
    int IssueNumber,
    string IssueTitle,
    string Code,
    string Message,
    string RecommendedAction);

public sealed record TraceCoverage
{
    public int Total { get; init; }
    public int WithTraceId { get; init; }
    public int WithTrcTbd { get; init; }
    public int MissingTraceId { get; init; }
    public int MissingParentRelation { get; init; }
    public int MissingInvariants { get; init; }
    public int MissingEvents { get; init; }
    public int MissingCommandQueryScope { get; init; }

    public int CoveredCount => WithTraceId - WithTrcTbd;
    public double CoveragePercent => Total == 0 ? 100.0 : Math.Round((double)CoveredCount / Total * 100, 1);
}
