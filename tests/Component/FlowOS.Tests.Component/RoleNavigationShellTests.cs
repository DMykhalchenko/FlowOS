using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class RoleNavigationShellTests : FlowOSTestContext
{
    public RoleNavigationShellTests()
        => Services.AddScoped<IActiveFacetStore, DefaultActiveFacetStore>();

    [Fact]
    public async Task StudentOnly_NoTeacherOrHostButtons()
    {
        var authState = BuildAuthState([FlowOSRoles.Student]);
        var cut = Render<RoleNavigationShell>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("a.rns-link").Count > 0);

        var links = cut.FindAll("a.rns-link");
        Assert.All(links, l => Assert.Contains("rns-link--student", l.GetAttribute("class") ?? ""));
        Assert.DoesNotContain(links, l => (l.GetAttribute("class") ?? "").Contains("rns-link--teacher"));
        Assert.DoesNotContain(links, l => (l.GetAttribute("class") ?? "").Contains("rns-link--host"));
    }

    [Fact]
    public async Task TeacherRole_ShowsTeacherButtons_NoHostButtons()
    {
        var authState = BuildAuthState([FlowOSRoles.Teacher]);
        var cut = Render<RoleNavigationShell>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("a.rns-link").Count > 0);

        var links = cut.FindAll("a.rns-link");
        Assert.All(links, l => Assert.Contains("rns-link--teacher", l.GetAttribute("class") ?? ""));
        Assert.DoesNotContain(links, l => (l.GetAttribute("class") ?? "").Contains("rns-link--host"));
    }

    [Fact]
    public async Task MultiFacet_ShowsFacetSwitcher()
    {
        var authState = BuildAuthState([FlowOSRoles.Student, FlowOSRoles.Teacher]);
        var cut = Render<RoleNavigationShell>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("div.facet-switcher").Count > 0);

        Assert.Single(cut.FindAll("div.facet-switcher"));
        Assert.Equal(2, cut.FindAll("button.facet-btn").Count);
    }

    [Fact]
    public async Task SwitchFacet_UpdatesNavigationItems()
    {
        var authState = BuildAuthState([FlowOSRoles.Student, FlowOSRoles.Teacher]);
        var cut = Render<RoleNavigationShell>(p => p.AddCascadingValue(authState));

        await cut.WaitForStateAsync(() => cut.FindAll("a.rns-link--student").Count > 0);
        Assert.NotEmpty(cut.FindAll("a.rns-link--student"));

        var teacherBtn = cut.FindAll("button.facet-btn")
            .First(b => b.TextContent.Contains("Teacher"));
        teacherBtn.Click();

        await cut.WaitForStateAsync(() => cut.FindAll("a.rns-link--teacher").Count > 0);
        Assert.NotEmpty(cut.FindAll("a.rns-link--teacher"));
        Assert.Empty(cut.FindAll("a.rns-link--student"));
    }

    private static Task<AuthenticationState> BuildAuthState(IEnumerable<string> roles)
    {
        var claims = new List<Claim> { new(ClaimTypes.Name, "Test User") };
        foreach (var role in roles)
            claims.Add(new(ClaimTypes.Role, role));
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        return Task.FromResult(new AuthenticationState(user));
    }
}
