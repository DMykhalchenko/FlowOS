namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Raw git facts used to derive an image version. Kept separate from the resolver so the
/// derivation logic is pure and unit-testable without invoking git.
/// </summary>
public sealed record GitVersionInputs(
    string? ExactTag,
    string? LatestTag,
    string ShortSha,
    int? CommitsSinceTag,
    bool Dirty);
