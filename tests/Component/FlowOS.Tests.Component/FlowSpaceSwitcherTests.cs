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
    public void StudentOnly_TeacherAndStudioTabsLocked()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(3, tabs.Count);
        var teacher = tabs.Single(t => t.TextContent.Contains("Teacher"));
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.Contains("is-locked", teacher.GetAttribute("class") ?? "");
        Assert.Contains("is-locked", studio.GetAttribute("class") ?? "");
    }

    [Fact]
    public void TeacherOnly_TeacherTabUnlocked_StudioLocked()
    {
        var cut = RenderSwitcher([FlowOSRoles.Teacher]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(3, tabs.Count);
        var teacher = tabs.Single(t => t.TextContent.Contains("Teacher"));
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.DoesNotContain("is-locked", teacher.GetAttribute("class") ?? "");
        Assert.Contains("is-locked", studio.GetAttribute("class") ?? "");
    }

    [Fact]
    public void StudentAndTeacher_StudioRemainsLocked()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student, FlowOSRoles.Teacher]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(3, tabs.Count);
        Assert.Contains(tabs, t => t.TextContent.Contains("Student"));
        Assert.Contains(tabs, t => t.TextContent.Contains("Teacher"));
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.Contains("is-locked", studio.GetAttribute("class") ?? "");
    }

    [Fact]
    public void NoFacetRoles_AllThreeTabsShown_TeacherAndStudioLocked()
    {
        var cut = RenderSwitcher([]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(3, tabs.Count);
        var teacher = tabs.Single(t => t.TextContent.Contains("Teacher"));
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.Contains("is-locked", teacher.GetAttribute("class") ?? "");
        Assert.Contains("is-locked", studio.GetAttribute("class") ?? "");
    }

    [Fact]
    public void HostRole_StudioTabUnlocked()
    {
        var cut = RenderSwitcher([FlowOSRoles.Host]);

        var tabs = cut.FindAll("a.flow-space-option");
        Assert.Equal(3, tabs.Count);
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.DoesNotContain("is-locked", studio.GetAttribute("class") ?? "");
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
    public void HostStaffLocked_WhenUserHasNoHostRole()
    {
        var cut = RenderSwitcher([FlowOSRoles.Student]);

        var tabs = cut.FindAll("a.flow-space-option");
        var studio = tabs.Single(t => t.TextContent.Contains("Studio"));
        Assert.Contains("is-locked", studio.GetAttribute("class") ?? "");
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
