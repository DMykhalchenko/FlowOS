using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record GeneratePullRequestEvidenceCommand(GitHubRepositoryRef Repository, int PullRequestNumber);

public sealed class GeneratePullRequestEvidenceOperation
{
    private readonly IGitHubPullRequestService _pullRequestService;

    public GeneratePullRequestEvidenceOperation(IGitHubPullRequestService pullRequestService)
    {
        _pullRequestService = pullRequestService;
    }

    public async Task<Result<FlowOSPullRequestEvidence>> ExecuteAsync(GeneratePullRequestEvidenceCommand command, CancellationToken cancellationToken)
    {
        var prResult = await _pullRequestService.GetPullRequestAsync(command.Repository, command.PullRequestNumber, cancellationToken).ConfigureAwait(false);
        if (prResult.IsFailure)
        {
            return Result<FlowOSPullRequestEvidence>.Failure(prResult.Errors);
        }

        return await _pullRequestService.GeneratePullRequestEvidenceAsync(prResult.Value!, cancellationToken).ConfigureAwait(false);
    }
}
