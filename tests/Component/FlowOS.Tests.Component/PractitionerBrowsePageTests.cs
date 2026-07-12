using FlowOS.Web.Components.Pages.Admin;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2543 (epic #2473) — /admin/practitioners is no longer a screen. The practitioners a studio might work
// with are a feed cell («Практики»), scoped by the STUDIO's welcomed disciplines. The route survives only
// as a redirect so existing links land on the cell.
//
// The tests this file replaces asserted the retired page's chrome (flat line-rows, a configure prompt, an
// access-unavailable panel). They were true of a surface that no longer exists — keeping them would have
// meant keeping the surface alive in the test suite alone.
public sealed class PractitionerBrowsePageTests : FlowOSTestContext
{
    [Fact]
    public void PractitionerBrowsePage_RedirectsToTheFeedPractitionersCell()
    {
        Render<PractitionerBrowsePage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith($"/me/feed?group={FeedGroupPolicy.PractitionersId}", nav.Uri);
    }
}
