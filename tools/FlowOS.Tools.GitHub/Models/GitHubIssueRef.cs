namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubIssueRef(GitHubRepositoryRef Repository, int Number);
