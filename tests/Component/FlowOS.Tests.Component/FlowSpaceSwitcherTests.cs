using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class FlowSpaceSwitcherTests : FlowOSTestContext
{
    [Fact]
    public void StudentOnly_ShowsStudentTab_AndNoOthers()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Single(tabs);
        Assert.Contains("Student", tabs[0].TextContent);
    }

    [Fact]
    public void TeacherOnly_ShowsTeacherTab_AndNoOthers()
    {
        var cut = RenderSwitcher([FlowOSRoles.Teacher]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Single(tabs);
        Assert.Contains("Teacher", tabs[0].TextContent);
    }

    [Fact]
    public void StudentAndTeacher_ShowsBothTabs()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student, FlowOSRoles.Teacher]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(2, tabs.Count);
        Assert.Contains(tabs, t => t.TextContent.Contains("Student"));
        Assert.Contains(tabs, t => t.TextContent.Contains("Teacher"));
    }

    [Fact]
    public void NoFacetRoles_NoTabsRendered()
    {
        var cut = RenderSwitcher([]);

        Assert.Empty(cut.FindAll("a.flow-space-option"));
    }

    [Fact]
    public void HostRole_ShowsStudioTab()
    {
        var cut = RenderSwitcher([FlowOSRoles.Host]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Single(tabs);
        Assert.Contains("Studio", tabs[0].TextContent);
    }

    [Fact]
    public void TeacherTab_IsActive_OnPractitionerRoute()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("practitioner/profile");

        var cut = RenderSwitcher([FlowOSRoles.Student, FlowOSRoles.Teacher]);

        var teacherTab = cut.FindAll("a.flow-space-option")
            .Single(t => t.TextContent.Contains("Teacher"));

        Assert.Equal("page", teacherTab.GetAttribute("aria-current"));
    }

    [Fact]
    public void StudentTab_IsActive_OnDashboard()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("dashboard");

        var cut = RenderSwitcher([FlowOSRoles.Student, FlowOSRoles.Teacher]);

        var studentTab = cut.FindAll("a.flow-space-option")
            .Single(t => t.TextContent.Contains("Student"));

        Assert.Equal("page", studentTab.GetAttribute("aria-current"));
    }

    [Fact]
    public void HostStaffIsAbsent_WhenUserHasNoHostRole()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.DoesNotContain(tabs, t => t.TextContent.Contains("Studio"));
    }

    private IRenderedComponent<FlowSpaceSwitcher> RenderSwitcher(IEnumerable<string> roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Test user") };
        foreach (var role in roles)
            claims.Add(new Claim(ClaimTypes.Role, role));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<FlowSpaceSwitcher>(parameters => parameters
            .AddCascadingValue(authState));
    }
}
