using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class RolesSettingsBodyTests : FlowOSTestContext
{
    [Fact]
    public void MultiFacetUser_SeesActiveRoleSwitch_WithAnAssistRowPerHeldFacet()
    {
        // Student (implicit) + Teacher + Host = 3 held facets.
        var cut = RenderFor(teacher: true, host: true);

        Assert.Single(cut.FindAll(".active-role-switch"));
        // 3 AssistRows: the current facet is a static indicator row (#2118), the other two are
        // interactive switch buttons. The rows now ride the shared AssistRow row-law (§6a).
        Assert.Equal(3, cut.FindAll(".active-role-switch .asr").Count);
        Assert.Equal(2, cut.FindAll(".active-role-switch button.asr").Count);

        // The current (held) facet is a static row carrying a trailing check — state, not an action.
        var current = cut.Find(".active-role-switch div.asr.asr--static");
        Assert.NotNull(current.QuerySelector(".active-role-current"));
        Assert.Empty(current.QuerySelectorAll(".asr-chev"));
    }

    [Fact]
    public void SingleFacetUser_SeesNoSwitch()
    {
        // Only the implicit Student facet — nothing to switch between.
        var cut = RenderFor(teacher: false, host: false);

        Assert.Empty(cut.FindAll(".active-role-switch"));
    }

    // #2325 — /practitioner/collaborations was a genuinely orphaned route; this link is its documented
    // entry point from the Settings ring's «Роль і студії» category. Gated on holding the Teacher facet
    // (not a new parameter) since this component is shared verbatim across /me/settings,
    // /practitioner/settings, and /admin/settings — only a practitioner has collaborations to manage.
    [Fact]
    public void TeacherFacetHeld_ShowsCollaborationsLink()
    {
        var cut = RenderFor(teacher: true, host: false);

        var link = cut.Find(".roles-collaborations-link a");
        Assert.Equal("/practitioner/collaborations", link.GetAttribute("href"));
    }

    [Fact]
    public void TeacherFacetNotHeld_HidesCollaborationsLink()
    {
        var cut = RenderFor(teacher: false, host: true);

        Assert.Empty(cut.FindAll(".roles-collaborations-link"));
    }

    [Fact]
    public void ClickingAnotherFacet_SetsTheActiveFacet()
    {
        var cut = RenderFor(teacher: true, host: false);   // Student + Teacher
        var state = Services.GetRequiredService<ActiveFacetState>();

        var teacherRow = cut.FindAll(".active-role-switch button.asr")
            .Single(b => b.TextContent.Contains("Teacher"));
        teacherRow.Click();

        Assert.Equal(AppFacet.Teacher, state.Active);
    }

    [Fact]
    public void AllRolesActive_HidesActivationBlock_KeepsOnlySwitch()
    {
        // Student + Teacher + Host — every role is held (#2232): the activation cards, the
        // "already active" rows, and the all-set line must all be gone; only the switch remains.
        var cut = RenderFor(teacher: true, host: true);

        Assert.Empty(cut.FindAll(".facet-card"));
        Assert.Empty(cut.FindAll(".activate-title"));
        Assert.Empty(cut.FindAll(".activate-allset"));
        Assert.Single(cut.FindAll(".active-role-switch"));
    }

    [Fact]
    public void OneRoleActive_ShowsOnlyTheMissingRoleCard()
    {
        // Teacher held, Host not: only the Host activation card shows — no teacher "already active" card.
        var cut = RenderFor(teacher: true, host: false);

        var cards = cut.FindAll(".facet-card");
        Assert.Single(cards);
        Assert.Empty(cut.FindAll(".facet-card--active"));
        Assert.Contains("/onboarding/host", cut.Markup);
        Assert.DoesNotContain("/practitioner/profile", cut.Markup);
    }

    [Fact]
    public void NoRolesActive_ShowsBothActivationCards()
    {
        var cut = RenderFor(teacher: false, host: false);

        Assert.Equal(2, cut.FindAll(".facet-card").Count);
        Assert.Single(cut.FindAll(".activate-title"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFor(bool teacher, bool host)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Someone") };
        if (teacher) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Teacher));
        if (host) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<RolesSettingsBody>());
    }
}
