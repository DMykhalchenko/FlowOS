using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

// #7545 (owner D52-X20): the link-card fonts are TTFs in the repository, OUTSIDE wwwroot (everything under wwwroot is served), pinned to one google/fonts commit with the SHA-256 of each file recorded
// in the README beside them, the licence next to each font.
public sealed class SocialCardFontFilesGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string Fonts = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Resources", "Fonts");

    [Fact]
    public void TheFontFiles_MatchTheHashesInTheReadme_AndThePinnedCommitIsNamed()
    {
        var readme = File.ReadAllText(Path.Combine(Fonts, "README.md"));
        Assert.Matches(@"`[0-9a-f]{40}`", readme);

        var checkedFiles = 0;
        foreach (var file in Directory.EnumerateFiles(Fonts).Where(f => !f.EndsWith("README.md", StringComparison.Ordinal)))
        {
            var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
            var name = Path.GetFileName(file);
            Assert.True(Regex.IsMatch(readme, Regex.Escape(name) + @"`[^\n]*`" + hash + "`"), $"{name}: the README does not carry its SHA-256 {hash}");
            checkedFiles++;
        }

        Assert.Equal(4, checkedFiles);
    }

    [Fact]
    public void EachFont_HasItsLicenceBesideIt()
    {
        Assert.True(File.Exists(Path.Combine(Fonts, "CormorantGaramond-OFL.txt")));
        Assert.True(File.Exists(Path.Combine(Fonts, "GolosText-OFL.txt")));
        Assert.Contains("SIL OPEN FONT LICENSE", File.ReadAllText(Path.Combine(Fonts, "GolosText-OFL.txt")), StringComparison.OrdinalIgnoreCase);
    }

    // Everything under wwwroot is served as a static file; a font for the renderer is not for the browser.
    [Fact]
    public void NoTrueTypeFont_IsUnderWwwroot_AndTheCardFontsAreEmbedded()
    {
        var wwwroot = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "wwwroot");
        var served = Directory.EnumerateFiles(wwwroot, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
            .Select(f => Path.GetRelativePath(RepoRoot, f)).ToArray();
        Assert.True(served.Length == 0, "a TrueType/OpenType font under wwwroot would be served: " + string.Join(", ", served));

        var csproj = File.ReadAllText(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "FlowOS.Web.csproj"));
        Assert.Contains("LogicalName=\"social-card/CormorantGaramond.ttf\"", csproj);
        Assert.Contains("LogicalName=\"social-card/GolosText.ttf\"", csproj);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("repo root not found");
    }
}
