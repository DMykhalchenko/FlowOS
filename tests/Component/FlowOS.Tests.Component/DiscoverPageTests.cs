using FlowOS.Web.Components.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #1986 — Discover is no longer a standalone calendar page; it is a flow-feed group in the Стрічка ring.
// The /discover route survives only as a redirect to the feed with Discover pre-activated, so existing
// inbound links (dashboard, profile, membership, feed-assist) keep working.
public sealed class DiscoverPageTests : FlowOSTestContext
{
    [Fact]
    public void DiscoverPage_RedirectsToFeed_WithDiscoverGroupPreactivated()
    {
        var cut = Render<DiscoverPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/me/feed?group=discover", nav.Uri);
    }
}
