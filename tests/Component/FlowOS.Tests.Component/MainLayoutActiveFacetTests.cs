using System.Linq;
using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N1 / #9332 (layer 3) — no route and no deep link changes a facet any more. #1936 made a bookmark to /practitioner/schedule open on
// Teacher and #4793 narrowed that to the first mount; both are gone with the active role: the shell restores what it restored before (the
// person's stored choice, else the consumer default) and a route is never read as «a switch into a space».
public sealed class MainLayoutActiveFacetTests : FlowOSTestContext
{
    public MainLayoutActiveFacetTests()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
    }

    [Theory]
    [InlineData("practitioner/schedule", FlowOSRoles.Teacher)]
    [InlineData("admin/crm", FlowOSRoles.Host)]
    [InlineData("settings?active=teach-disciplines", FlowOSRoles.Teacher)]
    [InlineData("settings?active=space-profile", FlowOSRoles.Host)]
    [InlineData("practitioner/venues", FlowOSRoles.Host)]
    public void ADeepLink_NeverSetsTheFacet_TheRouteIsNotASwitch(string path, string role)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);

        RenderShell(role);

        Assert.Equal(AppFacet.Student, Services.GetRequiredService<ActiveFacetState>().Active);
    }

    [Fact]
    public void NavigationAfterMount_AcrossEveryRouteClass_NeverMovesTheFacet()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("me/feed");

        RenderShell(FlowOSRoles.Host, FlowOSRoles.Teacher);
        var before = Services.GetRequiredService<ActiveFacetState>().Active;

        string[] routes =
        [
            "practitioner/schedule",
            "admin/crm",
            "me/bookings",
            "discover",
            "me/notifications",
            "practitioner/profile",
            "calendar",
            "account/security",
            "me/settings",
            "settings?active=teach-disciplines",
        ];

        foreach (var route in routes)
        {
            nav.NavigateTo(route);
            Assert.Equal(before, Services.GetRequiredService<ActiveFacetState>().Active);
        }
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(params string[] roles) => RenderShell(false, roles);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderShell(bool withAccountScreen, params string[] roles)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Test user"),
            new Claim("tenant_id", Guid.NewGuid().ToString()),
            .. roles.Select(role => new Claim(ClaimTypes.Role, role)),
        ], "test"));

        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MainLayout>(layout => layout
                .Add(p => p.Body, (RenderFragment)(builder =>
                {
                    if (withAccountScreen)
                    {
                        builder.OpenComponent<FlowOS.Web.Components.Pages.Account.AccountPage>(0);
                        builder.CloseComponent();
                    }
                    else
                    {
                        builder.AddContent(0, "Page body");
                    }
                }))));
    }
}
