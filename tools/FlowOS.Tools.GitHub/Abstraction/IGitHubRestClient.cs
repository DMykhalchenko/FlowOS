using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubRestClient
{
    Task<Result<GitHubNodeId>> ResolveIssueNodeIdAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
    Task<Result<string>> ReadIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
    Task<Result> UpdateIssueBodyAsync(GitHubRepositoryRef repository, int issueNumber, string body, bool dryRun, CancellationToken cancellationToken);
    Task<Result<GitHubLabelInfo>> EnsureLabelMetadataAsync(GitHubRepositoryRef repository, GitHubLabelInfo label, CancellationToken cancellationToken);
    Task<Result<bool>> CheckRepositoryReadAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubRestMilestoneInfo>>> ListMilestonesRestAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result<GitHubRestMilestoneInfo>> CreateMilestoneAsync(GitHubRepositoryRef repository, string title, string? description, string? dueOn, CancellationToken cancellationToken);
    Task<Result<GitHubRestMilestoneInfo>> UpdateMilestoneAsync(GitHubRepositoryRef repository, int milestoneNumber, string? description, string? dueOn, string? state, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken);
    Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken);
}
