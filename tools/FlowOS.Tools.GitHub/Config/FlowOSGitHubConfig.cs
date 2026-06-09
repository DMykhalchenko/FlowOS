namespace FlowOS.Tools.GitHub.Config;

public sealed class FlowOSGitHubConfig
{
    public RepositoryConfig Repository { get; init; } = new();
    public ProjectConfig Project { get; init; } = new();
    public PathsConfig Paths { get; init; } = new();
    public DaemonConfig Daemon { get; init; } = new();
    public OutputConfig Output { get; init; } = new();
}

public sealed class DaemonConfig
{
    public int PollIntervalSeconds { get; init; } = 300;
}

public sealed class OutputConfig
{
    /// <summary>
    /// Number of days to keep dated output files (e.g. github-state-2026-06-09.json).
    /// 0 = keep forever. Default: 14.
    /// </summary>
    public int RetentionDays { get; init; } = 14;
}

public sealed class RepositoryConfig
{
    public string Owner { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
}

public sealed class ProjectConfig
{
    public string Title { get; init; } = string.Empty;

    /// <summary>
    /// GitHub Projects v2 node ID (PVT_...). When set, project resolution via user.projectsV2
    /// is skipped. Required for GITHUB_TOKEN workflows, which cannot query user-level projects.
    /// </summary>
    public string? NodeId { get; init; }
}

public sealed class PathsConfig
{
    public string DocsRoot { get; init; } = "docs";
    public string IssueTemplates { get; init; } = ".github/ISSUE_TEMPLATE";
    public string PullRequestTemplate { get; init; } = ".github/pull_request_template.md";
    public string BacklogMap { get; init; } = "scripts/github/backlog-map.flowos.json";
    public string OutputRoot { get; init; } = ".tmp/flowos";
    public string StateOutput { get; init; } = ".tmp/flowos/state/github-state.json";
    public string DriftOutput { get; init; } = ".tmp/flowos/drift/backlog-drift.md";
    public string DriftJsonOutput { get; init; } = ".tmp/flowos/drift/backlog-drift.json";
    public string DriftPlanOutput { get; init; } = ".tmp/flowos/drift/backlog-drift-apply-plan.md";
    public string NormalizeOutput { get; init; } = ".tmp/flowos/backlog-normalization";
    public string RelationRepairOutput { get; init; } = ".tmp/flowos/relations/relation-repair-plan.json";
    // Null means "use tool-embedded defaults". Set to a file path to override with an external JSON.
    public string? MilestoneRoadmap { get; init; }
    public string MilestoneNormalizeOutput { get; init; } = ".tmp/flowos/milestones";
    public string AuthCapabilityOutput { get; init; } = ".tmp/flowos/auth/capabilities";
    // Null means "use tool-embedded defaults". Set to a file path to override with an external JSON.
    public string? ProjectFieldMap { get; init; }
    public string ProjectFieldsDriftOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-drift.json";
    public string ProjectFieldsDriftMdOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-drift.md";
    public string ProjectFieldsPlanOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-plan.md";
    public string ProjectFieldsPlanJsonOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-plan.json";
    public string ProjectFieldsApplyMdOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-apply.md";
    public string ProjectFieldsApplyJsonOutput { get; init; } = ".tmp/flowos/project-fields/project-fields-apply.json";
}
