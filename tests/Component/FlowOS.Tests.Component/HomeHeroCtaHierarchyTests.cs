using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Component;

// #4738 — a community report on the shipped landing hero read the primary ("Створити свою
// практику") and ghost ("Увійти") CTAs as two unexplained, equal-weight options. Two fixes, both
// asserted here: (1) the primary CTA carries a trailing chevron icon the ghost CTA does not, the
// one legible-hierarchy lever component-canon §3 leaves available once colour, weight, fill and
// glow are all ruled out; (2) Home.HeroNote — the line directly under the CTA pair — explains what
// the CTA gives and why a second button exists, in both shipped locales.
public sealed class HomeHeroCtaHierarchyTests
{
    [Fact]
    public void PrimaryCta_CarriesATrailingIcon_GhostCtaDoesNot()
    {
        var source = ReadRepoFile("src", "Web", "FlowOS.Web", "Components", "Pages", "Home.razor");

        var primaryCtaLines = source
            .Split('\n')
            .Where(line => line.Contains("lp-btn-primary") && line.Contains("Home.CreateYourPractice"))
            .ToList();

        Assert.NotEmpty(primaryCtaLines);
        Assert.All(primaryCtaLines, line => Assert.Contains("FlowIcon", line));

        var ghostCtaLines = source
            .Split('\n')
            .Where(line => line.Contains("lp-btn-ghost") && line.Contains("Home.SignIn"))
            .ToList();

        Assert.NotEmpty(ghostCtaLines);
        Assert.All(ghostCtaLines, line => Assert.DoesNotContain("FlowIcon", line));
    }

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void HeroNote_ExplainsThePracticeAndTheSecondButton_NotDataExport(string resxFileName)
    {
        var value = ReadResxValue(resxFileName, "Home.HeroNote");

        Assert.DoesNotContain("30 days", value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("30 днів", value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("export", value, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("експорт", value, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HeroNote_English_MentionsFreeAndSignIn()
    {
        var value = ReadResxValue("PublicResource.resx", "Home.HeroNote");

        Assert.Contains("free", value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sign in", value, StringComparison.Ordinal);
    }

    [Fact]
    public void HeroNote_Ukrainian_MentionsFreeAndSignIn()
    {
        var value = ReadResxValue("PublicResource.uk.resx", "Home.HeroNote");

        Assert.Contains("безкоштовн", value, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Увійти", value, StringComparison.Ordinal);
    }

    private static string ReadResxValue(string fileName, string key)
    {
        var path = FindRepoFile("src", "Web", "FlowOS.Web", "Resources", "Localization", fileName);
        var doc = XDocument.Load(path);
        var data = doc.Root!.Elements("data")
            .SingleOrDefault(e => (string?)e.Attribute("name") == key);
        Assert.NotNull(data);
        return data!.Element("value")!.Value;
    }

    private static string ReadRepoFile(params string[] segments) =>
        File.ReadAllText(FindRepoFile(segments));

    private static string FindRepoFile(params string[] segments)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir! }.Concat(segments).ToArray());
    }
}
