namespace FlowOS.Tools.GitHub.Process;

public sealed record ProcessFinding(
    string Code,
    string Message,
    ProcessFindingClass Class,
    string? Field = null,
    string? RecommendedFix = null);
