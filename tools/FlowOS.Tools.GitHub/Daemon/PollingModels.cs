namespace FlowOS.Tools.GitHub.Daemon;

internal sealed record PollingIssue(int Number, DateTimeOffset UpdatedAt);

internal sealed record PollingPullRequest(int Number, DateTimeOffset MergedAt);
