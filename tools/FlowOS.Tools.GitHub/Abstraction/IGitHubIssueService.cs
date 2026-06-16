using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubIssueService
{
    Task<Result<GitHubIssueDetails>> GetIssueAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
    Task<Result<GitHubIssueDetails>> CreateIssueAsync(GitHubRepositoryRef repository, string title, string body, IEnumerable<string>? labels, string? milestoneTitle, CancellationToken cancellationToken);
    Task<Result> UpdateIssueBodyAsync(GitHubNodeId issueId, string body, bool dryRun, CancellationToken cancellationToken);
    Task<Result> AddSubIssueAsync(GitHubNodeId parentIssueId, GitHubNodeId childIssueId, bool dryRun, CancellationToken cancellationToken);
    Task<Result> AddLabelsAsync(GitHubRepositoryRef repository, GitHubNodeId issueId, IEnumerable<string> labelNames, CancellationToken cancellationToken);
    Task<Result> SetMilestoneAsync(GitHubNodeId issueId, GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubIssueDetails>>> ListOpenIssuesByLabelAsync(GitHubRepositoryRef repository, string label, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<int>>> ListAllIssueNumbersAsync(GitHubRepositoryRef repository, string[]? states, CancellationToken cancellationToken);
    Task<Result> RemoveLabelFromIssueAsync(GitHubRepositoryRef repository, int issueNumber, string labelName, CancellationToken cancellationToken);
    Task<Result<long>> PostCommentAsync(GitHubRepositoryRef repository, int issueNumber, string body, CancellationToken cancellationToken);
    Task<Result> UpdateCommentAsync(GitHubRepositoryRef repository, long commentId, string body, CancellationToken cancellationToken);
    Task<Result<long?>> FindCommentByMarkerAsync(GitHubRepositoryRef repository, int issueNumber, string marker, CancellationToken cancellationToken);
    Task<Result<IReadOnlyList<GitHubIssueComment>>> ListCommentsAsync(GitHubRepositoryRef repository, int issueNumber, CancellationToken cancellationToken);
}
