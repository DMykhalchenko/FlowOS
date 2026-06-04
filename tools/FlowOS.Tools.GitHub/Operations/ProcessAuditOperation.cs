using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules;
using FlowOS.Tools.GitHub.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record ProcessAuditParams(
    GitHubRepositoryRef Repository,
    LocalRulesReaderOptions LocalRulesOptions,
    string? ProjectTitle,
    string? ProjectFieldMapPath,
    string OutputDirectory);

public sealed class ProcessAuditOperation
{
    private readonly BacklogNormalizeOperation _backlogNormalize;
    private readonly DetectProjectFieldDriftOperation _fieldDetect;
    private readonly PlanProjectFieldDriftOperation _fieldPlan;

    public ProcessAuditOperation(
        BacklogNormalizeOperation backlogNormalize,
        DetectProjectFieldDriftOperation fieldDetect,
        PlanProjectFieldDriftOperation fieldPlan)
    {
        _backlogNormalize = backlogNormalize;
        _fieldDetect = fieldDetect;
        _fieldPlan = fieldPlan;
    }

    public async Task<Result<ProcessAuditReport>> ExecuteAsync(
        ProcessAuditParams command, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        // Step 1: Backlog normalization (always report-only in audit mode).
        var backlogResult = await _backlogNormalize.ExecuteAsync(
            new BacklogNormalizeParams(
                command.Repository,
                command.LocalRulesOptions,
                command.ProjectTitle,
                Path.Combine(command.OutputDirectory, "backlog-normalization")),
            cancellationToken).ConfigureAwait(false);

        if (backlogResult.IsFailure)
            return Result<ProcessAuditReport>.Failure(backlogResult.Errors);

        var backlogReport = backlogResult.Value!;
        warnings.AddRange(backlogReport.Warnings);

        // Step 2: Project field drift detection (optional — skipped gracefully when project title is absent).
        ProjectFields.Models.ProjectFieldDriftReport? fieldDriftReport = null;
        ProjectFields.Models.ProjectFieldDriftPlan? fieldPlan = null;

        if (!string.IsNullOrWhiteSpace(command.ProjectTitle))
        {
            var fieldDetectResult = await _fieldDetect.ExecuteAsync(
                new DetectProjectFieldDriftCommand(
                    command.Repository,
                    command.ProjectTitle,
                    command.ProjectFieldMapPath),
                cancellationToken).ConfigureAwait(false);

            if (fieldDetectResult.IsFailure)
            {
                warnings.Add("Project field drift detection failed (field plan skipped): " +
                    string.Join("; ", fieldDetectResult.Errors));
            }
            else
            {
                fieldDriftReport = fieldDetectResult.Value!;
                warnings.AddRange(fieldDriftReport.Warnings);

                // Step 3: Project field plan.
                var fieldPlanResult = await _fieldPlan.ExecuteAsync(
                    new PlanProjectFieldDriftCommand(fieldDriftReport),
                    cancellationToken).ConfigureAwait(false);

                if (fieldPlanResult.IsSuccess)
                    fieldPlan = fieldPlanResult.Value;
                else
                    warnings.Add("Project field plan failed: " + string.Join("; ", fieldPlanResult.Errors));
            }
        }
        else
        {
            warnings.Add("Project title not configured — project field drift detection skipped.");
        }

        var report = new ProcessAuditReport
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            Owner = command.Repository.Owner,
            Repository = command.Repository.Name,
            BacklogReport = backlogReport,
            FieldDriftReport = fieldDriftReport,
            FieldPlan = fieldPlan,
            Warnings = warnings,
        };

        return Result<ProcessAuditReport>.Success(report);
    }
}
