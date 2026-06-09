namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// A deploy environment resolved to its compose file, default image tag, and health URL.
/// <see cref="PullsFromRegistry"/> is true for the registry-backed environments (staging/production),
/// false for local — which builds from source via <c>compose.yaml</c>'s <c>build:</c> directive.
/// </summary>
public sealed record DeployTarget(
    string Name, string ComposeFile, string DefaultImageTag, string HealthUrl, bool PullsFromRegistry)
{
    public const string DefaultHealthUrl = "http://127.0.0.1:8080/health/ready";

    /// <summary>Resolves a `--env` value. Returns null for an unknown environment.</summary>
    public static DeployTarget? Resolve(string? env)
        => env?.Trim().ToLowerInvariant() switch
        {
            // local builds and runs from source via compose.yaml; staging/production pull the single
            // GHCR package (ADR-0008 §3) — same package, distinguished by tag (or digest at run time).
            "local" => new DeployTarget("local", "compose.yaml", "flowos-web:local-smoke", DefaultHealthUrl, PullsFromRegistry: false),
            "staging" => new DeployTarget("staging", "compose.staging.yaml", GhcrImage.WithTag("dev"), DefaultHealthUrl, PullsFromRegistry: true),
            "production" or "prod" => new DeployTarget("production", "compose.prod.yaml", GhcrImage.WithTag("latest"), DefaultHealthUrl, PullsFromRegistry: true),
            _ => null,
        };
}
