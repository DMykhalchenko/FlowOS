using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubNodeIdResolver
{
    Task<Result<GitHubNodeId>> ResolveRepositoryNodeIdAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
    Task<Result<GitHubNodeId>> ResolvePullRequestNodeIdAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken);
    Task<Result<GitHubNodeId>> ResolveProjectNodeIdAsync(string owner, string projectTitle, CancellationToken cancellationToken);
}
