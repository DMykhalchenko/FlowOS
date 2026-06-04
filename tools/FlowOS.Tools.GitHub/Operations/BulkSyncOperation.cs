using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record BulkSyncCommand(
    GitHubRepositoryRef Repository,
    string ProjectTitle,
    string? ProjectNodeId = null,
    bool DryRun = false,
    bool IncludeClosed = false);

public sealed record BulkSyncReport(
    int Total,
    int Changed,
    int Unchanged,
    int Failed,
    bool DryRun,
    int Planned,
    int ManualOnly,
    IReadOnlyList<BulkSyncIssueDetail> Details,
    IReadOnlyList<(int IssueNumber, string Error)> Errors);

public sealed record BulkSyncIssueDetail(
    int IssueNumber,
    string Title,
    IReadOnlyList<string> Applied,
    IReadOnlyList<string> Planned,
    IReadOnlyList<string> ManualOnly);

public sealed class BulkSyncOperation
{
    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubProjectService _projectService;
    private readonly SyncIssueOperation _syncIssue;

    public BulkSyncOperation(IGitHubIssueService issueService, IGitHubProjectService projectService, SyncIssueOperation syncIssue)
    {
        _issueService = issueService;
        _projectService = projectService;
        _syncIssue = syncIssue;
    }

    public async Task<Result<BulkSyncReport>> ExecuteAsync(BulkSyncCommand command, CancellationToken cancellationToken)
    {
        var states = command.IncludeClosed
            ? new[] { "OPEN", "CLOSED" }
            : new[] { "OPEN" };

        var listResult = await _issueService.ListAllIssueNumbersAsync(command.Repository, states, cancellationToken).ConfigureAwait(false);
        if (listResult.IsFailure)
            return Result<BulkSyncReport>.Failure(listResult.Errors);

        var issueNumbers = listResult.Value!;
        var changed = 0;
        var unchanged = 0;
        var failed = 0;
        var planned = 0;
        var manualOnly = 0;
        var details = new List<BulkSyncIssueDetail>();
        var errors = new List<(int, string)>();
        IReadOnlyDictionary<int, GitHubProjectItemInfo>? projectItemsByIssueNumber = null;
        string? projectLookupFailure = null;

        var project = new GitHubProjectRef(
            command.Repository.Owner,
            command.ProjectTitle,
            string.IsNullOrWhiteSpace(command.ProjectNodeId) ? null : new GitHubNodeId(command.ProjectNodeId));
        var projectItemsResult = await _projectService.ListIssueProjectItemsAsync(project, cancellationToken).ConfigureAwait(false);
        if (projectItemsResult.IsSuccess)
        {
            projectItemsByIssueNumber = projectItemsResult.Value!
                .GroupBy(i => i.IssueNumber)
                .ToDictionary(g => g.Key, g => g.First().ProjectItem);
        }
        else
        {
            projectLookupFailure = string.Join("; ", projectItemsResult.Errors);
        }

        foreach (var number in issueNumbers)
        {
            var syncCommand = new SyncIssueCommand(
                command.Repository,
                number,
                command.ProjectTitle,
                AuditLogger: null,
                SkipNeedsInfoAdd: true,
                ProjectNodeId: command.ProjectNodeId,
                ProjectItemsByIssueNumber: projectItemsByIssueNumber,
                ProjectLookupFailure: projectLookupFailure,
                DryRun: command.DryRun);

            var result = await _syncIssue.ExecuteAsync(syncCommand, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                failed++;
                errors.Add((number, string.Join("; ", result.Errors)));
                continue;
            }

            var pipeline = result.Value!.Pipeline;
            var issue = result.Value.Issue;
            var appliedActions = command.DryRun
                ? Array.Empty<string>()
                : pipeline.Applied.Select(f => f.Message).ToArray();
            var plannedActions = command.DryRun
                ? pipeline.Applied.Select(f => f.Message).ToArray()
                : Array.Empty<string>();
            var manualActions = pipeline.ManualOnly.Select(f => f.Message).ToArray();

            if (appliedActions.Length > 0)
                changed++;
            else if (plannedActions.Length > 0)
                planned++;
            else
                unchanged++;

            if (manualActions.Length > 0)
                manualOnly++;

            if (appliedActions.Length > 0 || plannedActions.Length > 0 || manualActions.Length > 0)
            {
                details.Add(new BulkSyncIssueDetail(
                    issue.Number,
                    issue.Title,
                    appliedActions,
                    plannedActions,
                    manualActions));
            }
        }

        return Result<BulkSyncReport>.Success(new BulkSyncReport(
            issueNumbers.Count,
            changed,
            unchanged,
            failed,
            command.DryRun,
            planned,
            manualOnly,
            details,
            errors));
    }
}
