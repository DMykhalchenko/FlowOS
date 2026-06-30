using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace FlowOS.Tests.Component;

public sealed class DashboardRoutingTests : FlowOSTestContext
{
    [Fact]
    public void Home_Renders_Public_Landing_For_Anonymous_Visitor()
    {
        var anonymous = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, anonymous)
            .AddChildContent<Home>());

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/", navigation.Uri);
        Assert.Contains("Your name on it", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Home_Without_Auth_State_Renders_Landing()
    {
        var cut = Render<Home>();

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/", navigation.Uri);
        Assert.Single(cut.FindAll("h1"));
    }

    [Fact]
    public void Home_Redirects_Authenticated_Staff_To_Feed()
    {
        // Everyone lands in the стрічка — the universal operational surface (page-canon §6a). Staff
        // facets reach the dashboard by navigating to it, never as the default landing.
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "studio-admin"), new Claim(ClaimTypes.Role, FlowOSRoles.Host)], "test"));
        var authenticated = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authenticated)
            .AddChildContent<Home>());

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/me/feed", navigation.Uri);
        Assert.DoesNotContain("Your name on it", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Home_Redirects_Student_To_Feed()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "student")], "test"));
        var authenticated = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authenticated)
            .AddChildContent<Home>());

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/me/feed", navigation.Uri);
        Assert.DoesNotContain("Your name on it", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboard_Renders_Workspace_Heading_And_Student_Shortcuts()
    {
        Services.AddAuthorization();
        Services.AddStudioStaffPolicy();
        Services.RemoveAll<IAuthorizationService>();
        Services.AddSingleton<IAuthorizationService, AuthorizationTestSetup.AllowAuthorizationService>();

        var staff = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, "studio-owner"), new Claim(ClaimTypes.Role, FlowOSRoles.Host)], "test"));
        var authState = Task.FromResult(new AuthenticationState(staff));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DashboardPage>());

        var h1 = cut.FindAll("h1");
        Assert.Single(h1);
        Assert.Equal("Dashboard", h1[0].TextContent);

        var hrefs = cut.FindAll("a[href]")
            .Select(a => a.GetAttribute("href"))
            .ToList();

        // Student shortcuts always present.
        Assert.Contains("/discover", hrefs);
        Assert.Contains("/me/bookings", hrefs);

        // Studio hint link rendered for StudioStaff users.
        Assert.Contains("/admin/crm", hrefs);

        Assert.DoesNotContain(hrefs, h => string.IsNullOrWhiteSpace(h) || h == "#");
    }

    [Fact]
    public void Dashboard_Redirects_Student_To_Feed()
    {
        var student = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "student")], "test"));
        var authState = Task.FromResult(new AuthenticationState(student));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<DashboardPage>());

        var navigation = Services.GetRequiredService<NavigationManager>();
        Assert.Equal("http://localhost/me/feed", navigation.Uri);
        Assert.Empty(cut.FindAll("h1"));
    }
}
