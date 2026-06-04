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

    // Null means "use tool-embedded defaults". Set to a file path to override with an external JSON file.
    public string? LabelTaxonomyPath { get; init; }
    public string? MilestoneRoadmapPath { get; init; }
    public string? ProjectFieldMapPath { get; init; }
}
