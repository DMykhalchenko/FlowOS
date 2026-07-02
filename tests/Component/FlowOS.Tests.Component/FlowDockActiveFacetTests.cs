using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1928 — the nav-dock's «Профіль» key must always agree with the top-bar's active-facet label.
// Previously it derived its href from raw role membership (has-Teacher-role => /practitioner/profile)
// regardless of which facet was actually selected via ActiveFacetState — so a Student-active person
// who also held the Teacher role could see "Student" in the top-bar but land on the Teacher profile.
public sealed class FlowDockActiveFacetTests : FlowOSTestContext
{
    [Fact]
    public void ActiveFacetStudent_ProfileKeyPointsToStudentProfile_EvenWithTeacherRole()
    {
        var cut = RenderDock(AppFacet.Student, FlowOSRoles.Teacher);

        var profileHref = cut.FindAll(".dk-key")
            .Select(el => el.GetAttribute("href"))
            .Single(h => h == "/me/profile" || h == "/practitioner/profile");

        Assert.Equal("/me/profile", profileHref);
    }

    [Fact]
    public void ActiveFacetTeacher_ProfileKeyPointsToPractitionerProfile()
    {
        var cut = RenderDock(AppFacet.Teacher, FlowOSRoles.Teacher);

        var profileHref = cut.FindAll(".dk-key")
            .Select(el => el.GetAttribute("href"))
            .Single(h => h == "/me/profile" || h == "/practitioner/profile");

        Assert.Equal("/practitioner/profile", profileHref);
    }

    [Fact]
    public void ActiveFacetHost_ProfileKeyPointsToPractitionerProfile()
    {
        var cut = RenderDock(AppFacet.Host, FlowOSRoles.Host);

        var profileHref = cut.FindAll(".dk-key")
            .Select(el => el.GetAttribute("href"))
            .Single(h => h == "/me/profile" || h == "/practitioner/profile");

        Assert.Equal("/practitioner/profile", profileHref);
    }

    [Fact]
    public void SwitchingActiveFacet_UpdatesProfileKey_WithoutNavigation()
    {
        var facetState = Services.GetRequiredService<ActiveFacetState>();
        facetState.SetFacet(AppFacet.Teacher);

        var cut = RenderDock(AppFacet.Teacher, FlowOSRoles.Teacher);
        cut.WaitForAssertion(() => Assert.Contains("href=\"/practitioner/profile\"", cut.Markup));

        facetState.SetFacet(AppFacet.Student);

        cut.WaitForAssertion(() => Assert.Contains("href=\"/me/profile\"", cut.Markup));
    }

    private IRenderedComponent<FlowDock> RenderDock(AppFacet activeFacet, string role)
    {
        Services.GetRequiredService<ActiveFacetState>().SetFacet(activeFacet);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, role),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<FlowDock>(parameters => parameters
            .AddCascadingValue(authState));
    }
}
