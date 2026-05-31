namespace FlowOS.Tools.GitHub.Configuration;

public sealed record GitHubRepositoryOptions
{
    public string? Owner { get; init; }
    public string? Name { get; init; }
}
