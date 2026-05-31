namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubPullRequestDetails(
    int Number,
    GitHubNodeId NodeId,
    string Title,
    string Body,
    string State,
    IReadOnlyList<GitHubLabelInfo> Labels,
    GitHubMilestoneInfo? Milestone,
    IReadOnlyList<GitHubRepositoryRef> ProjectAssignments,
    GitHubRepositoryRef Repository,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string? Author,
    IReadOnlyList<GitHubProjectItemInfo> ProjectItems,
    IReadOnlyList<GitHubIssueRef> ClosingIssues)
{
    public IEnumerable<string> LabelNames => Labels.Select(l => l.Name);
}
