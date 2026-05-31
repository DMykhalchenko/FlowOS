namespace FlowOS.Tools.GitHub.Auth;

public enum CapabilityStatus { Available, Unavailable, Unknown }

public sealed record CapabilityResult(string Name, CapabilityStatus Status, string? Reason = null);

public sealed record AuthCapabilityReport(
    DateTimeOffset GeneratedAt,
    string Repository,
    bool TokenPresent,
    IReadOnlyList<CapabilityResult> Capabilities,
    bool BaselineOk
);
