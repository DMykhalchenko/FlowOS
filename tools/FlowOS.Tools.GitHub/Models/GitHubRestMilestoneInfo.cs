namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubRestMilestoneInfo(int Number, string Title, string? Description, string State, DateTimeOffset? DueOn);
