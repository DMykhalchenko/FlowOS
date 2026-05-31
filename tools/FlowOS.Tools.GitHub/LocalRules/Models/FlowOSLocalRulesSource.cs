namespace FlowOS.Tools.GitHub.LocalRules.Models;

public sealed record FlowOSLocalRulesSource
{
    public IReadOnlyList<FlowOSIssueTemplateDefinition> IssueTemplates { get; init; } = Array.Empty<FlowOSIssueTemplateDefinition>();
    public FlowOSPullRequestTemplateDefinition? PullRequestTemplate { get; init; }
    public FlowOSBacklogMap? BacklogMap { get; init; }
    public FlowOSLabelTaxonomy? LabelTaxonomy { get; init; }
    public FlowOSMilestoneRoadmap? MilestoneRoadmap { get; init; }
    public FlowOSProjectFieldMap? ProjectFieldMap { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> Errors { get; init; } = Array.Empty<string>();
    public bool IsValid => Errors.Count == 0;
}
