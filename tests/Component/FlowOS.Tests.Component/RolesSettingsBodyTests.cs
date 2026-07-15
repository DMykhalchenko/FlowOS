using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public sealed class RolesSettingsBodyTests : FlowOSTestContext
{
    // The base FlowOSTestContext registers an always-succeeds IAuthorizationService — deliberately
    // lenient for the many unrelated AuthorizeView-gated components other tests render. This suite
    // exists specifically to prove role DIFFERENTIATION (Teacher vs Host vs neither), so it needs the
    // real evaluator against the real policies (#2723/#2741) — the same substitution
    // ClientPermissionCheckTests makes at the unit level, here at the component level.
    public RolesSettingsBodyTests()
    {
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p => p.RequireRole(FlowOSRoles.Host));
            options.AddPolicy(AuthorizationPolicies.Practitioner, p => p.RequireRole(FlowOSRoles.Teacher));
        });
    }

    // #2325 — /practitioner/collaborations was a genuinely orphaned route; this link is its documented
    // entry point from the Settings ring's «Роль і студії» category. Gated on the ACTIVE Teacher facet
    // (#2762, corrected from "held"): the link is a teacher's working surface, and this component is shared
    // verbatim across /me/settings, /practitioner/settings and /admin/settings, so a Student-active teacher
    // reading their own settings must not see it.
    [Fact]
    public void TeacherFacetActive_ShowsCollaborationsLink()
    {
        var cut = RenderFor(teacher: true, host: false, active: AppFacet.Teacher);

        var link = cut.Find(".roles-collaborations-link a");
        Assert.Equal("/practitioner/collaborations", link.GetAttribute("href"));
    }

    // The bug itself, #2762: a person who HOLDS the Teacher role but is wearing the Student hat is not a
    // teacher right now, and must not be shown a teacher's working surface on their student settings.
    [Fact]
    public void TeacherFacetHeldButStudentActive_HidesCollaborationsLink()
    {
        var cut = RenderFor(teacher: true, host: false, active: AppFacet.Student);

        Assert.Empty(cut.FindAll(".roles-collaborations-link"));
    }

    [Fact]
    public void TeacherFacetNotHeld_HidesCollaborationsLink()
    {
        var cut = RenderFor(teacher: false, host: true, active: AppFacet.Host);

        Assert.Empty(cut.FindAll(".roles-collaborations-link"));
    }

    [Fact]
    public void AllRolesActive_HidesActivationBlock()
    {
        // Student + Teacher + Host — every role is held (#2232): the activation cards, the
        // "already active" rows, and the all-set line must all be gone. The facet switch itself
        // now lives in the header's FlowAccountMenu (#2611), not here.
        var cut = RenderFor(teacher: true, host: true);

        Assert.Empty(cut.FindAll(".roles-activate"));
        Assert.Empty(cut.FindAll(".activate-allset"));
    }

    [Fact]
    public void OneRoleActive_ShowsOnlyTheMissingRoleRow()
    {
        // Teacher held, Host not: only the Host activation row shows (#2760 — the offer is an AssistRow,
        // not a bespoke card). No teacher offer, because the teacher role is already held.
        var cut = RenderFor(teacher: true, host: false);

        Assert.Single(cut.FindAll(".roles-activate"));
        Assert.Contains("/onboarding/host", cut.Markup);
        Assert.DoesNotContain("/account/activate-teacher", cut.Markup);
    }

    [Fact]
    public void NoRolesActive_ShowsBothActivationRows_AndNoHeadingBlock()
    {
        var cut = RenderFor(teacher: false, host: false);

        // Both offers, each on the row law (#2760): teacher = a POST-submitting AssistRow inside the
        // activation form, host = a navigating AssistRow. And NO «Розширте присутність» heading — the
        // rows are self-explanatory, exactly as the Колаборації row above needs no heading of its own.
        Assert.Equal(2, cut.FindAll(".roles-activate").Count);
        Assert.Empty(cut.FindAll(".activate-title"));

        var teacherForm = cut.Find(".roles-activate form[action='/account/activate-teacher']");
        Assert.Equal("submit", teacherForm.QuerySelector("button.asr")!.GetAttribute("type"));
        Assert.Contains("/onboarding/host", cut.Markup);
    }

    // active defaults to Teacher so the activation-card tests (which gate on role MEMBERSHIP, not the active
    // facet) are unaffected by the choice; the collaborations-link tests pass it explicitly because that row
    // is the one gated on the active facet (#2762).
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFor(
        bool teacher, bool host, AppFacet active = AppFacet.Teacher)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Someone") };
        if (teacher) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Teacher));
        if (host) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Host));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        Services.GetRequiredService<ActiveFacetState>().SetFacet(active);

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<RolesSettingsBody>());
    }
}
