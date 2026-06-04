using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Audit;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Pipeline;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.ProjectFields;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record SyncIssueCommand(
    GitHubRepositoryRef Repository,
    int IssueNumber,
    string ProjectTitle,
    AuditLogger? AuditLogger = null,
    bool SkipNeedsInfoAdd = false,
    string? ProjectNodeId = null,
    IReadOnlyDictionary<int, GitHubProjectItemInfo>? ProjectItemsByIssueNumber = null,
    string? ProjectLookupFailure = null,
    bool DryRun = false);

public sealed record SyncIssueReport(
    GitHubIssueDetails Issue,
    ProcessPipelineResult Pipeline);

public sealed class SyncIssueOperation
{
    private const string BacklogStatus = "Backlog";
    private const string BlockedStatus = "Blocked";
    private const string DoneStatus = "Done";
    private const string InProgressStatus = "In Progress";
    private const string InReviewStatus = "In Review";
    private const string ReadyStatus = "Ready";
    private const string StatusFieldName = "Status";

    private static readonly HashSet<string> SyncableFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Priority", "Domain", "Work Type", "Size", "Risk", "Status", "Readiness", "Owner Role", "Team",
        "Target Milestone", "Trace IDs",
    };

    // Target Milestone is always overwritten from the GitHub milestone — the milestone is
    // the canonical source and can change (e.g. carryover triage) without the field updating.
    private static readonly HashSet<string> AlwaysOverwriteFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "Target Milestone",
    };

    private readonly IGitHubIssueService _issueService;
    private readonly IGitHubProcessGuardService _processGuard;
    private readonly IGitHubProjectService _projectService;

    public SyncIssueOperation(
        IGitHubIssueService issueService,
        IGitHubProcessGuardService processGuard,
        IGitHubProjectService projectService)
    {
        _issueService = issueService;
        _processGuard = processGuard;
        _projectService = projectService;
    }

    public async Task<Result<SyncIssueReport>> ExecuteAsync(SyncIssueCommand command, CancellationToken cancellationToken)
    {
        var issueResult = await _issueService.GetIssueAsync(command.Repository, command.IssueNumber, cancellationToken).ConfigureAwait(false);
        if (issueResult.IsFailure)
            return Result<SyncIssueReport>.Failure(issueResult.Errors);

        var issue = issueResult.Value!;
        var pipeline = new ProcessPipeline();

        // --- metadata validation (ManualOnly: requires human authorship) ---
        var guardResult = await _processGuard.ValidateBodyFieldsOnlyAsync(issue, cancellationToken).ConfigureAwait(false);
        foreach (var v in guardResult.Violations)
        {
            pipeline.Add(v.Code, v.Message, ProcessFindingClass.ManualOnly, v.Field);
        }

        // --- auto-onboard issue into project if not already assigned (SafeToApply) ---
        var projectItem = command.ProjectItemsByIssueNumber is not null
                && command.ProjectItemsByIssueNumber.TryGetValue(issue.Number, out var knownProjectItem)
            ? knownProjectItem
            : issue.ProjectItems.FirstOrDefault(p =>
                p.ProjectTitle.Equals(command.ProjectTitle, StringComparison.OrdinalIgnoreCase));

        if (projectItem is null)
        {
            if (!string.IsNullOrWhiteSpace(command.ProjectLookupFailure))
            {
                pipeline.Add(
                    code: "ProjectLookupFailed",
                    message: $"Could not verify whether #{issue.Number} is already in project '{command.ProjectTitle}': {command.ProjectLookupFailure}. Skipped project onboarding to avoid duplicate or unauthorized project mutations.",
                    @class: ProcessFindingClass.ManualOnly,
                    field: "project");
            }
            else if (command.DryRun)
            {
                pipeline.Add(
                    code: "OnboardToProject",
                    message: $"Would add #{issue.Number} to project '{command.ProjectTitle}'.",
                    @class: ProcessFindingClass.SafeToApply,
                    field: "project");
            }
            else
            {
                var nodeId = command.ProjectNodeId is not null ? new GitHubNodeId(command.ProjectNodeId) : null;
                var project = new GitHubProjectRef(command.Repository.Owner, command.ProjectTitle, nodeId);
                var addResult = await _projectService.AddItemToProjectAsync(project, issue.NodeId, cancellationToken).ConfigureAwait(false);
                if (addResult.IsSuccess)
                {
                    projectItem = new GitHubProjectItemInfo(
                        addResult.Value!,
                        command.ProjectTitle,
                        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));

                    pipeline.Add(
                        code: "OnboardToProject",
                        message: $"Added #{issue.Number} to project '{command.ProjectTitle}'.",
                        @class: ProcessFindingClass.SafeToApply,
                        field: "project");
                }
                else
                {
                    pipeline.Add(
                        code: "OnboardToProjectFailed",
                        message: $"Could not add #{issue.Number} to project '{command.ProjectTitle}': {string.Join("; ", addResult.Errors)}",
                        @class: ProcessFindingClass.ManualOnly,
                        field: "project");
                }
            }
        }

        // --- label → project field sync (SafeToApply) ---
        if (projectItem is not null)
        {
            if ((!projectItem.FieldValues.TryGetValue(StatusFieldName, out var status)
                    || string.IsNullOrWhiteSpace(status)))
            {
                var capturedItemId = projectItem.ItemId;
                var boardStatus = InferBoardStatus(issue);

                pipeline.Add(
                    code: "SyncField_Status",
                    message: $"Set '{StatusFieldName}' = '{boardStatus}' for issue with empty project status.",
                    @class: ProcessFindingClass.SafeToApply,
                    field: StatusFieldName,
                    fix: $"flowos-github project fields apply --field {StatusFieldName} --value {boardStatus}",
                    autoFix: ct => _projectService.SetProjectFieldValueAsync(capturedItemId, StatusFieldName, boardStatus, ct).AsVoid());
            }

            var inferred = IssueFieldValueInferrer.Infer(
                issue.LabelNames.ToList(), issue.Milestone?.Title, issue.Body);

            foreach (var (fieldName, fieldValue) in inferred)
            {
                if (!SyncableFields.Contains(fieldName))
                    continue;

                var alreadySet = projectItem.FieldValues.TryGetValue(fieldName, out var existing) && !string.IsNullOrEmpty(existing);
                if (alreadySet && existing!.Equals(fieldValue, StringComparison.OrdinalIgnoreCase))
                    continue; // already correct
                if (alreadySet && !AlwaysOverwriteFields.Contains(fieldName))
                    continue; // non-empty, not an always-overwrite field — skip

                var capturedItemId = projectItem.ItemId;
                var capturedFieldName = fieldName;
                var capturedFieldValue = fieldValue;

                pipeline.Add(
                    code: $"SyncField_{fieldName.Replace(" ", "")}",
                    message: $"Set '{fieldName}' = '{fieldValue}' from issue metadata.",
                    @class: ProcessFindingClass.SafeToApply,
                    field: fieldName,
                    fix: $"flowos-github project fields apply --field {fieldName} --value {fieldValue}",
                    autoFix: ct => _projectService.SetProjectFieldValueAsync(capturedItemId, capturedFieldName, capturedFieldValue, ct).AsVoid());
            }
        }

        // --- status:needs-info management (SafeToApply) ---
        var hasNeedsInfo = issue.LabelNames.Any(l => l.Equals("status:needs-info", StringComparison.OrdinalIgnoreCase));
        var hasManualFindings = guardResult.Violations.Count > 0;

        if (!hasManualFindings && hasNeedsInfo)
        {
            pipeline.Add(
                code: "RemoveNeedsInfo",
                message: "Removed 'status:needs-info' — all required fields are now present.",
                @class: ProcessFindingClass.SafeToApply,
                field: "labels",
                autoFix: ct => _issueService.RemoveLabelFromIssueAsync(command.Repository, issue.Number, "status:needs-info", ct).AsVoid());
        }
        else if (hasManualFindings && !hasNeedsInfo && !command.SkipNeedsInfoAdd)
        {
            // Only add status:needs-info on issue creation, not on every edit,
            // to avoid re-labelling issues that authors are actively updating.
            pipeline.Add(
                code: "AddNeedsInfo",
                message: "Added 'status:needs-info' — required fields are missing.",
                @class: ProcessFindingClass.SafeToApply,
                field: "labels",
                autoFix: ct => _issueService.AddLabelsAsync(command.Repository, issue.NodeId, ["status:needs-info"], ct).AsVoid());
        }

        var pipelineResult = await pipeline.RunAsync(cancellationToken, command.DryRun).ConfigureAwait(false);

        if (command.AuditLogger is not null)
        {
            await command.AuditLogger.LogAppliedAsync(
                "issue sync", $"#{issue.Number}", pipelineResult.Applied, cancellationToken).ConfigureAwait(false);
        }

        return Result<SyncIssueReport>.Success(new SyncIssueReport(issue, pipelineResult));
    }

    private static string InferBoardStatus(GitHubIssueDetails issue)
    {
        if (issue.State.Equals("CLOSED", StringComparison.OrdinalIgnoreCase))
            return DoneStatus;

        if (issue.LabelNames.Any(l => l.Equals("status:blocked", StringComparison.OrdinalIgnoreCase)))
            return BlockedStatus;
        if (issue.LabelNames.Any(l => l.Equals("status:in-review", StringComparison.OrdinalIgnoreCase)))
            return InReviewStatus;
        if (issue.LabelNames.Any(l => l.Equals("status:in-progress", StringComparison.OrdinalIgnoreCase)))
            return InProgressStatus;
        if (issue.LabelNames.Any(l => l.Equals("status:ready", StringComparison.OrdinalIgnoreCase)))
            return ReadyStatus;

        return BacklogStatus;
    }
}

file static class ResultExtensions
{
    public static async Task AsVoid(this Task<Result> task) => await task.ConfigureAwait(false);
    public static async Task AsVoid<T>(this Task<Result<T>> task) => await task.ConfigureAwait(false);
}
