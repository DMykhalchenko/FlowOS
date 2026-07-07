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
    public void MultiFacetUser_SeesActiveRoleSwitch_WithARowPerHeldFacet()
    {
        // Student (implicit) + Teacher + Host = 3 held facets.
        var cut = RenderFor(teacher: true, host: true);

        Assert.Single(cut.FindAll(".active-role-switch"));
        // 3 rows: the current facet is a non-interactive indicator (div), the other two are buttons (#2118).
        Assert.Equal(3, cut.FindAll(".active-role-row").Count);
        Assert.Equal(2, cut.FindAll("button.active-role-row").Count);
        Assert.Single(cut.FindAll("div.active-role-row.is-current"));
    }

    [Fact]
    public void SingleFacetUser_SeesNoSwitch()
    {
        // Only the implicit Student facet — nothing to switch between.
        var cut = RenderFor(teacher: false, host: false);

        Assert.Empty(cut.FindAll(".active-role-switch"));
    }

    [Fact]
    public void ClickingAnotherFacet_SetsTheActiveFacet()
    {
        var cut = RenderFor(teacher: true, host: false);   // Student + Teacher
        var state = Services.GetRequiredService<ActiveFacetState>();

        var teacherRow = cut.FindAll("button.active-role-row")
            .Single(b => b.TextContent.Contains("Teacher"));
        teacherRow.Click();

        Assert.Equal(AppFacet.Teacher, state.Active);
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
