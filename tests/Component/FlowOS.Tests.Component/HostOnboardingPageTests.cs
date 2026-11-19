using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Onboarding;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

// `/onboarding/host` is an address kept for the links that still point at it: a person without a studio is handed to the premises wizard «Новий простір», a host goes home. It draws nothing.
public sealed class HostOnboardingPageTests : FlowOSTestContext
{
    public HostOnboardingPageTests()
    {
        // #4743 — FlowOSTestContext installs an always-succeeds IAuthorizationService, which would make every principal here pass the StudioStaff (Host-only) check the guard runs
        // through IClientPermissionCheck, quietly turning Teacher_WithTenantClaim_ButNoHostRole below green against the exact defect it exists to catch. That test IS the
        // allow/deny split, so it needs real policies, per the base stub's own comment.
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(FlowOSAuthorizationPolicies.Configure);
    }

    [Fact]
    public void APersonWithoutAStudio_IsSentToThePremisesWizard_AndThePageDrawsNothing()
    {
        var nav = Services.GetRequiredService<NavigationManager>();

        var cut = Render<HostOnboardingPage>(p => p.AddCascadingValue(BuildAuthState()));

        cut.WaitForAssertion(() => Assert.EndsWith("/practitioner/spaces/new", nav.Uri));
        Assert.Empty(cut.Markup.Trim());
    }

    // #2562 — the old wizard demanded the Teacher role and bounced anyone else back, silently, while the settings ring offered the «Активувати студію» card to exactly those users.
    [Fact]
    public void Student_WithoutTeacherRole_IsSentToThePremisesWizard()
    {
        var nav = Services.GetRequiredService<NavigationManager>();

        Render<HostOnboardingPage>(p => p.AddCascadingValue(BuildAuthState(FlowOSRoles.Student)));

        Assert.EndsWith("/practitioner/spaces/new", nav.Uri);
    }

    // #4743 — the guard used to redirect on the mere presence of a tenant_id claim, which a Teacher collaborating inside another tenant also carries. That bounced them to
    // /admin/crm, which then 403s via the StudioStaff policy (Host role required). Only the Host role means "this wizard already ran".
    [Fact]
    public void Teacher_WithTenantClaim_ButNoHostRole_IsSentToThePremisesWizard()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var authState = BuildAuthState(FlowOSRoles.Teacher, tenantId: Guid.NewGuid().ToString());

        Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        Assert.EndsWith("/practitioner/spaces/new", nav.Uri);
    }

    [Fact]
    public void Host_GoesHome_NotToThePremisesWizard()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        var authState = BuildAuthState(FlowOSRoles.Host, tenantId: Guid.NewGuid().ToString());

        Render<HostOnboardingPage>(p => p.AddCascadingValue(authState));

        Assert.EndsWith("/me/feed", nav.Uri);
        Assert.DoesNotContain("/practitioner/spaces/new", nav.Uri);
    }

    private static Task<AuthenticationState> BuildAuthState(string role = FlowOSRoles.Teacher, string? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()),
            new(ClaimTypes.Email, "teacher@flowos.local"),
            new(ClaimTypes.Role, role),
        };
        if (tenantId is not null)
            claims.Add(new Claim("tenant_id", tenantId));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }
}
