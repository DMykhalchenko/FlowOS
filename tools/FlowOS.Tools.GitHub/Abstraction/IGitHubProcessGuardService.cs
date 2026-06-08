using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubProcessGuardService
{
    Task<FlowOSProcessResult> ValidateIssueReadinessAsync(GitHubIssueDetails issue, CancellationToken cancellationToken);
    Task<FlowOSProcessResult> ValidateBodyFieldsOnlyAsync(GitHubIssueDetails issue, CancellationToken cancellationToken);
    Task<ProcessPipelineResult> ValidatePullRequestReadinessAsync(GitHubPullRequestDetails pullRequest, CancellationToken cancellationToken);
}
