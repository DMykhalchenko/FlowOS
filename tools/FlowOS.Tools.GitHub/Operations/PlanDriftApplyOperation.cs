using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Drift.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record PlanDriftApplyCommand(
    FlowOSDriftReport DriftReport,
    string? OutputPath);

public sealed class PlanDriftApplyOperation
{
    public Task<Result<FlowOSDriftApplyPlan>> ExecuteAsync(PlanDriftApplyCommand command, CancellationToken cancellationToken)
    {
        var actions = command.DriftReport.Findings
            .Select(ClassifyFinding)
            .ToArray();

        var plan = new FlowOSDriftApplyPlan
        {
            GeneratedAt = DateTime.UtcNow.ToString("o"),
            SourceDriftReportPath = string.Empty,
            Actions = actions,
        };

        return Task.FromResult(Result<FlowOSDriftApplyPlan>.Success(plan));
    }

    private static FlowOSDriftApplyAction ClassifyFinding(FlowOSDriftFinding finding)
    {
        var (classification, reason) = Classify(finding);

        return new FlowOSDriftApplyAction
        {
            Category = finding.Category,
            Classification = classification,
            Description = finding.Message,
            IssueNumber = finding.IssueNumber,
            Field = finding.Field,
            ExpectedValue = finding.Evidence?.ExpectedValue,
            ClassificationReason = reason,
        };
    }

    private static (FlowOSDriftApplyClassification, string) Classify(FlowOSDriftFinding finding)
    {
        return finding.Category switch
        {
            FlowOSDriftCategory.LabelMissing when finding.Evidence?.SourceFile is not null =>
                (FlowOSDriftApplyClassification.SafeToApply, "Label is explicitly defined in taxonomy with known name, color, and description."),

            FlowOSDriftCategory.LabelColorMismatch when finding.Evidence?.SourceFile is not null =>
                (FlowOSDriftApplyClassification.SafeToApply, "Color is explicitly defined in taxonomy."),

            FlowOSDriftCategory.LabelDescriptionMismatch when finding.Evidence?.SourceFile is not null =>
                (FlowOSDriftApplyClassification.SafeToApply, "Description is explicitly defined in taxonomy."),

            FlowOSDriftCategory.MilestoneMissing when finding.Evidence?.SourceFile is not null =>
                (FlowOSDriftApplyClassification.SafeToApply, "Milestone title is defined in roadmap configuration."),

            FlowOSDriftCategory.IssueMissingProject =>
                (FlowOSDriftApplyClassification.SafeToApply, "Issue can be added to project from configured project title."),

            FlowOSDriftCategory.ParentRelationMissing when !HasConflictNote(finding) =>
                (FlowOSDriftApplyClassification.SafeToApply, "Parent relation is in backlog-map with no conflict."),

            FlowOSDriftCategory.ParentRelationConflict =>
                (FlowOSDriftApplyClassification.ManualOnly, "Conflicting parent relation requires manual resolution to avoid overwriting existing hierarchy."),

            FlowOSDriftCategory.ParentRelationCoveredByBodyMirror =>
                (FlowOSDriftApplyClassification.Unsupported, "Body-mirror relation is already present and covers the expected parent. No action required unless owner chooses to add native sub-issue evidence."),

            FlowOSDriftCategory.TraceabilityIncomplete =>
                (FlowOSDriftApplyClassification.ManualOnly, "Trace IDs must be assigned by a human who understands the traceability matrix."),

            FlowOSDriftCategory.NoMilestoneJustificationStale =>
                (FlowOSDriftApplyClassification.ManualOnly, "Milestone justification staleness requires human review of business context."),

            FlowOSDriftCategory.MissingTypeLabel =>
                (FlowOSDriftApplyClassification.ManualOnly, "Issue type must be determined by a human reviewing the issue content."),

            FlowOSDriftCategory.MissingPriorityLabel =>
                (FlowOSDriftApplyClassification.RequiresConfirmation, "Priority can be suggested but requires confirmation before applying."),

            FlowOSDriftCategory.ProjectFieldMissing =>
                (FlowOSDriftApplyClassification.SafeToApply, "Project field is defined in project-fields.flowos.json."),

            FlowOSDriftCategory.ProjectFieldMismatch =>
                (FlowOSDriftApplyClassification.RequiresConfirmation, "Existing field value will be overwritten; requires confirmation."),

            FlowOSDriftCategory.MissingProjectFieldConfiguration =>
                (FlowOSDriftApplyClassification.Unsupported, "No local configuration available to auto-apply this finding."),

            _ => (FlowOSDriftApplyClassification.ManualOnly, "No safe automated action available for this finding category."),
        };
    }

    private static bool HasConflictNote(FlowOSDriftFinding finding)
        => finding.Category == FlowOSDriftCategory.ParentRelationConflict;
}
