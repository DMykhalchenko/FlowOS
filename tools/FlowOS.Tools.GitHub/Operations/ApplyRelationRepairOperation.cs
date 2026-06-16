using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Repair.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ApplyRelationRepairCommand(
    GitHubRepositoryRef Repository,
    RelationRepairPlan Plan,
    bool DryRun);

public sealed record RelationRepairApplyResult
{
    public IReadOnlyList<RelationRepairApplyItem> Items { get; init; } = Array.Empty<RelationRepairApplyItem>();
    public bool DryRun { get; init; }
    public int AppliedCount => Items.Count(i => i.Applied);
    public int SkippedCount => Items.Count(i => !i.Applied);
}

public sealed record RelationRepairApplyItem
{
    public int ParentIssueNumber { get; init; }
    public int ChildIssueNumber { get; init; }
    public bool Applied { get; init; }
    public string Outcome { get; init; } = string.Empty;
}

public sealed class ApplyRelationRepairOperation
{
    private readonly IGitHubRelationService _relationService;

    public ApplyRelationRepairOperation(IGitHubRelationService relationService)
    {
        _relationService = relationService;
    }

    public async Task<Result<RelationRepairApplyResult>> ExecuteAsync(ApplyRelationRepairCommand command, CancellationToken cancellationToken)
    {
        var safeActions = command.Plan.Actions
            .Where(a => a.Classification == RelationRepairClassification.SafeToApply)
            .ToArray();

        var items = new List<RelationRepairApplyItem>();

        foreach (var action in safeActions)
        {
            var patchResult = await _relationService.EnsureParentRelationAsync(
                command.Repository,
                action.ParentIssueNumber,
                action.ChildIssueNumber,
                GitHubRelationMode.NativePreferred,
                command.DryRun,
                cancellationToken).ConfigureAwait(false);

            if (patchResult.IsFailure)
            {
                items.Add(new RelationRepairApplyItem
                {
                    ParentIssueNumber = action.ParentIssueNumber,
                    ChildIssueNumber = action.ChildIssueNumber,
                    Applied = false,
                    Outcome = $"Failed: {string.Join("; ", patchResult.Errors)}",
                });
                continue;
            }

            var patch = patchResult.Value!;
            var description = patch.PatchDescription ?? "No change needed.";
            items.Add(new RelationRepairApplyItem
            {
                ParentIssueNumber = action.ParentIssueNumber,
                ChildIssueNumber = action.ChildIssueNumber,
                Applied = patch.IsSuccess && patch.PatchDescription is not null,
                Outcome = command.DryRun ? $"[DRY-RUN] {description}" : description,
            });
        }

        return Result<RelationRepairApplyResult>.Success(new RelationRepairApplyResult
        {
            Items = items,
            DryRun = command.DryRun,
        });
    }
}
