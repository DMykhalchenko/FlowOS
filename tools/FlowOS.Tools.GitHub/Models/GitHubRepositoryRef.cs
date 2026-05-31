namespace FlowOS.Tools.GitHub.Models;

public sealed record GitHubRepositoryRef(string Owner, string Name)
{
    public string FullName => $"{Owner}/{Name}";
}
