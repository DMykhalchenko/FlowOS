namespace FlowOS.Tools.GitHub.Models;

/// <summary>
/// An issue touched since the daemon's last poll, with enough state to classify it as opened or
/// closed in this window (created/closed timestamps compared against the cursor).
/// </summary>
public sealed record IssueLifecycleInfo(
    int Number,
    string Title,
    bool IsOpen,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ClosedAt,
    DateTimeOffset UpdatedAt);
