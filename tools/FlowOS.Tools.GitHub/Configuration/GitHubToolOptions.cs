namespace FlowOS.Tools.GitHub.Configuration;

public sealed record GitHubToolOptions
{
    public GitHubAuthenticationOptions Authentication { get; init; } = new();
    public GitHubRepositoryOptions Repository { get; init; } = new();
    public bool DryRun { get; init; }
    public bool AuditMode { get; init; }
    public string? OutputPath { get; init; }
    public string? ProjectTitle { get; init; }
    public string? TaxonomyPath { get; init; }
    public string? BacklogMapPath { get; init; }
}
