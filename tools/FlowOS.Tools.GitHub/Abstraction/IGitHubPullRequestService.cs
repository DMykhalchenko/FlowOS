using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Abstraction;

public interface IGitHubPullRequestService
{
    Task<Result<GitHubPullRequestDetails>> GetPullRequestAsync(GitHubRepositoryRef repository, int pullRequestNumber, CancellationToken cancellationToken);
    Task<Result<FlowOSPullRequestEvidence>> GeneratePullRequestEvidenceAsync(GitHubPullRequestDetails pullRequestDetails, CancellationToken cancellationToken);
    Task<Result<(int Number, string Url)>> CreatePullRequestAsync(GitHubRepositoryRef repository, string title, string head, string @base, string body, CancellationToken cancellationToken);
}
