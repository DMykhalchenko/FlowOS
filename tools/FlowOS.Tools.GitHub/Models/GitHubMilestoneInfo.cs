namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubMilestoneInfo(string Title, string? Description, string State, DateTimeOffset? DueOn, string? Id = null);
