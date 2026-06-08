using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ValidatePullRequestBodyCommand(
    GitHubRepositoryRef Repository,
    int PullRequestNumber);

public sealed record ValidatePullRequestBodyReport(
    GitHubPullRequestDetails PullRequest,
    ProcessPipelineResult Pipeline);

public sealed class ValidatePullRequestBodyOperation
{
    private readonly IGitHubPullRequestService _pullRequestService;
    private readonly IGitHubProcessGuardService _processGuard;

    public ValidatePullRequestBodyOperation(
        IGitHubPullRequestService pullRequestService,
        IGitHubProcessGuardService processGuard)
    {
        _pullRequestService = pullRequestService;
        _processGuard = processGuard;
    }

    public async Task<Result<ValidatePullRequestBodyReport>> ExecuteAsync(
        ValidatePullRequestBodyCommand command, CancellationToken cancellationToken)
    {
        var prResult = await _pullRequestService.GetPullRequestAsync(
            command.Repository, command.PullRequestNumber, cancellationToken).ConfigureAwait(false);

        if (prResult.IsFailure)
            return Result<ValidatePullRequestBodyReport>.Failure(prResult.Errors);

        var pr = prResult.Value!;
        var pipeline = await _processGuard.ValidatePullRequestReadinessAsync(pr, cancellationToken).ConfigureAwait(false);
        return Result<ValidatePullRequestBodyReport>.Success(new ValidatePullRequestBodyReport(pr, pipeline));
    }
}
