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
    IReadOnlyList<(int IssueNumber, string Error)> Errors);

public sealed class BulkSyncOperation
{
    private readonly IGitHubIssueService _issueService;
    private readonly SyncIssueOperation _syncIssue;

    public BulkSyncOperation(IGitHubIssueService issueService, SyncIssueOperation syncIssue)
    {
        _issueService = issueService;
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
        var errors = new List<(int, string)>();

        foreach (var number in issueNumbers)
        {
            var syncCommand = new SyncIssueCommand(
                command.Repository,
                number,
                command.ProjectTitle,
                AuditLogger: null,
                SkipNeedsInfoAdd: true,
                ProjectNodeId: command.ProjectNodeId,
                DryRun: command.DryRun);

            var result = await _syncIssue.ExecuteAsync(syncCommand, cancellationToken).ConfigureAwait(false);

            if (result.IsFailure)
            {
                failed++;
                errors.Add((number, string.Join("; ", result.Errors)));
                continue;
            }

            var pipeline = result.Value!.Pipeline;
            if (pipeline.Applied.Count > 0)
                changed++;
            else
                unchanged++;
        }

        return Result<BulkSyncReport>.Success(new BulkSyncReport(
            issueNumbers.Count,
            changed,
            unchanged,
            failed,
            command.DryRun,
            errors));
    }
}
