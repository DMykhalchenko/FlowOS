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
        JSInterop.Setup<string>("flowosTheme.getMode").SetResult("system");
        surface ??= new AccountSurface("Олена Коваль", "О", null, null, [], [new FacetOption(AppFacet.Student, "Student")], [], AppFacet.Student);
        return Render<AccountPage>(p => p.AddCascadingValue(surface));
    }

    [Fact]
    public void ShowsTheNameAndTheAvatarOfThePerson()
    {
        var cut = RenderPage();

        Assert.Contains("Олена Коваль", cut.Find("h1.acc-title").TextContent);
        Assert.Equal("О", cut.Find(".acc-head svg").GetAttribute("aria-label"));
    }

    // The boards Profile / NavProfile (owner 2026-10-22, #8337): «Мій публічний профіль →» is for one who TEACHES, and it leads to the public page — not to
    // the person's own profile screen, and not for a student, who has no public page.
    [Fact]
    public void PublicProfile_IsALinkUnderTheName_ForOneWhoTeaches_AndLeadsToThePublicPage()
    {
        var cut = RenderPage(new AccountSurface("Олена Коваль", "О", null, null, [], [new FacetOption(AppFacet.Teacher, "Teacher")], [], AppFacet.Teacher, "/p/olena"));

        var link = cut.Find(".acc-who a.acc-public");
        Assert.Equal("/p/olena", link.GetAttribute("href"));
        Assert.Contains("→", link.TextContent);
    }

    [Fact]
    public void PublicProfile_IsAbsent_ForOneWhoDoesNotTeach()
    {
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

    // No group «Ролі» for ANY role — not the switch, not the activation rows (owner 2026-10-22, #8337).
    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void NoRolesGroupIsDrawn_ForAnyRole(AppFacet active)
    {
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
    public void ThemeAndLanguageAreSegments_EveryChoiceVisible()
    {
        var cut = RenderPage();

        var theme = cut.FindAll("div.apr-seg[aria-label] button[role='radio']");
        Assert.Equal(3, theme.Count);
        Assert.Equal(["true", "false", "false"], theme.Select(b => b.GetAttribute("aria-checked")));

        var language = cut.FindAll("form.apr-seg[action='/culture/set'] button[type='submit'][name='culture']");
        Assert.Equal(["uk", "en"], language.Select(b => b.GetAttribute("value")));
        Assert.Single(language, b => b.GetAttribute("aria-checked") == "true");

        Assert.Empty(cut.FindAll("button.flow-theme-switch"));
    }

    // The boards Profile / NavProfile: a row is label · chevron, with no icon at its left; «Вийти» is the one row with neither.
    [Fact]
    public void Rows_CarryAChevronAndNoLeftIcon_AndSignOutCarriesNeither()
    {
        var cut = RenderPage();

        foreach (var row in cut.FindAll("a.acc-row"))
        {
            Assert.Single(row.QuerySelectorAll("svg"));
            Assert.Equal("acc-k", row.FirstElementChild!.ClassName);
        }

        Assert.Empty(cut.FindAll(".s-crest"));
        var signOut = cut.Find("form.acc-signout button.acc-row--out");
        Assert.Empty(signOut.QuerySelectorAll("svg"));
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
        JSInterop.Setup<string>("flowosTheme.getMode").SetResult("system");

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

    // The board Profile draws a right value on some rows (#8764); one the data cannot back is absent, not a placeholder — with no passkey (and no Identity store here) nothing is drawn.
    [Fact]
    public void RightValues_AreAbsent_WhenTheDataDoesNotBackThem() =>
        Assert.Empty(RenderPage().FindAll(".acc-v"));

    // D52-N12 (#8861): on a desktop there is no account page — an old link lands on the feed with the «Меню» panel raised and the person lit. The phone keeps the page.
    [Theory]
    [InlineData(false, "/me/feed?menu=me")]
    [InlineData(true, "/me/account")]
    public void OnADesktopWithBothFlagsOn_TheOldLinkLandsOnThePanel_AndOnAPhoneItStays(bool narrow, string expectedPath)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellDesktopRail,
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.ShellMenuBoard));
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(narrow);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/account");

        RenderPage();

        Assert.Equal(expectedPath, "/" + nav.ToBaseRelativePath(nav.Uri));
    }

    [Fact]
    public void WithTheMenuBoardOff_TheAccountPageStaysEvenOnADesktop()
    {
        JSInterop.Setup<bool>("flowosIsNarrow").SetResult(false);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/me/account");

        RenderPage();

        Assert.Equal("/me/account", "/" + nav.ToBaseRelativePath(nav.Uri));
    }
}
