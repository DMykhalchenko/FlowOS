using System.Xml.Linq;
using FlowOS.Web.Components.Pages;
using Xunit;

namespace FlowOS.Tests.Component;

// #6672 — the closing block is an intent router (owner ruling 2026-09-30, #6670): ONE filled key for the
// teacher (component-canon §3a, DEC-094), two role entries of equal weight to each other for learn and host,
// and no «Увійти» in the hero or the closing block — it lives in the header. Every door carries the
// `intent` query that #6673 reads. #4738's chevron survives on the primary only.
// #7688 — the FIRST screen follows boards LandingHero / LandingPhoneHero (D35, 2026-10-13, later than that
// ruling): the same one filled key to the teacher, «Знайти заняття» as the learn door beside it, and the
// three roles as rows that lead to their cards below. The router's shape is asserted for the closing block.
public sealed class HomeHeroCtaHierarchyTests : FlowOSTestContext
{
    private const string TeachHref = "/account/sign-in?mode=register&intent=teach";
    private const string LearnHref = "/practitioners?intent=learn";
    private const string HostHref = "/account/sign-in?mode=register&intent=host";

    [Fact]
    public void FinalBlock_HasExactlyOneFilledKey_LeadingToTeacherRegistration()
    {
        var cut = Render<Home>();

        var fill = Assert.Single(cut.FindAll(".lp-final .lp-btn-fill"));

        Assert.Equal(TeachHref, fill.GetAttribute("href"));
        Assert.NotNull(fill.QuerySelector("svg"));
    }

    [Fact]
    public void FinalBlock_OffersLearnAndHostEntries_AsIconlessGlassKeys()
    {
        var cut = Render<Home>();

        var entries = cut.FindAll(".lp-final .lp-role-entries a");

        Assert.Equal([LearnHref, HostHref], entries.Select(a => a.GetAttribute("href")));
        Assert.All(entries, a =>
        {
            Assert.Contains("lp-btn-glass", a.ClassList);
            Assert.DoesNotContain("lp-btn-fill", a.ClassList);
            Assert.Null(a.QuerySelector("svg"));
        });
    }

    [Fact]
    public void FirstScreen_HasExactlyOneFilledKey_ToTeacherRegistration_AndAGlassKeyToTheLearnDoor()
    {
        var cut = Render<Home>();

        var fill = Assert.Single(cut.FindAll(".lp-hero .lp-btn-fill"));
        var glass = Assert.Single(cut.FindAll(".lp-hero .lp-btn-glass"));

        Assert.Equal(TeachHref, fill.GetAttribute("href"));
        Assert.Equal(LearnHref, glass.GetAttribute("href"));
    }

    [Fact]
    public void FirstScreen_ShowsTheWordmark_AndTheThreeRolesAsLinksToTheirCards()
    {
        var cut = Render<Home>();

        Assert.NotNull(cut.Find(".lp-hero .lp-hero-mark svg[aria-label='FlowOS']"));
        var roles = cut.FindAll(".lp-hero .lp-hero-role");

        Assert.Equal(["#lp-role-teacher", "#lp-role-space", "#lp-role-student"], roles.Select(a => a.GetAttribute("href")));
        Assert.All(roles, a => Assert.NotEmpty(cut.FindAll(a.GetAttribute("href")!)));
    }

    [Fact]
    public void FirstScreen_SubtitleCarriesBothVersions_AndTheNoCommissionClaim()
    {
        var cut = Render<Home>();

        Assert.NotEmpty(cut.Find(".lp-hero-lede-desk b").TextContent);
        Assert.NotEmpty(cut.Find(".lp-hero-lede-phone b").TextContent);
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
    [InlineData("PublicResource.resx", "free")]
    [InlineData("PublicResource.uk.resx", "безкоштовно")]
    public void HeroPrimary_CarriesNoPriceSuffix(string resxFileName, string free)
    {
        var value = ReadResxValue(resxFileName, "Home.HeroPrimary");

        Assert.DoesNotContain(free, value, StringComparison.OrdinalIgnoreCase);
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
