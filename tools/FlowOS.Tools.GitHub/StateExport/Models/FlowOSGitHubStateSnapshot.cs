namespace FlowOS.Tools.GitHub.StateExport.Models;

public sealed record FlowOSGitHubStateSnapshot
{
    public string ExportedAt { get; init; } = string.Empty;
    public string Owner { get; init; } = string.Empty;
    public string Repository { get; init; } = string.Empty;
    public string? ProjectTitle { get; init; }
    public IReadOnlyList<FlowOSGitHubIssueSnapshot> Issues { get; init; } = Array.Empty<FlowOSGitHubIssueSnapshot>();
    public IReadOnlyList<FlowOSGitHubLabelSnapshot> Labels { get; init; } = Array.Empty<FlowOSGitHubLabelSnapshot>();
    public IReadOnlyList<FlowOSGitHubMilestoneSnapshot> Milestones { get; init; } = Array.Empty<FlowOSGitHubMilestoneSnapshot>();
    public IReadOnlyList<FlowOSGitHubProjectItemSnapshot> ProjectItems { get; init; } = Array.Empty<FlowOSGitHubProjectItemSnapshot>();
    public IReadOnlyList<FlowOSGitHubRelationSnapshot> Relations { get; init; } = Array.Empty<FlowOSGitHubRelationSnapshot>();
    public IReadOnlyList<FlowOSGitHubPullRequestSnapshot> PullRequests { get; init; } = Array.Empty<FlowOSGitHubPullRequestSnapshot>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
    public bool LabelsComplete { get; init; }
}

public sealed record FlowOSGitHubIssueSnapshot
{
    public int Number { get; init; }
    public string Title { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public IReadOnlyList<string> Labels { get; init; } = Array.Empty<string>();
    public string? Milestone { get; init; }
    public bool HasProjectAssignment { get; init; }
    public string? NodeId { get; init; }
}

public sealed record FlowOSGitHubLabelSnapshot
{
    public string Name { get; init; } = string.Empty;
    public string Color { get; init; } = string.Empty;
    public string? Description { get; init; }
}

public sealed record FlowOSGitHubMilestoneSnapshot
{
    public string Title { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
}

public sealed record FlowOSGitHubProjectItemSnapshot
{
    public string ItemId { get; init; } = string.Empty;
    public string ContentType { get; init; } = string.Empty;
    public int IssueNumber { get; init; }
    public int? PullRequestNumber { get; init; }
    public string ProjectTitle { get; init; } = string.Empty;
    public IReadOnlyList<FlowOSGitHubProjectFieldSnapshot> Fields { get; init; } = Array.Empty<FlowOSGitHubProjectFieldSnapshot>();
}

public sealed record FlowOSGitHubProjectFieldSnapshot
{
    public string Name { get; init; } = string.Empty;
    public string? Value { get; init; }
}

public sealed record FlowOSGitHubRelationSnapshot
{
    public int ParentIssueNumber { get; init; }
    public int ChildIssueNumber { get; init; }
    public string RelationType { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
}

public sealed record FlowOSGitHubPullRequestSnapshot
{
    public int Number { get; init; }
    public string? NodeId { get; init; }
    public string Title { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string Body { get; init; } = string.Empty;
    public IReadOnlyList<string> Labels { get; init; } = Array.Empty<string>();
    public string? Milestone { get; init; }
    public bool HasProjectAssignment { get; init; }
    public IReadOnlyList<int> LinkedIssueNumbers { get; init; } = Array.Empty<int>();
}
