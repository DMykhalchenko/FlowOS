namespace FlowOS.Tools.GitHub.Process;

public sealed record FlowOSBacklogNormalizationReport(
    int TotalIssues,
    int UpdatedIssues,
    IReadOnlyList<string> Recommendations);
