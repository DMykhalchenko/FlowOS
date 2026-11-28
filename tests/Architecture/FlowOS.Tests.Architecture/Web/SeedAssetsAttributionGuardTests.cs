using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #11638 — nine seed photos shipped for months with no publication rights: they predated
/// <c>ATTRIBUTION.md</c>, which said so in prose and nothing held it to the files. The demo seed publishes
/// these bytes on public pages, so every asset needs a row naming its licence and source.
///
/// The second half is the failure a rename leaves behind: <c>SeedImages.Read</c> answers <c>null</c> for an
/// absent file, so a seeder naming a file that is not there seeds the account without a face and says
/// nothing.
/// </summary>
public sealed class SeedAssetsAttributionGuardTests
{
    private const string Register = "ATTRIBUTION.md";

    // The one asset that is not stock: its row names who delivered it instead of a public licence.
    private const string StudioMark = "syntez-logo.png";

    private static readonly string SeedingDir =
        Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web", "Seeding");

    private static readonly string AssetsDir = Path.Combine(SeedingDir, "SeedAssets");

    private static readonly Regex Row = new(
        @"^\| (?<file>\S+\.\w+) \| (?<title>[^|]+) \| (?<creator>[^|]+) \| (?<licence>[^|]+) \| (?<source>[^|]+) \|",
        RegexOptions.Multiline | RegexOptions.Compiled);

    private static readonly Regex AssetName = new(
        @"""(?<file>[A-Za-z0-9_-]+\.(?:jpe?g|png|webp))""",
        RegexOptions.Compiled);

    private static List<Match> Rows() =>
        Row.Matches(File.ReadAllText(Path.Combine(AssetsDir, Register))).ToList();

    private static HashSet<string> Files() =>
        Directory.EnumerateFiles(AssetsDir)
            .Select(f => Path.GetFileName(f))
            .Where(f => f != Register)
            .ToHashSet(StringComparer.Ordinal);

    [Fact]
    public void EverySeedAsset_HasExactlyOneRow_AndEveryRowHasAFile()
    {
        var listed = Rows().Select(r => r.Groups["file"].Value).ToList();

        Assert.Equal(Files().Order(StringComparer.Ordinal), listed.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void EveryStockAsset_IsPublicDomain_WithASourceAddress()
    {
        var offenders = Rows()
            .Where(r => r.Groups["file"].Value != StudioMark)
            .Where(r => r.Groups["licence"].Value.Trim() is not ("CC0" or "PDM")
                || !r.Groups["source"].Value.Trim().StartsWith("https://", StringComparison.Ordinal))
            .Select(r => r.Value)
            .ToList();

        Assert.True(offenders.Count == 0,
            "A seed asset is published on public demo pages: it needs licence CC0 or PDM and the https "
            + "address the licence can be re-checked at (#11638). Offenders:"
            + Environment.NewLine + string.Join(Environment.NewLine, offenders));
    }

    [Fact]
    public void EveryAssetASeederNames_Exists()
    {
        var named = Directory.EnumerateFiles(SeedingDir, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => AssetName.Matches(File.ReadAllText(f)))
            .Select(m => m.Groups["file"].Value)
            .ToHashSet(StringComparer.Ordinal);

        Assert.Contains(StudioMark, named);
        Assert.Empty(named.Except(Files(), StringComparer.Ordinal));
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
