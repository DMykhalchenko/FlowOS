namespace FlowOS.Tools.GitHub.Configuration;

public sealed record GitHubAuthenticationOptions
{
    public string? Token { get; init; }
}
