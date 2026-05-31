namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubPullRequestRef(GitHubRepositoryRef Repository, int Number);
