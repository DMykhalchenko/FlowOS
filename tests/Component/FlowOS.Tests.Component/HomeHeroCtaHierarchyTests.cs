using FlowOS.Web.Components.Pages;
using Xunit;

namespace FlowOS.Tests.Component;

// #6672 — one filled key for the teacher (component-canon §3a, DEC-094), the learn door as a glass key, and no «Увійти» in the hero
// — it lives in the header. Every door carries the `intent` query that #6673 reads. #4738's chevron survives on the primary only.
// #7688 — the FIRST screen follows boards LandingHero / LandingPhoneHero (D35, 2026-10-13): the same one filled key to the teacher,
// «Знайти заняття» as the learn door beside it, and the three roles as rows that lead to their cards below. The #6672 closing router
// (`lp-final`) is gone (owner 2026-10-26): the page ends with the trust block's closing card, asserted in LandingTrustTests.
public sealed class HomeHeroCtaHierarchyTests : FlowOSTestContext
{
    private const string TeachHref = "/account/sign-in?mode=register&intent=teach";
    private const string LearnHref = "/practitioners?intent=learn";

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

    [Fact]
    public void FirstScreen_DoesNotOfferSignIn()
    {
        var cut = Render<Home>();

        Assert.Empty(cut.FindAll(".lp-hero a[href='/account/sign-in']"));
    }
}
