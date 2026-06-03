namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubIssueComment(long Id, string Author, string Body, DateTimeOffset CreatedAt);
