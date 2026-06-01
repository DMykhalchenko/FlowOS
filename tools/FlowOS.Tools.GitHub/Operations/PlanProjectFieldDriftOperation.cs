using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.ProjectFields.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record PlanProjectFieldDriftCommand(ProjectFieldDriftReport DriftReport);

public sealed class PlanProjectFieldDriftOperation
{
    public Task<Result<ProjectFieldDriftPlan>> ExecuteAsync(
        PlanProjectFieldDriftCommand command, CancellationToken cancellationToken)
    {
        var actions = command.DriftReport.Findings
            .Select(Classify)
            .OrderBy(a => a.IssueNumber)
            .ThenBy(a => a.FieldName)
            .ToArray();

        var plan = new ProjectFieldDriftPlan
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            ProjectTitle = command.DriftReport.ProjectTitle,
            Actions = actions,
        };

        return Task.FromResult(Result<ProjectFieldDriftPlan>.Success(plan));
    }

    private static ProjectFieldDriftAction Classify(ProjectFieldDriftFinding finding)
    {
        var (classification, reason) = finding.FindingType switch
        {
            ProjectFieldFindingType.Missing =>
                (ProjectFieldActionClassification.SafeToApply,
                 "Field is empty and expected value can be inferred from issue metadata."),
            ProjectFieldFindingType.Mismatch =>
                (ProjectFieldActionClassification.RequiresConfirmation,
                 "Field has an existing value that differs from the inferred value — human review required before overwriting."),
            ProjectFieldFindingType.Unsupported =>
                (ProjectFieldActionClassification.ManualOnly,
                 "Field type is not supported in Phase 1. Set manually in GitHub UI."),
            _ => (ProjectFieldActionClassification.ManualOnly, "Unrecognized finding type."),
        };

        return new ProjectFieldDriftAction
        {
            IssueNumber = finding.IssueNumber,
            FieldName = finding.FieldName,
            FindingType = finding.FindingType,
            Classification = classification,
            ExpectedValue = finding.ExpectedValue,
            ActualValue = finding.ActualValue,
            Description = finding.Message,
            ClassificationReason = reason,
        };
    }
}
