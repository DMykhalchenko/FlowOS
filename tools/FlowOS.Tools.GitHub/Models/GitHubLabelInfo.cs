namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubLabelInfo(string Name, string Color, string? Description, string? Id = null);
