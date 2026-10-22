using System.Security.Claims;
using Bunit;
using FlowOS.Web.Components.Pages.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6951 — the three retired per-facet rings survive as redirects into /settings, each translating its OWN old
// `?active=` ids (the same old id means different things on different routes) and carrying every other query
// parameter. The id map itself is held to the spec by SettingsDeepLinksTests; this is the component that applies it.
public sealed class LegacySettingsRoutesTests : FlowOSTestContext
{
    [Theory]
    [InlineData("/me/settings", "/settings")]
    [InlineData("/account/settings", "/settings")]
    [InlineData("/account/settings?messenger=connected", "/settings?messenger=connected")]
    [InlineData("/me/settings?active=personalInfo", "/settings?active=profile")]
    [InlineData("/me/settings?active=payments", "/settings?active=payment-methods")]
    [InlineData("/practitioner/settings?active=disciplines", "/settings?active=teach-disciplines")]
    [InlineData("/practitioner/settings?active=googleCalendar&google=connected", "/settings?active=google-calendar&google=connected")]
    [InlineData("/practitioner/settings?active=subscription", "/settings?active=teacher-subscription")]
    [InlineData("/practitioner/settings?active=payments", "/settings?active=teacher-payments")]
    [InlineData("/admin/settings?active=subscription", "/settings?active=space-subscription")]
    [InlineData("/admin/settings?active=studio", "/settings?active=space-profile")]
    [InlineData("/admin/settings?active=disciplines", "/settings?active=space-disciplines")]
    [InlineData("/admin/settings?active=integrations", "/settings?active=integrations")]
    [InlineData("/admin/settings?messenger=connected", "/settings?messenger=connected")]
    // An id this route never had is dropped rather than echoed into the new tree.
    [InlineData("/me/settings?active=studio", "/settings")]
    public void EachLegacyRoute_RedirectsIntoTheUnifiedTree(string from, string expectedPathAndQuery)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(from);

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([], "test")))))
            .AddChildContent<LegacySettingsRoutes>());

        Assert.EndsWith(expectedPathAndQuery, nav.Uri, StringComparison.Ordinal);
    }

    // #8355 — the component is only reachable at the routes it declares: rendering it directly (above) would pass
    // even for an address nobody routes to, which is exactly how /account/settings answered 404.
    [Theory]
    [InlineData("/account/settings")]
    [InlineData("/me/settings")]
    [InlineData("/practitioner/settings")]
    [InlineData("/admin/settings")]
    public void TheRetiredRingsAreRoutedToTheRedirect(string route)
    {
        var routes = typeof(LegacySettingsRoutes)
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Components.RouteAttribute), inherit: false)
            .Cast<Microsoft.AspNetCore.Components.RouteAttribute>()
            .Select(a => a.Template);

        Assert.Contains(route, routes);
    }

    // #8355 — the security deep link goes straight to the unified tree (not via /me/settings) and keeps the status
    // query the Google/Facebook link handlers redirect with (#2312), or the banner never renders.
    [Theory]
    [InlineData("/account/settings/security", "/settings?active=security")]
    [InlineData("/account/settings/security?success=unlinked", "/settings?active=security&success=unlinked")]
    public void AccountSecurityRoute_RedirectsToTheSecurityCategory_KeepingTheQuery(string from, string expectedPathAndQuery)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(from);

        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity([], "test")))))
            .AddChildContent<FlowOS.Web.Components.Pages.Account.SecuritySettingsPage>());

        Assert.EndsWith(expectedPathAndQuery, nav.Uri, StringComparison.Ordinal);
    }
}
