using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubPullRequestService
{
    Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken);
    Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pullRequestDetails, CancellationToken cancellationToken);
}
