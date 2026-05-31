using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Operations;
using Xunit;

namespace FlowOS.Tools.GitHub.Tests.Drift;

public sealed class DriftApplyPlanTests
{
    private static FlowOSDriftReport ReportWithFindings(params FlowOSDriftFinding[] findings) =>
        new()
        {
            GeneratedAt = "2026-05-31T00:00:00Z",
            Owner = "org",
            Repository = "repo",
            Findings = findings,
        };

    [Fact]
    public async Task PlanDriftApply_ClassifiesLabelMissingWithTaxonomy_AsSafeToApply()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.LabelMissing,
            Severity = FlowOSDriftSeverity.Error,
            Message = "Label 'type:task' missing.",
            Evidence = new FlowOSDriftEvidence { SourceFile = "scripts/github/label-taxonomy.flowos.json" },
            RecommendedAction = FlowOSDriftRecommendedAction.CreateLabel,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.SafeToApply, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_ClassifiesMissingTypeLabel_AsManualOnly()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.MissingTypeLabel,
            Severity = FlowOSDriftSeverity.Error,
            Message = "Issue #1 has no type label.",
            IssueNumber = 1,
            RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.ManualOnly, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_ClassifiesMissingPriorityLabel_AsRequiresConfirmation()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.MissingPriorityLabel,
            Severity = FlowOSDriftSeverity.Warning,
            Message = "Issue #2 has no priority label.",
            IssueNumber = 2,
            RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.RequiresConfirmation, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_ClassifiesParentRelationMissing_AsSafeToApply_WhenNoConflict()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.ParentRelationMissing,
            Severity = FlowOSDriftSeverity.Error,
            Message = "Issue #5 missing parent relation to #3.",
            IssueNumber = 5,
            Evidence = new FlowOSDriftEvidence { SourceFile = "scripts/github/backlog-map.flowos.json" },
            RecommendedAction = FlowOSDriftRecommendedAction.AddParentRelation,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.SafeToApply, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_ClassifiesParentRelationConflict_AsManualOnly()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.ParentRelationConflict,
            Severity = FlowOSDriftSeverity.ManualVerificationRequired,
            Message = "Issue #5 has conflicting parent relations.",
            IssueNumber = 5,
            RecommendedAction = FlowOSDriftRecommendedAction.ManualReview,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.ManualOnly, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_ClassifiesMissingProjectFieldConfig_AsUnsupported()
    {
        var finding = new FlowOSDriftFinding
        {
            Category = FlowOSDriftCategory.MissingProjectFieldConfiguration,
            Severity = FlowOSDriftSeverity.Warning,
            Message = "No label taxonomy configured.",
            RecommendedAction = FlowOSDriftRecommendedAction.None,
        };

        var plan = await RunPlan(finding);

        Assert.Single(plan.Actions);
        Assert.Equal(FlowOSDriftApplyClassification.Unsupported, plan.Actions[0].Classification);
    }

    [Fact]
    public async Task PlanDriftApply_CountsClassificationsCorrectly()
    {
        var findings = new[]
        {
            new FlowOSDriftFinding { Category = FlowOSDriftCategory.LabelMissing, Evidence = new FlowOSDriftEvidence { SourceFile = "taxonomy.json" }, RecommendedAction = FlowOSDriftRecommendedAction.CreateLabel },
            new FlowOSDriftFinding { Category = FlowOSDriftCategory.MissingTypeLabel, RecommendedAction = FlowOSDriftRecommendedAction.ManualReview },
            new FlowOSDriftFinding { Category = FlowOSDriftCategory.MissingPriorityLabel, RecommendedAction = FlowOSDriftRecommendedAction.ManualReview },
            new FlowOSDriftFinding { Category = FlowOSDriftCategory.MissingProjectFieldConfiguration, RecommendedAction = FlowOSDriftRecommendedAction.None },
        };

        var plan = await RunPlan(findings);

        Assert.Equal(1, plan.SafeToApplyCount);
        Assert.Equal(1, plan.RequiresConfirmationCount);
        Assert.Equal(1, plan.ManualOnlyCount);
        Assert.Equal(1, plan.UnsupportedCount);
    }

    private static async Task<FlowOSDriftApplyPlan> RunPlan(params FlowOSDriftFinding[] findings)
    {
        var operation = new PlanDriftApplyOperation();
        var result = await operation.ExecuteAsync(new PlanDriftApplyCommand(ReportWithFindings(findings), null), CancellationToken.None);
        Assert.True(result.IsSuccess);
        return result.Value!;
    }
}
