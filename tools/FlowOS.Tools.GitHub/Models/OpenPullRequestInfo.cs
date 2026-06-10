namespace FlowOS.Tools.GitHub.Models;

/// <summary>An open pull request and its current head commit, for the daemon's auto-check mode.</summary>
public sealed record OpenPullRequestInfo(int Number, string HeadSha, bool IsDraft);
