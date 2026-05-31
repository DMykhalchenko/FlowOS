using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record EnsureParentRelationCommand(GitHubRepositoryRef Repository, int ParentIssueNumber, int ChildIssueNumber, GitHubRelationMode Mode, bool DryRun);

public sealed class EnsureParentRelationOperation
{
    private readonly IGitHubRelationService _relationService;

    public EnsureParentRelationOperation(IGitHubRelationService relationService)
    {
        _relationService = relationService;
    }

    public async Task<Result<RelationPatchResult>> ExecuteAsync(EnsureParentRelationCommand command, CancellationToken cancellationToken)
    {
        return await _relationService.EnsureParentRelationAsync(command.Repository, command.ParentIssueNumber, command.ChildIssueNumber, command.Mode, command.DryRun, cancellationToken).ConfigureAwait(false);
    }
}
