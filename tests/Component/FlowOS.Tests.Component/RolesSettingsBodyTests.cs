using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;

namespace FlowOS.Tests.Component;

public sealed class RolesSettingsBodyTests : FlowOSTestContext
{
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
    public void AllRolesActive_HidesActivationBlock()
    {
        // Student + Teacher + Host — every role is held (#2232): the activation cards, the
        // "already active" rows, and the all-set line must all be gone. The facet switch itself
        // now lives in the header's FlowAccountMenu (#2611), not here.
        var cut = RenderFor(teacher: true, host: true);

        Assert.Empty(cut.FindAll(".facet-card"));
        Assert.Empty(cut.FindAll(".activate-title"));
        Assert.Empty(cut.FindAll(".activate-allset"));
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
