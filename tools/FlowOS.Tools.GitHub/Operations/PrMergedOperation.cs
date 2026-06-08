using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record PrMergedCommand(GitHubRepositoryRef Repository, int PrNumber);

public sealed record PrMergedReport(
    int PrNumber,
    IReadOnlyList<string> Updated,
    IReadOnlyList<string> Skipped,
    IReadOnlyList<string> Failed);

public sealed class PrMergedOperation(
    IGitHubPullRequestService pullRequestService,
    IGitHubIssueService issueService,
    IGitHubProjectService projectService)
{
    private const string DoneStatus = "Done";
    private const string StatusFieldName = "Status";

    public async Task<Result<PrMergedReport>> ExecuteAsync(PrMergedCommand command, CancellationToken ct)
    {
        var prResult = await pullRequestService.GetPullRequestAsync(command.Repository, command.PrNumber, ct).ConfigureAwait(false);
        if (prResult.IsFailure)
            return Result<PrMergedReport>.Failure($"Could not fetch PR #{command.PrNumber}: {string.Join("; ", prResult.Errors)}");

        var pr = prResult.Value!;
        var updated = new List<string>();
        var skipped = new List<string>();
        var failed = new List<string>();

        if (!pr.ProjectItems.Any() && !pr.ClosingIssues.Any())
        {
            skipped.Add($"PR #{command.PrNumber} has no project items or closing issues.");
            return Result<PrMergedReport>.Success(new PrMergedReport(command.PrNumber, updated, skipped, failed));
        }

        foreach (var item in pr.ProjectItems)
        {
            var result = await projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, DoneStatus, ct).ConfigureAwait(false);
            if (result.IsSuccess)
                updated.Add($"PR #{command.PrNumber} in '{item.ProjectTitle}'");
            else
                failed.Add($"PR #{command.PrNumber} in '{item.ProjectTitle}': {string.Join("; ", result.Errors)}");
        }

        foreach (var closingIssue in pr.ClosingIssues)
        {
            var issueResult = await issueService.GetIssueAsync(closingIssue.Repository, closingIssue.Number, ct).ConfigureAwait(false);
            if (issueResult.IsFailure)
            {
                failed.Add($"Issue #{closingIssue.Number}: {string.Join("; ", issueResult.Errors)}");
                continue;
            }

            foreach (var item in issueResult.Value!.ProjectItems)
            {
                var result = await projectService.SetProjectFieldValueAsync(item.ItemId, StatusFieldName, DoneStatus, ct).ConfigureAwait(false);
                if (result.IsSuccess)
                    updated.Add($"Issue #{closingIssue.Number} in '{item.ProjectTitle}'");
                else
                    failed.Add($"Issue #{closingIssue.Number} in '{item.ProjectTitle}': {string.Join("; ", result.Errors)}");
            }
        }

        return Result<PrMergedReport>.Success(new PrMergedReport(command.PrNumber, updated, skipped, failed));
    }
}
