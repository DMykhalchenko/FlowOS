namespace FlowOS.Tests.Architecture.Deploy;

/// <summary>
/// Guards #1256: config keys the web app reads must be forwarded by the registry-backed compose
/// stacks, or they cannot be set via the host .env / SOPS and silently stay empty in staging/prod.
/// Covers the payment providers (LiqPay/Monobank) and Telegram/SEO settings that were previously
/// missing. Fails if a compose stack drops one of these <c>${VAR}</c> passthroughs.
/// </summary>
public sealed class ComposeConfigPassthroughGuardTests
{
    public static TheoryData<string, string> RequiredKeys() => new()
    {
        { "compose.staging.yaml", "LiqPay__PrivateKey" },
        { "compose.staging.yaml", "Monobank__Token" },
        { "compose.staging.yaml", "Telegram__WebhookBaseUrl" },
        { "compose.staging.yaml", "Seo__BaseUrl" },
        { "compose.prod.yaml", "LiqPay__PrivateKey" },
        { "compose.prod.yaml", "Monobank__Token" },
        { "compose.prod.yaml", "Telegram__WebhookBaseUrl" },
        { "compose.prod.yaml", "Seo__BaseUrl" },
    };

    [Theory]
    [MemberData(nameof(RequiredKeys))]
    public void WebService_ForwardsConfigKey(string composeFile, string key)
    {
        var content = File.ReadAllText(Path.Combine(FindRepoRoot(), composeFile));

        Assert.Contains($"{key}: ${{{key}", content, StringComparison.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;
            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
