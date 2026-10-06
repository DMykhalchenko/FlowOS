using System.Security.Claims;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2609 — the header's single account trigger (page-canon §1, supersedes the flat
// logout/language/gear/theme row #2132 put here). Closed by default; opens on trigger click;
// contains the facet switch (multi-facet users only, #2611), Settings, and Sign out.
public sealed class FlowAccountMenuTests : FlowOSTestContext
{
    private IRenderedComponent<FlowAccountMenu> RenderMenu(
        IReadOnlyList<FacetOption>? heldFacets = null, AppFacet activeFacet = AppFacet.Student, bool withAuthState = false,
        IReadOnlyList<FacetActivation>? activatableFacets = null,
        IReadOnlyList<PlatformLink>? platformLinks = null,
        string? proUpgradeHref = null)
    {
        if (!withAuthState)
        {
            return Render<FlowAccountMenu>(p => p
                .Add(c => c.AriaLabel, "Account")
                .Add(c => c.SettingsLabel, "Settings")
                .Add(c => c.FeedbackLabel, "Feedback")
                .Add(c => c.SignOutLabel, "Sign out")
                .Add(c => c.HeldFacets, heldFacets ?? [])
                .Add(c => c.ActivatableFacets, activatableFacets ?? [])
                .Add(c => c.PlatformLinks, platformLinks ?? [])
                .Add(c => c.ProUpgradeHref, proUpgradeHref)
                .Add(c => c.ProUpgradeLabel, "Unlock Pro")
                .Add(c => c.ActiveFacetValue, activeFacet));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, authState)
            .AddChildContent<FlowAccountMenu>(m => m
                .Add(c => c.AriaLabel, "Account")
                .Add(c => c.SettingsLabel, "Settings")
                .Add(c => c.FeedbackLabel, "Feedback")
                .Add(c => c.SignOutLabel, "Sign out")
                .Add(c => c.HeldFacets, heldFacets ?? [])
                .Add(c => c.ActivatableFacets, activatableFacets ?? [])
                .Add(c => c.PlatformLinks, platformLinks ?? [])
                .Add(c => c.ProUpgradeHref, proUpgradeHref)
                .Add(c => c.ProUpgradeLabel, "Unlock Pro")
                .Add(c => c.ActiveFacetValue, activeFacet)))
            .FindComponent<FlowAccountMenu>();
    }

    [Fact]
    public void ClosedByDefault_NoPanelRendered()
    {
        var cut = RenderMenu();

        Assert.Empty(cut.FindAll(".fam-panel"));
        Assert.Equal("false", cut.Find(".fam-trigger").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void TriggerClick_OpensPanel_WithSettingsAndSignOut()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        Assert.Equal("true", cut.Find(".fam-trigger").GetAttribute("aria-expanded"));
        var panel = cut.Find(".fam-panel");
        Assert.Equal("menu", panel.GetAttribute("role"));
        Assert.Contains(cut.FindAll("a.fam-item"), a => a.GetAttribute("href")!.Contains("/me/settings"));
        Assert.Contains("Sign out", cut.Find("form.fam-signout-form button").TextContent);
    }

    // #2908 — ONE «Налаштування» entry, routed by the ACTIVE facet. A host-active user lands on the studio
    // ring (/admin/settings, personal + studio categories owner-grouped); there is no second «Налаштування
    // студії» entry (#2842's split by audience is retired — the owner boundary lives inside the ring now).
    [Fact]
    public void HostActive_SettingsEntry_RoutesToStudioRing_AndThereIsOnlyOne()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Student, "Student"), new(AppFacet.Host, "Host")],
            activeFacet: AppFacet.Host);

        cut.Find(".fam-trigger").Click();

        var settingsLinks = cut.FindAll("a.fam-item").Where(a => a.GetAttribute("href")!.Contains("settings")).ToList();
        Assert.Single(settingsLinks);                                   // one entry, not two
        Assert.Equal("/admin/settings", settingsLinks[0].GetAttribute("href"));
    }

    // #2908 — the same single entry routes a student/teacher-active user to their personal ring; a Host
    // holder who is STUDENT-active still goes to /me/settings (routed by the ACTIVE facet, page-canon §5a).
    [Fact]
    public void StudentActive_SettingsEntry_RoutesToPersonalRing_EvenForAHostHolder()
    {
        var held = new List<FacetOption> { new(AppFacet.Student, "Student"), new(AppFacet.Host, "Host") };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student);

        cut.Find(".fam-trigger").Click();

        var settingsLinks = cut.FindAll("a.fam-item").Where(a => a.GetAttribute("href")!.Contains("settings")).ToList();
        Assert.Single(settingsLinks);
        Assert.Equal("/me/settings", settingsLinks[0].GetAttribute("href"));
        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/admin/settings");
    }

    [Fact]
    public void TeacherActive_SettingsEntry_RoutesToPractitionerRing()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Student, "Student"), new(AppFacet.Teacher, "Teacher")],
            activeFacet: AppFacet.Teacher);

        cut.Find(".fam-trigger").Click();

        var settingsLinks = cut.FindAll("a.fam-item").Where(a => a.GetAttribute("href")!.Contains("settings")).ToList();
        Assert.Single(settingsLinks);
        Assert.Equal("/practitioner/settings", settingsLinks[0].GetAttribute("href"));
    }

    // #5404 — the «Зворотній зв'язок» row: present unconditionally, linking to /me/feedback, after
    // Settings and before Sign-out.
    [Fact]
    public void PanelContains_AFeedbackRow_LinkingToMeFeedback()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        var feedbackLink = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/me/feedback");
        Assert.Contains("Feedback", feedbackLink.TextContent);
    }

    // Regression: the icon's interior lines were gated behind a tier check that never fires at this
    // row's actual Size="18" (sm tier), so it shipped as a blank oval outline. Pins the row's real,
    // rendered SVG rather than just the icon name — the same class of "assert the shape, not just the
    // selector matched" gap the icon's own review caught.
    [Fact]
    public void FeedbackRow_IconRendersInteriorLines_AtItsActualSize()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        var feedbackLink = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/me/feedback");
        var svg = feedbackLink.QuerySelector("svg")!;
        Assert.Equal("18", svg.GetAttribute("width"));
        Assert.NotEmpty(svg.QuerySelectorAll("line"));
    }

    [Fact]
    public void FeedbackRow_RendersBetweenSettingsAndSignOut()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        var items = cut.FindAll("a.fam-item, form.fam-signout-form").ToList();
        var settingsIndex = items.FindIndex(e => e.GetAttribute("href")?.Contains("settings") == true);
        var feedbackIndex = items.FindIndex(e => e.GetAttribute("href") == "/me/feedback");
        var signOutIndex = items.FindIndex(e => e.TagName == "FORM");

        Assert.True(settingsIndex < feedbackIndex);
        Assert.True(feedbackIndex < signOutIndex);
    }

    // #6490 — «Розблокувати Pro», null hides the row (a Pro tenant, a non-Host facet, or no tenant at
    // all — MainLayout resolves this, the component just renders). Asserts the actual href value, not
    // just that a row with the icon exists — this is the exact regression a `ProUpgradeHref="_proUpgradeHref"`
    // typo (missing `@`) would have shipped undetected: bUnit renders that literal string as a real,
    // non-null href, so only checking presence would have stayed green.
    [Fact]
    public void ProUpgradeHref_Null_RendersNoRow()
    {
        var cut = RenderMenu(proUpgradeHref: null);

        cut.Find(".fam-trigger").Click();

        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/admin/settings/billing/plans");
        Assert.DoesNotContain(cut.FindAll(".s-crest svg"), svg => svg.GetAttribute("aria-label") == "crown");
    }

    [Fact]
    public void ProUpgradeHref_Set_RendersRowWithThatExactHref_BetweenSettingsAndPlatformLinks()
    {
        var links = new List<PlatformLink> { new("/platform/legal", "Legal documents", "content") };
        var cut = RenderMenu(proUpgradeHref: "/admin/settings/billing/plans", platformLinks: links);

        cut.Find(".fam-trigger").Click();

        var proRow = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/admin/settings/billing/plans");
        Assert.Contains("Unlock Pro", proRow.TextContent);
        Assert.Equal("crown", proRow.QuerySelector("svg")!.GetAttribute("aria-label"));

        var items = cut.FindAll("a.fam-item, form.fam-signout-form").ToList();
        var settingsIndex = items.FindIndex(e => e.GetAttribute("href")?.Contains("settings") == true && e.GetAttribute("href") != "/admin/settings/billing/plans");
        var proIndex = items.FindIndex(e => e.GetAttribute("href") == "/admin/settings/billing/plans");
        var legalIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/legal");
        Assert.True(settingsIndex < proIndex);
        Assert.True(proIndex < legalIndex);
    }

    // #5612 — the /platform/* routes, gated by the PlatformLinks parameter (empty = not a platform
    // admin). Absence case: no rows, no hairline either side.
    [Fact]
    public void NoPlatformLinks_RendersNoPlatformRows()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();

        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href")!.StartsWith("/platform/"));
    }

    // Presence case: every configured link renders as its own row, between Settings and Feedback.
    [Fact]
    public void PlatformLinks_RenderBetweenSettingsAndFeedback()
    {
        var links = new List<PlatformLink>
        {
            new("/platform/legal", "Legal documents", "content"),
            new("/platform/privacy-requests", "Privacy requests", "lock"),
        };
        var cut = RenderMenu(platformLinks: links);

        cut.Find(".fam-trigger").Click();

        var items = cut.FindAll("a.fam-item, form.fam-signout-form").ToList();
        var settingsIndex = items.FindIndex(e => e.GetAttribute("href")?.Contains("settings") == true);
        var legalIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/legal");
        var privacyIndex = items.FindIndex(e => e.GetAttribute("href") == "/platform/privacy-requests");
        var feedbackIndex = items.FindIndex(e => e.GetAttribute("href") == "/me/feedback");
        var signOutIndex = items.FindIndex(e => e.TagName == "FORM");

        Assert.True(settingsIndex < legalIndex);
        Assert.True(legalIndex < privacyIndex);
        Assert.True(privacyIndex < feedbackIndex);
        Assert.True(feedbackIndex < signOutIndex);

        var legalLink = cut.FindAll("a.fam-item").Single(a => a.GetAttribute("href") == "/platform/legal");
        Assert.Contains("Legal documents", legalLink.TextContent);
    }

    [Fact]
    public void TriggerClickTwice_ClosesPanel()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();
        cut.Find(".fam-trigger").Click();

        Assert.Empty(cut.FindAll(".fam-panel"));
    }

    [Fact]
    public void CatchClick_ClosesPanel()
    {
        var cut = RenderMenu();

        cut.Find(".fam-trigger").Click();
        cut.Find(".fam-catch").Click();

        Assert.Empty(cut.FindAll(".fam-panel"));
    }

    // #2691 — the trigger renders the active facet's role icon, not a neutral FlowAvatar.
    [Fact]
    public void TriggerRendersTheActiveFacetIcon()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Teacher, "Teacher")], activeFacet: AppFacet.Teacher);

        var icon = cut.Find(".fam-trigger-crest svg");
        Assert.Equal("role-teacher", icon.GetAttribute("aria-label"));
    }

    // #2691 — the popover opens with a non-interactive identity header (icon + active facet
    // label) instead of burying the active facet as one indicator row among the switchable ones.
    [Fact]
    public void PanelOpens_WithTheActiveFacetAsAHeader()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Teacher, "Teacher")], activeFacet: AppFacet.Teacher);

        cut.Find(".fam-trigger").Click();

        var header = cut.Find(".fam-header");
        Assert.Contains("Teacher", header.TextContent);
        Assert.Equal("role-teacher", header.QuerySelector("svg")!.GetAttribute("aria-label"));
    }

    // #2611 — the facet switch moved here from the top-bar's display-only label and from
    // RolesSettingsBody. Shown only when the user holds more than one facet.
    [Fact]
    public void SingleHeldFacet_NoSwitchRows()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Student, "Student")]);

        cut.Find(".fam-trigger").Click();

        // button.fam-item also matches the Sign-out form's submit button — the switch section
        // itself renders none.
        Assert.DoesNotContain(cut.FindAll("button.fam-item"), b => !b.ClassList.Contains("fam-item--form"));
    }

    [Fact]
    public void MultiFacetUser_OnlyTheOtherFacetIsAClickableRow()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student);

        cut.Find(".fam-trigger").Click();

        // The active facet is the header now (#2691), not a row — only the OTHER facet renders
        // as a switchable button.
        Assert.Contains("Student", cut.Find(".fam-header").TextContent);
        var rows = cut.FindAll("button.fam-item").Where(b => !b.ClassList.Contains("fam-item--form")).ToList();
        Assert.Single(rows);
        Assert.Contains("Teacher", rows[0].TextContent);
    }

    // #2653 — each facet row carries a role-specific icon (shared lightbulb motif), not a
    // borrowed generic one (the previous teacher-profile/studio-collaboration icons).
    [Fact]
    public void FacetRows_RenderTheRoleSpecificLightbulbIcon()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
            new(AppFacet.Host, "Host"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student);

        cut.Find(".fam-trigger").Click();

        var crestIcons = cut.FindAll(".s-crest svg").Select(svg => svg.GetAttribute("aria-label")).ToList();
        Assert.Contains("role-student", crestIcons);
        Assert.Contains("role-teacher", crestIcons);
        Assert.Contains("role-host", crestIcons);
    }

    // #2890 — facet ACTIVATION moved here from the retired «Роль і студії» settings category. Teacher
    // activation is a full-page POST form (refreshes the auth cookie); Host is a plain nav link.
    [Fact]
    public void ActivatableTeacher_RendersAPostFormToActivateTeacher()
    {
        var cut = RenderMenu(
            heldFacets: [new(AppFacet.Student, "Student")],
            activatableFacets: [new(AppFacet.Teacher, "Become a teacher", IsPost: true, "/account/activate-teacher")]);

        cut.Find(".fam-trigger").Click();

        var form = cut.FindAll("form").Single(f => f.GetAttribute("action") == "/account/activate-teacher");
        Assert.Equal("post", form.GetAttribute("method"));
        Assert.Contains("Become a teacher", form.QuerySelector("button[type=submit]")!.TextContent);
    }

    [Fact]
    public void ActivatableHost_RendersALinkToOnboardingHost()
    {
        var cut = RenderMenu(
            heldFacets: [new(AppFacet.Student, "Student")],
            activatableFacets: [new(AppFacet.Host, "Open a studio", IsPost: false, "/onboarding/host")]);

        cut.Find(".fam-trigger").Click();

        Assert.Contains(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/onboarding/host");
    }

    [Fact]
    public void NoActivatableFacets_RendersNoActivationRows()
    {
        // A user holding every facet has nothing to activate.
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
            new(AppFacet.Host, "Host"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student, activatableFacets: []);

        cut.Find(".fam-trigger").Click();

        Assert.DoesNotContain(cut.FindAll("form"), f => f.GetAttribute("action") == "/account/activate-teacher");
        Assert.DoesNotContain(cut.FindAll("a.fam-item"), a => a.GetAttribute("href") == "/onboarding/host");
    }

    [Fact]
    public void ClickingAnotherFacet_SetsTheActiveFacet_AndClosesThePanel()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student, withAuthState: true);
        var state = Services.GetRequiredService<ActiveFacetState>();

        cut.Find(".fam-trigger").Click();
        cut.FindAll("button.fam-item").Single(b => b.TextContent.Contains("Teacher")).Click();

        Assert.Equal(AppFacet.Teacher, state.Active);
        Assert.Empty(cut.FindAll(".fam-panel"));
    }

    // #4794 — ratified in page-canon.md §1: an explicit switch always lands on the NEW facet's home
    // (FacetRoutes.Home), never back to the page the user was on. Starting from a page the new facet
    // is a stranger to (the student never held /admin/settings) proves the switch can't land there —
    // it never targets the origin page at all, so there is no page-not-permitted-for-the-new-facet case
    // to fall back from a 403 for.
    [Fact]
    public void SwitchingFacet_NavigatesToTheNewFacetsHome_NotBackToTheOriginPage()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Host, "Host"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student, withAuthState: true);
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/settings");

        cut.Find(".fam-trigger").Click();
        cut.FindAll("button.fam-item").Single(b => b.TextContent.Contains("Host")).Click();

        Assert.EndsWith(FacetRoutes.Home(AppFacet.Host), nav.Uri);
    }

    [Theory]
    [InlineData(AppFacet.Student, "/me/feed")]
    [InlineData(AppFacet.Teacher, "/me/feed")]
    [InlineData(AppFacet.Host, "/me/feed")]
    public void SwitchingFacet_AlwaysLandsOnThatFacetsOwnHome(AppFacet target, string expectedHome)
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
            new(AppFacet.Host, "Host"),
        };
        var origin = held.First(o => o.Facet != target).Facet;
        var cut = RenderMenu(heldFacets: held, activeFacet: origin, withAuthState: true);
        var nav = Services.GetRequiredService<NavigationManager>();

        cut.Find(".fam-trigger").Click();
        cut.FindAll("button.fam-item").Single(b => b.TextContent.Contains(target.ToString())).Click();

        Assert.EndsWith(expectedHome, nav.Uri);
    }
}
