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
        IReadOnlyList<FacetOption>? heldFacets = null, AppFacet activeFacet = AppFacet.Student, bool withAuthState = false)
    {
        if (!withAuthState)
        {
            return Render<FlowAccountMenu>(p => p
                .Add(c => c.FirstLetter, "D")
                .Add(c => c.AriaLabel, "Account")
                .Add(c => c.SettingsLabel, "Settings")
                .Add(c => c.SignOutLabel, "Sign out")
                .Add(c => c.HeldFacets, heldFacets ?? [])
                .Add(c => c.ActiveFacetValue, activeFacet));
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(p => p
            .Add(c => c.Value, authState)
            .AddChildContent<FlowAccountMenu>(m => m
                .Add(c => c.FirstLetter, "D")
                .Add(c => c.AriaLabel, "Account")
                .Add(c => c.SettingsLabel, "Settings")
                .Add(c => c.SignOutLabel, "Sign out")
                .Add(c => c.HeldFacets, heldFacets ?? [])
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
        Assert.Contains("/me/settings", cut.Find("a.fam-item").GetAttribute("href"));
        Assert.Contains("Sign out", cut.Find("form.fam-signout-form button").TextContent);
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

    [Fact]
    public void TriggerRendersAvatarWithGivenInitial()
    {
        var cut = RenderMenu();

        var avatar = cut.FindComponent<FlowAvatar>();
        Assert.Equal("D", avatar.Instance.FirstLetter);
        Assert.Empty(avatar.Instance.Disciplines); // neutral, no aura — page-canon §5a
    }

    // #2611 — the facet switch moved here from the top-bar's display-only label and from
    // RolesSettingsBody. Shown only when the user holds more than one facet.
    [Fact]
    public void SingleHeldFacet_NoSwitchRows()
    {
        var cut = RenderMenu(heldFacets: [new(AppFacet.Student, "Student")]);

        cut.Find(".fam-trigger").Click();

        Assert.Empty(cut.FindAll(".fam-item--current"));
    }

    [Fact]
    public void MultiFacetUser_CurrentFacetIsAStaticIndicator_OthersAreClickable()
    {
        var held = new List<FacetOption>
        {
            new(AppFacet.Student, "Student"),
            new(AppFacet.Teacher, "Teacher"),
        };
        var cut = RenderMenu(heldFacets: held, activeFacet: AppFacet.Student);

        cut.Find(".fam-trigger").Click();

        // The active facet is an indicator, not an action (#2057) — a <span>, not a <button>.
        var current = cut.Find(".fam-item--current");
        Assert.Equal("Student", current.TextContent.Trim());
        Assert.Equal("SPAN", current.TagName);
        Assert.Equal("true", current.GetAttribute("aria-current"));

        var otherRow = cut.FindAll("button.fam-item").Single(b => b.TextContent.Contains("Teacher"));
        Assert.NotNull(otherRow);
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
}
