namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>A deploy environment resolved to its compose file, default image tag, and health URL.</summary>
public sealed record DeployTarget(string Name, string ComposeFile, string DefaultImageTag, string HealthUrl)
{
    public const string DefaultHealthUrl = "http://127.0.0.1:8080/health/ready";

    /// <summary>Resolves a `--env` value. Returns null for an unknown environment.</summary>
    public static DeployTarget? Resolve(string? env)
        => env?.Trim().ToLowerInvariant() switch
        {
            "local" => new DeployTarget("local", "compose.yaml", "flowos-web:local-smoke", DefaultHealthUrl),
            "staging" => new DeployTarget("staging", "compose.staging.yaml", "flowos-web:dev", DefaultHealthUrl),
            "production" or "prod" => new DeployTarget("production", "compose.prod.yaml", "flowos-web:latest", DefaultHealthUrl),
            _ => null,
        };
}
