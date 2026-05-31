using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;
using FlowOS.Tools.GitHub.Repair.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record BacklogNormalizeParams(
    GitHubRepositoryRef Repository,
    LocalRulesReaderOptions LocalRulesOptions,
    string? ProjectTitle,
    string OutputDirectory);

public sealed class BacklogNormalizeOperation
{
    private readonly DetectBacklogDriftOperation _driftDetect;
    private readonly PlanDriftApplyOperation _driftPlan;
    private readonly RepairRelationPlanOperation _relationRepair;

    public BacklogNormalizeOperation(
        DetectBacklogDriftOperation driftDetect,
        PlanDriftApplyOperation driftPlan,
        RepairRelationPlanOperation relationRepair)
    {
        _driftDetect = driftDetect;
        _driftPlan = driftPlan;
        _relationRepair = relationRepair;
    }

    public async Task<Result<BacklogNormalizeReport>> ExecuteAsync(BacklogNormalizeParams command, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        // Step 1: Drift detection (includes state export)
        var driftResult = await _driftDetect.ExecuteAsync(
            new DetectBacklogDriftCommand(command.Repository, command.LocalRulesOptions, command.ProjectTitle, null, null),
            cancellationToken).ConfigureAwait(false);

        if (driftResult.IsFailure)
        {
            return Result<BacklogNormalizeReport>.Failure(driftResult.Errors);
        }

        var driftReport = driftResult.Value!;
        warnings.AddRange(driftReport.Warnings);

        // Step 2: Drift apply plan
        var driftPlanResult = await _driftPlan.ExecuteAsync(
            new PlanDriftApplyCommand(driftReport, null),
            cancellationToken).ConfigureAwait(false);

        var driftPlan = driftPlanResult.IsSuccess ? driftPlanResult.Value : null;

        // Step 3: Relation repair plan
        var repairResult = await _relationRepair.ExecuteAsync(
            new RepairRelationPlanCommand(command.Repository, command.LocalRulesOptions.BacklogMapPath),
            cancellationToken).ConfigureAwait(false);

        var repairPlan = repairResult.IsSuccess ? repairResult.Value : null;
        if (repairResult.IsFailure)
        {
            warnings.Add("Relation repair plan could not be generated: " + string.Join("; ", repairResult.Errors));
        }
        else
        {
            warnings.AddRange(repairPlan!.Warnings);
        }

        var report = new BacklogNormalizeReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            DriftReport = driftReport,
            DriftApplyPlan = driftPlan,
            RelationRepairPlan = repairPlan,
            Warnings = warnings,
        };

        return Result<BacklogNormalizeReport>.Success(report);
    }
}
