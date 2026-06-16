using FlowOS.Tools.GitHub.Abstraction;
using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Repair.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record RepairRelationPlanCommand(
    GitHubRepositoryRef Repository,
    string BacklogMapPath);

public sealed class RepairRelationPlanOperation
{
    private readonly IGitHubRelationService _relationService;
    private readonly IFlowOSBacklogMapReader _backlogMapReader;

    public RepairRelationPlanOperation(
        IGitHubRelationService relationService,
        IFlowOSBacklogMapReader backlogMapReader)
    {
        _relationService = relationService;
        _backlogMapReader = backlogMapReader;
    }

    public async Task<Result<RelationRepairPlan>> ExecuteAsync(RepairRelationPlanCommand command, CancellationToken cancellationToken)
    {
        var mapResult = await _backlogMapReader.ReadAsync(command.BacklogMapPath, cancellationToken).ConfigureAwait(false);
        if (mapResult.IsFailure)
        {
            return Result<RelationRepairPlan>.Failure(mapResult.Errors);
        }

        var (flatMap, mapWarnings) = FlattenBacklogMap(mapResult.Value!);

        var auditResult = await _relationService.AuditRelationsAsync(flatMap, command.Repository, GitHubRelationMode.AuditOnly, cancellationToken).ConfigureAwait(false);
        if (auditResult.IsFailure)
        {
            return Result<RelationRepairPlan>.Failure(auditResult.Errors);
        }

        var audit = auditResult.Value!;
        var allWarnings = new List<string>(mapWarnings);
        allWarnings.AddRange(audit.Warnings);

        var actions = audit.Relations
            .Select(r => ClassifyRelation(r))
            .OrderBy(a => a.ChildIssueNumber)
            .ToArray();

        var plan = new RelationRepairPlan
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            Actions = actions,
            Warnings = allWarnings,
        };

        return Result<RelationRepairPlan>.Success(plan);
    }

    private static RelationRepairAction ClassifyRelation(Models.GitHubIssueRelationInfo relation)
    {
        return relation.Status switch
        {
            RelationStatus.Present => new RelationRepairAction
            {
                ParentIssueNumber = relation.ParentIssueNumber,
                ChildIssueNumber = relation.ChildIssueNumber,
                Classification = RelationRepairClassification.AlreadyPresent,
                Reason = "Native sub-issue relation already present.",
                EvidenceSource = relation.EvidenceSource,
            },

            RelationStatus.Missing => new RelationRepairAction
            {
                ParentIssueNumber = relation.ParentIssueNumber,
                ChildIssueNumber = relation.ChildIssueNumber,
                Classification = RelationRepairClassification.SafeToApply,
                Reason = relation.EvidenceSource == RelationEvidenceSource.BodyMirror
                    ? "Parent relation mirrored in issue body but the native GitHub sub-issue relation is absent."
                    : "Parent relation is defined in backlog-map but the native GitHub sub-issue relation is absent.",
                EvidenceSource = relation.EvidenceSource,
                ProposedAddition = $"Native sub-issue: #{relation.ChildIssueNumber} -> parent #{relation.ParentIssueNumber}",
            },

            RelationStatus.Conflicting => new RelationRepairAction
            {
                ParentIssueNumber = relation.ParentIssueNumber,
                ChildIssueNumber = relation.ChildIssueNumber,
                Classification = RelationRepairClassification.ManualOnly,
                Reason = "Issue has a conflicting parent relation. Manual resolution required.",
                EvidenceSource = relation.EvidenceSource,
            },

            RelationStatus.ManualVerificationRequired => new RelationRepairAction
            {
                ParentIssueNumber = relation.ParentIssueNumber,
                ChildIssueNumber = relation.ChildIssueNumber,
                Classification = RelationRepairClassification.ManualOnly,
                Reason = "Parent relation points to a different repository. Manual verification required.",
                EvidenceSource = relation.EvidenceSource,
            },

            _ => new RelationRepairAction
            {
                ParentIssueNumber = relation.ParentIssueNumber,
                ChildIssueNumber = relation.ChildIssueNumber,
                Classification = RelationRepairClassification.SkippedNotFound,
                Reason = $"Unexpected relation status: {relation.Status}.",
                EvidenceSource = relation.EvidenceSource,
            },
        };
    }

    internal static (Dictionary<int, int> Map, List<string> Warnings) FlattenBacklogMap(LocalRules.Models.FlowOSBacklogMap map)
    {
        var result = new Dictionary<int, int>();
        var warnings = new List<string>();

        foreach (var group in map.Groups)
        {
            foreach (var relation in group.Relations)
            {
                foreach (var child in relation.Children)
                {
                    if (result.TryGetValue(child, out var existingParent) && existingParent != relation.Parent)
                    {
                        warnings.Add($"Child issue #{child} appears in multiple groups with different parents (#{existingParent} and #{relation.Parent}). Using #{relation.Parent} from group '{group.Name}'.");
                    }

                    result[child] = relation.Parent;
                }
            }
        }

        return (result, warnings);
    }
}
