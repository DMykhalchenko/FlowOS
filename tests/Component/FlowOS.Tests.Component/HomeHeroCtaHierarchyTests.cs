using System.Xml.Linq;
using FlowOS.Web.Components.Pages;
using Xunit;

namespace FlowOS.Tests.Component;

// #6672 — the hero is an intent router (owner ruling 2026-09-30, #6670): ONE filled key for the
// teacher (component-canon §3a), two role entries of equal weight to each other for learn and host,
// and no «Увійти» in the hero or the closing block — it lives in the header. Every door carries the
// `intent` query that #6673 reads. #4738's chevron survives on the primary only.
public sealed class HomeHeroCtaHierarchyTests : FlowOSTestContext
{
    private const string TeachHref = "/account/sign-in?mode=register&intent=teach";
    private const string LearnHref = "/practitioners?intent=learn";
    private const string HostHref = "/account/sign-in?mode=register&intent=host";

    [Theory]
    [InlineData(".lp-hero")]
    [InlineData(".lp-final")]
    public void Section_HasExactlyOneFilledKey_LeadingToTeacherRegistration(string section)
    {
        var cut = Render<Home>();

        var fills = cut.FindAll($"{section} .lp-btn-fill");

        var fill = Assert.Single(fills);
        Assert.Equal(TeachHref, fill.GetAttribute("href"));
        Assert.NotNull(fill.QuerySelector("svg"));
    }

    [Theory]
    [InlineData(".lp-hero")]
    [InlineData(".lp-final")]
    public void Section_OffersLearnAndHostEntries_AsIconlessGlassKeys(string section)
    {
        var cut = Render<Home>();

        var entries = cut.FindAll($"{section} .lp-role-entries a");

        Assert.Equal([LearnHref, HostHref], entries.Select(a => a.GetAttribute("href")));
        Assert.All(entries, a =>
        {
            Assert.Contains("lp-btn-glass", a.ClassList);
            Assert.DoesNotContain("lp-btn-fill", a.ClassList);
            Assert.Null(a.QuerySelector("svg"));
        });
    }

    [Theory]
    [InlineData(".lp-hero")]
    [InlineData(".lp-final")]
    public void Section_DoesNotOfferSignIn(string section)
    {
        var cut = Render<Home>();

        Assert.Empty(cut.FindAll($"{section} a[href='/account/sign-in']"));
    }

    [Theory]
    [InlineData("PublicResource.resx")]
    [InlineData("PublicResource.uk.resx")]
    public void HeroNote_NoLongerPointsAtTheRemovedSignInKey(string resxFileName)
    {
        var value = ReadResxValue(resxFileName, "Home.HeroNote");

        Assert.DoesNotContain("Sign in", value, StringComparison.Ordinal);
        Assert.DoesNotContain("Увійти", value, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("PublicResource.resx", "free")]
    [InlineData("PublicResource.uk.resx", "безкоштовно")]
    public void HeroPrimary_NamesTheConsequenceAndThePrice(string resxFileName, string free)
    {
        var value = ReadResxValue(resxFileName, "Home.HeroPrimary");

        Assert.Contains(free, value, StringComparison.OrdinalIgnoreCase);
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

    private static string FindRepoFile(params string[] segments)
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return Path.Combine(new[] { dir! }.Concat(segments).ToArray());
    }
}
