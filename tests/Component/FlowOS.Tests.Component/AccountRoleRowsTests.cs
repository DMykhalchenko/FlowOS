using System.Security.Claims;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// The facet switch (#2611) and the activation rows (#2890) — on the «Акаунт» screen since the role chip left the header (owner 2026-10-21): lists only the OTHER held facets, then the facets not yet
// held as activation rows. (Ported from the chip's dropdown tests, #7053; the tests that were about the trigger and the open/close of the panel went with the chip.)
public sealed class AccountRoleRowsTests : FlowOSTestContext
{
    private IRenderedComponent<AccountRoleRows> RenderMenu(
        IReadOnlyList<FacetOption>? heldFacets = null, AppFacet activeFacet = AppFacet.Student, bool withAuthState = false,
        IReadOnlyList<FacetActivation>? activatableFacets = null)
    {
        if (!withAuthState)
        {
            return Render<AccountRoleRows>(p => p
                .Add(c => c.AriaLabel, "Role")
                .Add(c => c.HeldFacets, heldFacets ?? [])
                .Add(c => c.ActivatableFacets, activatableFacets ?? [])
                .Add(c => c.ActiveFacetValue, activeFacet));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, authState)
            .AddChildContent<AccountRoleRows>(m => m
                .Add(c => c.AriaLabel, "Role")
                .Add(c => c.HeldFacets, heldFacets ?? [])
                .Add(c => c.ActivatableFacets, activatableFacets ?? [])
                .Add(c => c.ActiveFacetValue, activeFacet)))
            .FindComponent<AccountRoleRows>();
    }

    // #2611 — the facet switch moved here from the top-bar's display-only label and from
    // RolesSettingsBody. Shown only when the user holds more than one facet.
    [Fact]
    public void SingleHeldFacet_NoSwitchRows()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Student, "Student")]);

        // button.arr-row also matches the Sign-out form's submit button — the switch section
        // itself renders none.
        Assert.DoesNotContain(cut.FindAll("button.arr-row"), b => !b.ClassList.Contains("arr-form"));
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

        // The active facet is the header now (#2691), not a row — only the OTHER facet renders
        // as a switchable button.
        var rows = cut.FindAll("button.arr-row").Where(b => !b.ClassList.Contains("arr-form")).ToList();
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

        // The role she is in is not a row (#2057: you cannot switch to it), so from the student's seat the rows are the teacher's and the host's…
        var crestIcons = cut.FindAll(".s-crest svg").Select(svg => svg.GetAttribute("aria-label")).ToList();
        Assert.Equal(["role-teacher", "role-host"], crestIcons);

        // …and from the teacher's seat the student's icon appears.
        Assert.Contains("role-student", RenderMenu(heldFacets: held, activeFacet: AppFacet.Teacher).FindAll(".s-crest svg").Select(svg => svg.GetAttribute("aria-label")));
    }

    // #2890 — facet ACTIVATION moved here from the retired «Роль і студії» settings category. Teacher
    // activation is a full-page POST form (refreshes the auth cookie); Host is a plain nav link.
    [Fact]
    public void ActivatableTeacher_RendersAPostFormToActivateTeacher()
    {
        var cut = RenderMenu(
            heldFacets: [new(AppFacet.Student, "Student")],
            activatableFacets: [new(AppFacet.Teacher, "Become a teacher", IsPost: true, "/account/activate-teacher")]);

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

        Assert.Contains(cut.FindAll("a.arr-row"), a => a.GetAttribute("href") == "/onboarding/host");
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

        Assert.DoesNotContain(cut.FindAll("form"), f => f.GetAttribute("action") == "/account/activate-teacher");
        Assert.DoesNotContain(cut.FindAll("a.arr-row"), a => a.GetAttribute("href") == "/onboarding/host");
    }

    [Fact]
    public void ClickingAnotherFacet_SetsTheActiveFacet()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student, withAuthState: true);
        var state = Services.GetRequiredService<ActiveFacetState>();

        cut.FindAll("button.arr-row").Single(b => b.TextContent.Contains("Teacher")).Click();

        Assert.Equal(AppFacet.Teacher, state.Active);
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

        cut.FindAll("button.arr-row").Single(b => b.TextContent.Contains("Host")).Click();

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

        cut.FindAll("button.arr-row").Single(b => b.TextContent.Contains(target.ToString())).Click();

        Assert.EndsWith(expectedHome, nav.Uri);
    }
}
