using System.Text.RegularExpressions;
using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Pipeline;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ValidatePullRequestBodyCommand(
    GitHubRepositoryRef Repository,
    int PullRequestNumber,
    FlowOSPullRequestTemplateDefinition Template);

public sealed record ValidatePullRequestBodyReport(
    GitHubPullRequestDetails PullRequest,
    ProcessPipelineResult Pipeline);

public sealed class ValidatePullRequestBodyOperation
{
    private static readonly Regex IssueLinkPattern = new(
        @"(close[sd]?|fix(e[sd])?|resolve[sd]?)\s+#\d+|related:\s*#\d+|github\.com/[^\s]+/issues/\d+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly IGitHubPullRequestService _pullRequestService;

    public ValidatePullRequestBodyOperation(IGitHubPullRequestService pullRequestService)
    {
        _pullRequestService = pullRequestService;
    }

    public async Task<Result<ValidatePullRequestBodyReport>> ExecuteAsync(
        ValidatePullRequestBodyCommand command, CancellationToken cancellationToken)
    {
        var prResult = await _pullRequestService.GetPullRequestAsync(
            command.Repository, command.PullRequestNumber, cancellationToken).ConfigureAwait(false);

        if (prResult.IsFailure)
            return Result<ValidatePullRequestBodyReport>.Failure(prResult.Errors);

        var pr = prResult.Value!;
        var body = pr.Body ?? string.Empty;
        var pipeline = new ProcessPipeline();

        // Only required sections must appear — optional sections (marked <!-- Optional --> in template) are skipped.
        foreach (var section in command.Template.RequiredSections)
        {
            var header = $"## {section}";
            if (!body.Contains(header, StringComparison.OrdinalIgnoreCase))
            {
                pipeline.Add(
                    code: $"MissingSection_{section.Replace(" ", "").Replace("/", "")}",
                    message: $"PR body is missing required section: `{header}`.",
                    @class: ProcessFindingClass.ManualOnly,
                    field: "body",
                    fix: $"Add `{header}` section to the PR body.");
            }
        }

        // Trace IDs line must be present (content evidence, not metadata mirror).
        if (!body.Contains("Trace IDs:", StringComparison.OrdinalIgnoreCase))
        {
            pipeline.Add(
                code: "MissingTraceIds",
                message: "PR body is missing `Trace IDs:` in the Traceability section.",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Trace IDs: TRC-<id>` under ## Traceability.");
        }

        // Validation section must include the commands-run evidence line.
        if (!body.Contains("Commands run / reason not run:", StringComparison.OrdinalIgnoreCase))
        {
            pipeline.Add(
                code: "MissingCommandsRunLine",
                message: "PR body is missing `Commands run / reason not run:` in the Validation section.",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Commands run / reason not run:` under ## Validation and fill in the commands run or explain why none were run.");
        }

        // Linked issue reference is required.
        if (!IssueLinkPattern.IsMatch(body))
        {
            pipeline.Add(
                code: "MissingIssueLink",
                message: "PR body does not contain a linked issue reference (e.g. `Closes #123` or `Related: #123`).",
                @class: ProcessFindingClass.ManualOnly,
                field: "body",
                fix: "Add `Closes #N` or `Related: #N` under ## Related Issues.");
        }

        var pipelineResult = await pipeline.RunAsync(cancellationToken).ConfigureAwait(false);
        return Result<ValidatePullRequestBodyReport>.Success(new ValidatePullRequestBodyReport(pr, pipelineResult));
    }
}
