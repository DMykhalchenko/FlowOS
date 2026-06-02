using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Audit;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Pipeline;
using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record SyncIssueCommand(
    GitHubRepositoryRef Repository,
    int IssueNumber,
    string ProjectTitle,
    AuditLogger? AuditLogger = null);

public sealed record SyncIssueReport(
    GitHubIssueDetails Issue,
    ProcessPipelineResult Pipeline);

public sealed class SyncIssueOperation
{
    private static readonly IReadOnlyDictionary<string, string> LabelPrefixToField = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["priority:"] = "Priority",
        ["domain:"] = "Domain",
        ["type:"] = "Work Type",
        ["size:"] = "Size",
    };

    private static readonly IReadOnlyDictionary<string, string> LabelValueMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // priority
        ["priority:p0"] = "P0",
        ["priority:p1"] = "P1",
        ["priority:p2"] = "P2",
        ["priority:p3"] = "P3",
        // type
        ["type:epic"]    = "Epic",
        ["type:feature"] = "Feature",
        ["type:task"]    = "Task",
        ["type:bug"]     = "Bug",
        ["type:chore"]   = "Chore",
        // size
        ["size:xs"] = "XS",
        ["size:s"]  = "S",
        ["size:m"]  = "M",
        ["size:l"]  = "L",
        ["size:xl"] = "XL",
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

        // --- label → project field sync (SafeToApply) ---
        var projectItem = issue.ProjectItems.FirstOrDefault(p =>
            p.ProjectTitle.Equals(command.ProjectTitle, StringComparison.OrdinalIgnoreCase));

        if (projectItem is not null)
        {
            foreach (var label in issue.LabelNames)
            {
                var prefix = LabelPrefixToField.Keys.FirstOrDefault(p => label.StartsWith(p, StringComparison.OrdinalIgnoreCase));
                if (prefix is null) continue;

                var fieldName = LabelPrefixToField[prefix];
                if (projectItem.FieldValues.TryGetValue(fieldName, out var existing) && !string.IsNullOrEmpty(existing))
                    continue; // already set

                if (!LabelValueMap.TryGetValue(label.ToLowerInvariant(), out var fieldValue))
                {
                    // domain labels: derive value from label suffix (e.g. domain:crm → Crm)
                    if (prefix.Equals("domain:", StringComparison.OrdinalIgnoreCase))
                    {
                        var suffix = label.Substring(prefix.Length);
                        fieldValue = char.ToUpperInvariant(suffix[0]) + suffix.Substring(1);
                    }
                    else continue;
                }

                var capturedItemId = projectItem.ItemId;
                var capturedFieldName = fieldName;
                var capturedFieldValue = fieldValue;
                var capturedLabel = label;

                pipeline.Add(
                    code: $"SyncField_{fieldName.Replace(" ", "")}",
                    message: $"Set '{fieldName}' = '{fieldValue}' from label '{capturedLabel}'.",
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
        else if (hasManualFindings && !hasNeedsInfo)
        {
            pipeline.Add(
                code: "AddNeedsInfo",
                message: "Added 'status:needs-info' — required fields are missing.",
                @class: ProcessFindingClass.SafeToApply,
                field: "labels",
                autoFix: ct => _issueService.AddLabelsAsync(command.Repository, issue.NodeId, ["status:needs-info"], ct).AsVoid());
        }

        var pipelineResult = await pipeline.RunAsync(cancellationToken).ConfigureAwait(false);

        if (command.AuditLogger is not null)
        {
            await command.AuditLogger.LogAppliedAsync(
                "issue sync", $"#{issue.Number}", pipelineResult.Applied, cancellationToken).ConfigureAwait(false);
        }

        return Result<SyncIssueReport>.Success(new SyncIssueReport(issue, pipelineResult));
    }
}

file static class ResultExtensions
{
    public static async Task AsVoid(this Task<Result> task) => await task.ConfigureAwait(false);
    public static async Task AsVoid<T>(this Task<Result<T>> task) => await task.ConfigureAwait(false);
}
