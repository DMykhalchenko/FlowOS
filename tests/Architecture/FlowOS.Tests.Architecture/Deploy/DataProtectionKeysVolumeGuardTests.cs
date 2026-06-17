namespace FlowOS.Tests.Architecture.Deploy;

/// <summary>
/// Guards #1228: the web container persists its ASP.NET DataProtection key ring to
/// <c>/var/flowos/dp-keys</c> (<c>DataProtection:KeyPath</c>). A deployed stack MUST mount a
/// volume there, or every redeploy regenerates the key ring and antiforgery tokens + auth cookies
/// can no longer be decrypted. This fails if a registry-backed compose stack drops that mount.
/// </summary>
public sealed class DataProtectionKeysVolumeGuardTests
{
    [Theory]
    [InlineData("compose.staging.yaml")]
    [InlineData("compose.prod.yaml")]
    public void WebService_MountsDataProtectionKeyVolume(string composeFile)
    {
        var path = Path.Combine(FindRepoRoot(), composeFile);
        var content = File.ReadAllText(path);

        Assert.Contains(":/var/flowos/dp-keys", content, StringComparison.Ordinal);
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
