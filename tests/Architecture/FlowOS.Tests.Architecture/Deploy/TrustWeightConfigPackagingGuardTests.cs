using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Deploy;

/// <summary>
/// Regression guard for #1125: the Web host packages the governed trust weights via
/// <c>&lt;Content Include="..\..\..\config\trust\weights.neutral-v1.json"&gt;</c> (DEC-030 A).
/// The Containerfile builds from a selective copy of the repo (<c>src/ tests/ tools/</c>), so it
/// must also copy <c>config/</c> into the build context — otherwise <c>dotnet publish</c> fails
/// with MSB3030 ("could not copy ... weights.neutral-v1.json ... not found") and blocks every deploy.
/// </summary>
public sealed class TrustWeightConfigPackagingGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    [Fact]
    public void GovernedTrustWeightsFile_Exists()
    {
        Assert.True(
            File.Exists(Path.Combine(RepoRoot, "config", "trust", "weights.neutral-v1.json")),
            "config/trust/weights.neutral-v1.json must exist — the Web host loads it at startup (DEC-030 A).");
    }

    [Fact]
    public void Containerfile_CopiesConfigIntoBuildContext()
    {
        var containerfile = File.ReadAllText(Path.Combine(RepoRoot, "Containerfile"));

        Assert.True(
            Regex.IsMatch(containerfile, @"(?m)^\s*COPY\s+config/"),
            "Containerfile must `COPY config/` so the Web csproj Content include of the trust weights "
            + "resolves during `dotnet publish`; otherwise the image build fails (MSB3030, #1125).");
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
