namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubIssueDetails(
    int Number,
    GitHubNodeId NodeId,
    string Title,
    string Body,
    string State,
    IReadOnlyList<GitHubLabelInfo> Labels,
    GitHubMilestoneInfo? Milestone,
    IReadOnlyList<string> Assignees,
    GitHubRepositoryRef Repository,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Author,
    IReadOnlyList<GitHubProjectItemInfo> ProjectItems,
    int? NativeParentNumber = null)
{
    public IEnumerable<string> LabelNames => Labels.Select(l => l.Name);
}
