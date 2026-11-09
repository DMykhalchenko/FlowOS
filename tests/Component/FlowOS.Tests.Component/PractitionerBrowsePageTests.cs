using FlowOS.Web.Components.Pages.Admin;
using FlowOS.Web.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #8328 (owner 2026-10-22) — /admin/practitioners is not a screen: the space's people are the settings-tree item «Ведучі», so the route is only a redirect to it.
public sealed class PractitionerBrowsePageTests : FlowOSTestContext
{
    [Fact]
    public void PractitionerBrowsePage_RedirectsToTheLeadersOfTheSettingsTree()
    {
        Render<PractitionerBrowsePage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith(SettingsDeepLinks.LeadersRoute, nav.Uri);
    }
}
