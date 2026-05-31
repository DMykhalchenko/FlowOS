using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubMilestoneService
{
    Task<Result<IReadOnlyList<GitHubMilestoneInfo>>> ListMilestonesAsync(GitHubRepositoryRef repository, CancellationToken cancellationToken);
    Task<Result<GitHubMilestoneInfo>> ResolveMilestoneAsync(GitHubRepositoryRef repository, string milestoneTitle, CancellationToken cancellationToken);
    Task<FlowOSProcessResult> ValidateMilestoneAsync(string? milestoneTitle);
    [Obsolete("AssignMilestoneAsync cannot resolve milestones without repository context. Use IGitHubIssueService.SetMilestoneAsync instead.")]
    Task<Result> AssignMilestoneAsync(GitHubNodeId issueId, string milestoneTitle, CancellationToken cancellationToken);
}
