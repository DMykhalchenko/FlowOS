using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record AuditIssueReadinessCommand(GitHubRepositoryRef Repository, int IssueNumber);

public sealed class AuditIssueReadinessOperation
{
    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubProcessGuardService _processGuard;

    public AuditIssueReadinessOperation(IGitHubIssueService issueService, IGitHubProcessGuardService processGuard)
    {
        _issueService = issueService;
        _processGuard = processGuard;
    }

    public async Task<Result<FlowOSIssueReadinessReport>> ExecuteAsync(AuditIssueReadinessCommand command, CancellationToken cancellationToken)
    {
        var issueResult = await _issueService.GetIssueAsync(command.Repository, command.IssueNumber, cancellationToken).ConfigureAwait(false);
        if (issueResult.IsFailure)
        {
            return Result<FlowOSIssueReadinessReport>.Failure(issueResult.Errors);
        }

        var processResult = await _processGuard.ValidateIssueReadinessAsync(issueResult.Value!, cancellationToken).ConfigureAwait(false);
        return Result<FlowOSIssueReadinessReport>.Success(new FlowOSIssueReadinessReport(issueResult.Value!, processResult));
    }
}
