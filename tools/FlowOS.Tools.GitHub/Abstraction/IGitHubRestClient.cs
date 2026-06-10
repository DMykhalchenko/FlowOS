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
    Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken);
    Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken);
    Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken);
    Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<IssueLifecycleInfo>>> ListIssueLifecycleSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<(int Number, DateTimeOffset MergedAt)>>> ListMergedPullRequestsSinceAsync(GitHubRepositoryRef repository, DateTimeOffset since, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<OpenPullRequestInfo>>> ListOpenPullRequestsAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<MergedBranchInfo>>> ListMergedBranchesAsync(GitHubRepositoryRef repository, int? olderThanDays, CancellationToken cancellationToken);
    Task<Result> DeleteBranchAsync(GitHubRepositoryRef repository, string branchName, CancellationToken cancellationToken);
    Task<Result<string>> GetPullRequestHeadShaAsync(GitHubRepositoryRef repository, int prNumber, CancellationToken cancellationToken);
    Task<Result> PostCommitStatusAsync(GitHubRepositoryRef repository, string sha, string state, string context, string? description, CancellationToken cancellationToken);
}
