namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubProjectRef(string Owner, string Title, GitHubNodeId? NodeId = null);
