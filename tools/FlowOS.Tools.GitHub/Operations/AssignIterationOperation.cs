using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.GraphQL;
using FlowOS.Tools.GitHub.StateExport.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record AssignIterationCommand(
    IterationPlan Plan,
    FlowOSGitHubStateSnapshot Snapshot,
    string Milestone,
    string ProjectNodeId,
    string TargetMilestoneFieldId,
    bool Confirm);

public sealed class AssignIterationOperation
{
    private readonly IGitHubGraphQlClient _graphQlClient;

    public AssignIterationOperation(IGitHubGraphQlClient graphQlClient)
    {
        _graphQlClient = graphQlClient;
    }

    public async Task<Result<AssignIterationResult>> ExecuteAsync(
        AssignIterationCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Milestone))
            return Result<AssignIterationResult>.Failure("Milestone name is required.");

        // Build lookup: issue number → project item ID
        var itemIdByIssue = command.Snapshot.ProjectItems
            .Where(p => p.IssueNumber > 0 && !string.IsNullOrWhiteSpace(p.ItemId))
            .ToDictionary(p => p.IssueNumber, p => p.ItemId);

        var entries = new List<AssignIterationEntry>();

        foreach (var candidate in command.Plan.Selected)
        {
            if (!itemIdByIssue.TryGetValue(candidate.IssueNumber, out var itemId))
            {
                entries.Add(new AssignIterationEntry
                {
                    IssueNumber = candidate.IssueNumber,
                    Status = "Skipped",
                    Reason = "Issue has no project item in snapshot. Run 'state export --project <title>' to include project items.",
                });
                continue;
            }

            if (!command.Confirm)
            {
                entries.Add(new AssignIterationEntry
                {
                    IssueNumber = candidate.IssueNumber,
                    Status = "DryRun",
                    Reason = "Pass --confirm to apply.",
                });
                continue;
            }

            var mutResult = await _graphQlClient.MutateAsync(
                "UpdateProjectFieldValue",
                GraphQlMutations.UpdateProjectFieldValue,
                new
                {
                    projectId = command.ProjectNodeId,
                    itemId,
                    fieldId = command.TargetMilestoneFieldId,
                    value = new { text = command.Milestone },
                },
                cancellationToken).ConfigureAwait(false);

            if (mutResult.IsFailure || mutResult.Value!.HasErrors)
            {
                var errors = mutResult.IsFailure
                    ? mutResult.Errors
                    : mutResult.Value!.Errors.Select(e => e.Message);

                entries.Add(new AssignIterationEntry
                {
                    IssueNumber = candidate.IssueNumber,
                    Status = "Failed",
                    Reason = string.Join("; ", errors),
                });
            }
            else
            {
                entries.Add(new AssignIterationEntry
                {
                    IssueNumber = candidate.IssueNumber,
                    Status = "Assigned",
                });
            }
        }

        var result = new AssignIterationResult
        {
            Milestone = command.Milestone,
            DryRun = !command.Confirm,
            Assigned = entries.Count(e => e.Status == "Assigned"),
            Skipped  = entries.Count(e => e.Status is "Skipped" or "DryRun"),
            Failed   = entries.Count(e => e.Status == "Failed"),
            Entries  = entries,
        };

        return Result<AssignIterationResult>.Success(result);
    }
}
