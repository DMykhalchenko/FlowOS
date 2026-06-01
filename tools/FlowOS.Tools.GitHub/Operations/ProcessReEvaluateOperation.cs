using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ProcessReEvaluateParams(GitHubRepositoryRef Repository, bool Apply, bool DryRun);

public sealed record ProcessReEvaluateReport(
    int TotalEvaluated,
    IReadOnlyList<(int IssueNumber, string Title)> FalsePositives,
    IReadOnlyList<(int IssueNumber, string Title, IReadOnlyList<FlowOSProcessViolation> Violations)> GenuineGaps,
    int LabelRemovedCount,
    bool DryRun);

public sealed class ProcessReEvaluateOperation
{
    private const string NeedsInfoLabel = "status:needs-info";

    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubProcessGuardService _processGuard;

    public ProcessReEvaluateOperation(IGitHubIssueService issueService, IGitHubProcessGuardService processGuard)
    {
        _issueService = issueService;
        _processGuard = processGuard;
    }

    public async Task<Result<ProcessReEvaluateReport>> ExecuteAsync(ProcessReEvaluateParams command, CancellationToken cancellationToken)
    {
        var listResult = await _issueService.ListOpenIssuesByLabelAsync(command.Repository, NeedsInfoLabel, cancellationToken).ConfigureAwait(false);
        if (listResult.IsFailure)
            return Result<ProcessReEvaluateReport>.Failure(listResult.Errors);

        var falsePositives = new List<(int, string)>();
        var genuineGaps = new List<(int, string, IReadOnlyList<FlowOSProcessViolation>)>();
        var removedCount = 0;

        foreach (var issue in listResult.Value!)
        {
            var result = await _processGuard.ValidateBodyFieldsOnlyAsync(issue, cancellationToken).ConfigureAwait(false);
            if (result.IsSuccess)
            {
                falsePositives.Add((issue.Number, issue.Title));
                if (command.Apply && !command.DryRun)
                {
                    var removeResult = await _issueService.RemoveLabelFromIssueAsync(command.Repository, issue.Number, NeedsInfoLabel, cancellationToken).ConfigureAwait(false);
                    if (removeResult.IsSuccess)
                        removedCount++;
                }
            }
            else
            {
                genuineGaps.Add((issue.Number, issue.Title, result.Violations));
            }
        }

        return Result<ProcessReEvaluateReport>.Success(new ProcessReEvaluateReport(
            listResult.Value!.Count,
            falsePositives,
            genuineGaps,
            removedCount,
            command.DryRun));
    }
}
