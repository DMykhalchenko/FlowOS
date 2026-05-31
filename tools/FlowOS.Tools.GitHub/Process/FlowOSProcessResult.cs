namespace FlowOS.Tools.GitHub.Process;

public sealed record FlowOSProcessResult
{
    public bool IsSuccess { get; init; }
    public IReadOnlyList<FlowOSProcessViolation> Violations { get; init; } = Array.Empty<FlowOSProcessViolation>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> RecommendedFixes { get; init; } = Array.Empty<string>();
    public bool RequiresManualVerification { get; init; }

    public static FlowOSProcessResult Success() => new() { IsSuccess = true };
    public static FlowOSProcessResult Failure(IEnumerable<FlowOSProcessViolation> violations, IEnumerable<string>? warnings = null, IEnumerable<string>? fixes = null, bool requiresManualVerification = false)
        => new()
        {
            IsSuccess = false,
            Violations = violations.ToArray(),
            Warnings = warnings?.ToArray() ?? Array.Empty<string>(),
            RecommendedFixes = fixes?.ToArray() ?? Array.Empty<string>(),
            RequiresManualVerification = requiresManualVerification,
        };
}
