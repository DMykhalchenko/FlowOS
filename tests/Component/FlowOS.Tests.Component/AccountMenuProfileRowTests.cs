using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #6944 — «Профіль» left the nav-dock for the header account menu (epic #6941). The row must keep the
// property the dock key had (#1928): it points at the ACTIVE facet's profile, so it always agrees with
// the identity header above it — a Student-active person who also holds Teacher still lands on
// /me/profile, never on the practitioner page.
public sealed class AccountMenuProfileRowTests : FlowOSTestContext
{
    [Theory]
    [InlineData(AppFacet.Student, "/me/profile")]
    [InlineData(AppFacet.Teacher, "/practitioner/profile")]
    [InlineData(AppFacet.Host, "/practitioner/profile")]
    public void ProfileRow_PointsToTheActiveFacetsProfile(AppFacet active, string expectedHref)
    {
        var cut = RenderMenu(active);

        cut.Find(".fam-trigger").Click();

        var row = cut.FindAll(".fam-item").Single(a => a.GetAttribute("href") == expectedHref);
        Assert.Contains("Профіль", row.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileRow_SitsDirectlyAboveSettings()
    {
        var cut = RenderMenu(AppFacet.Student);

        cut.Find(".fam-trigger").Click();

        var hrefs = cut.FindAll("a.fam-item").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(hrefs.IndexOf("/me/profile") + 1, hrefs.IndexOf(FacetRoutes.Settings(AppFacet.Student)));
    }

    private IRenderedComponent<FlowAccountMenu> RenderMenu(AppFacet active) => Render<FlowAccountMenu>(p => p
        .Add(c => c.AriaLabel, "Account")
        .Add(c => c.ProfileLabel, "Профіль")
        .Add(c => c.SettingsLabel, "Налаштування")
        .Add(c => c.FeedbackLabel, "Зворотній зв'язок")
        .Add(c => c.SignOutLabel, "Вийти")
        .Add(c => c.HeldFacets, [new FacetOption(active, "Роль")])
        .Add(c => c.ActiveFacetValue, active));
}
