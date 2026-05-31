using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.LocalRules.Models;

namespace FlowOS.Tools.GitHub.LocalRules;

public interface IFlowOSLocalRulesReader
{
    Task<Result<FlowOSLocalRulesSource>> ReadAsync(LocalRulesReaderOptions options, CancellationToken cancellationToken);
}

public interface IFlowOSBacklogMapReader
{
    Task<Result<FlowOSBacklogMap>> ReadAsync(string filePath, CancellationToken cancellationToken);
}

public interface IFlowOSLabelTaxonomyReader
{
    Task<Result<FlowOSLabelTaxonomy>> ReadAsync(string filePath, CancellationToken cancellationToken);
}

public interface IFlowOSMilestoneRoadmapReader
{
    Task<Result<FlowOSMilestoneRoadmap>> ReadAsync(string filePath, CancellationToken cancellationToken);
}

public interface IFlowOSProjectFieldMapReader
{
    Task<Result<FlowOSProjectFieldMap>> ReadAsync(string filePath, CancellationToken cancellationToken);
}

public sealed record LocalRulesReaderOptions
{
    public string IssueTemplatesDirectory { get; init; } = ".github/ISSUE_TEMPLATE";
    public string PullRequestTemplatePath { get; init; } = ".github/pull_request_template.md";
    public string BacklogMapPath { get; init; } = "scripts/github/backlog-map.flowos.json";
    public string? LabelTaxonomyPath { get; init; } = "scripts/github/label-taxonomy.flowos.json";
    public string? MilestoneRoadmapPath { get; init; } = "scripts/github/milestones.flowos.json";
    public string? ProjectFieldMapPath { get; init; } = "scripts/github/project-fields.flowos.json";
}
