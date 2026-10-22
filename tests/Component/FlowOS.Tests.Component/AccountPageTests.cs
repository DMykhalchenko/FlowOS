using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Account;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7655 (D46-N2, DEC-349) — «Акаунт», where the header avatar leads. It holds what the avatar's popover held, so each
// of those rows is pinned here by its destination, not by the text it happens to carry.
public sealed class AccountPageTests : FlowOSTestContext
{
    private IRenderedComponent<AccountPage> RenderPage(AccountSurface? surface = null)
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        surface ??= new AccountSurface("Олена Коваль", "О", null, null, [], [new FacetOption(AppFacet.Student, "Student")], [], AppFacet.Student);
        return Render<AccountPage>(p => p.AddCascadingValue(surface));
    }

    [Fact]
    public void ShowsTheNameAndTheAvatarOfThePerson()
    {
        var cut = RenderPage();

        Assert.Contains("Олена Коваль", cut.Find(".acc-name").TextContent);
        Assert.Equal("О", cut.Find(".acc-head svg").GetAttribute("aria-label"));
    }

    private void NoActiveRoleOn() =>
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellNoActiveRole));

    // Release.Shell.NoActiveRole OFF: the row as it was — for everyone, to the person's own profile screen.
    [Fact]
    public void PublicProfileIsTheFirstRow_ToTheOwnProfileScreen_WithTheFlagOff()
    {
        var cut = RenderPage();

        var first = cut.FindAll("a.acc-row").First();
        Assert.Equal("/me/profile", first.GetAttribute("href"));
        Assert.Contains("→", first.TextContent);
    }

    // ON (the boards Profile / NavProfile, owner 2026-10-22, #8337): «Мій публічний профіль →» is for one who TEACHES, and it leads to the public page — not to
    // the person's own profile screen, and not for a student, who has no public page.
    [Fact]
    public void PublicProfile_IsTheFirstRow_ForOneWhoTeaches_AndLeadsToThePublicPage()
    {
        NoActiveRoleOn();
        var cut = RenderPage(new AccountSurface("Олена Коваль", "О", null, null, [], [new FacetOption(AppFacet.Teacher, "Teacher")], [], AppFacet.Teacher, "/p/olena"));

        var first = cut.FindAll("a.acc-row").First();
        Assert.Equal("/p/olena", first.GetAttribute("href"));
        Assert.Contains("→", first.TextContent);
    }

    [Fact]
    public void PublicProfile_IsAbsent_ForOneWhoDoesNotTeach()
    {
        NoActiveRoleOn();
        var cut = RenderPage();

        Assert.DoesNotContain(cut.FindAll("a.acc-row"), r => r.TextContent.Contains("→"));
        Assert.Empty(cut.FindAll("a.acc-row[href^='/p/']"));
        Assert.Empty(cut.FindAll("a.acc-row[href='/me/profile']"));
    }

    // The rule behind the link: only an ACTIVE practitioner profile has a public page, so a draft, a suspended or a deleted one — and a person with no profile — get none.
    [Theory]
    [InlineData("Active", "olena", "/p/olena")]
    [InlineData("Active", "", null)]
    [InlineData("Draft", "olena", null)]
    [InlineData("Suspended", "olena", null)]
    [InlineData("Deleted", "olena", null)]
    public void PublicProfileHrefOf_IsTheSlug_OnlyForAnActiveProfile(string status, string slug, string? expected)
    {
        var profile = new FlowOS.Modules.Practitioner.Application.Queries.PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Олена", slug, status, [], [], null, null, DateTimeOffset.UtcNow);

        Assert.Equal(expected, AccountSurface.PublicProfileHrefOf(profile));
    }

    [Fact]
    public void PublicProfileHrefOf_IsNull_ForAPersonWithNoPractitionerProfile() =>
        Assert.Null(AccountSurface.PublicProfileHrefOf(null));

    // Owner 2026-10-21: the role chip left the header, so the switch to another role and the activation of one she does not hold live HERE — nothing a person could do was lost.
    [Fact]
    public void TheRolesGroup_OffersTheOtherRoles_AndTheActivation_ButNotTheRoleSheIsIn()
    {
        var cut = RenderPage(new AccountSurface("A", "A", null, null, [],
            [new FacetOption(AppFacet.Student, "Student"), new FacetOption(AppFacet.Teacher, "Teacher")],
            [new FacetActivation(AppFacet.Host, "Open a studio", IsPost: false, "/onboarding/host")], AppFacet.Student));

        var rows = cut.FindAll(".arr-row").Select(r => r.TextContent.Trim()).ToList();
        Assert.Equal(["Teacher", "Open a studio"], rows);
        Assert.Equal("Roles", cut.FindAll(".acc-section")[0].TextContent.Trim());
    }

    // ON: no group «Ролі» for ANY role — not the switch, not the activation rows. The positive half is the same surface with the flag OFF (the test above).
    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void WithNoActiveRoleOn_NoRolesGroupIsDrawn_ForAnyRole(AppFacet active)
    {
        NoActiveRoleOn();
        var cut = RenderPage(new AccountSurface("A", "A", null, null, [],
            [new FacetOption(AppFacet.Student, "Student"), new FacetOption(AppFacet.Teacher, "Teacher"), new FacetOption(AppFacet.Host, "Host")],
            [new FacetActivation(AppFacet.Host, "Open a studio", IsPost: false, "/onboarding/host")], active));

        Assert.Empty(cut.FindAll(".arr"));
        Assert.Empty(cut.FindAll(".arr-row"));
        Assert.DoesNotContain(cut.FindAll(".acc-section"), h => h.TextContent.Trim() == "Roles");
    }

    [Fact]
    public void WithOneRoleAndNothingToActivate_NoRolesGroupIsDrawn()
    {
        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".arr"));
    }

    [Fact]
    public void ThemeAndLanguageAreLiveControlsOnTheScreen()
    {
        var cut = RenderPage();

        Assert.NotNull(cut.Find("button.flow-theme-switch"));
        Assert.NotNull(cut.Find("form.flow-lang-switch"));
    }

    // The rows the popover carried are all reachable from here (DoD 1 of #7655).
    [Fact]
    public void EveryItemOfTheOldMenuIsReachable()
    {
        var cut = RenderPage(new AccountSurface("A", "A", null, "/admin/settings/billing/plans",
            [new PlatformLink("/platform", "Platform", "dashboard")], [new FacetOption(AppFacet.Student, "Student")], [], AppFacet.Student));

        var hrefs = cut.FindAll("a.acc-row").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains("/settings", hrefs);
        Assert.Contains("/admin/settings/billing/plans", hrefs);
        Assert.Contains("/platform", hrefs);
        Assert.Contains("/account/settings/security", hrefs);
        Assert.Contains("/settings?active=notifications", hrefs);
        Assert.Contains("/me/whats-new", hrefs);

        var logout = cut.Find("form.acc-signout");
        Assert.Equal("post", logout.GetAttribute("method"));
        Assert.Equal("/account/logout", logout.GetAttribute("action"));
        Assert.NotNull(logout.QuerySelector("button[type='submit']"));
    }

    // A row that does not apply is absent, not disabled (spec: Required states).
    [Fact]
    public void GatedRowsAreAbsent_WhenTheShellResolvedNothingForThem()
    {
        var cut = RenderPage();

        var hrefs = cut.FindAll("a.acc-row").Select(a => a.GetAttribute("href")).ToList();
        Assert.DoesNotContain("/admin/settings/billing/plans", hrefs);
        Assert.DoesNotContain(hrefs, h => h!.StartsWith("/platform"));
    }

    [Fact]
    public void WithoutTheShellsSurface_StillRendersAndSignsOut()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        var cut = Render<AccountPage>();

        Assert.NotNull(cut.Find("form[action='/account/logout']"));
    }

    [Fact]
    public void ThePageIsOneH1_AndTheSectionsAreH2()
    {
        var cut = RenderPage();

        Assert.Single(cut.FindAll("h1"));
        Assert.True(cut.FindAll("h2").Count >= 2);
    }
}
