using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Deploy;

/// <summary>
/// Regression guard for #4055: the DEC-030 A governance link on the trust weight config is a single
/// CODEOWNERS line — <c>config/trust/ @DMykhalchenko</c> — and nothing else enforces it.
/// <see cref="TrustWeightConfigPackagingGuardTests"/> guards that the config ships; this guards that
/// changing it still requires the governance approval DEC-030 promises. Deleting the line is silent
/// otherwise: no build, deploy, or packaging check depends on CODEOWNERS content.
/// </summary>
public sealed class TrustWeightConfigGovernanceGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // A path rule line: leading whitespace, the path pattern, whitespace, one-or-more @owner tokens.
    // Comments (leading '#') do not count as an active rule.
    private static readonly Regex OwnerLineRegex = new(@"^(?!\s*#)\s*(\S+)\s+((?:@\S+\s*)+)$", RegexOptions.Multiline);

    [Fact]
    public void Codeowners_GovernsTrustWeightConfig()
    {
        var content = File.ReadAllText(Path.Combine(RepoRoot, ".github", "CODEOWNERS"));

        Assert.True(
            HasActiveOwnerRuleForPath(content, "config/trust/"),
            "'.github/CODEOWNERS' must keep an active (non-comment) owner rule for 'config/trust/' — "
            + "this is the only enforcement of the DEC-030 A governance link on the trust weight config. "
            + "Deleting or commenting it out silently removes the required-review gate.");
    }

    // Proves the mechanism can answer "no" as well as "yes" (AGENTS.md → Evidence) — a regex that
    // always returns true would let this guard pass with the CODEOWNERS line deleted.
    [Theory]
    [InlineData("config/trust/                         @DMykhalchenko\n", true)]
    [InlineData("config/trust/ @a @b\n", true)]
    [InlineData("# config/trust/                       @DMykhalchenko\n", false)]
    [InlineData("docs/product/trust-economy.md         @DMykhalchenko\n", false)]
    [InlineData("", false)]
    public void HasActiveOwnerRuleForPath_DistinguishesPresentCommentedAndAbsent(string content, bool expected)
    {
        Assert.Equal(expected, HasActiveOwnerRuleForPath(content, "config/trust/"));
    }

    private static bool HasActiveOwnerRuleForPath(string content, string path) =>
        OwnerLineRegex.Matches(content).Any(m => m.Groups[1].Value == path);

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
