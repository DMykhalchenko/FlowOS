using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #5953 — /practitioner/host-leases is folded: the grantee's leases are the «Оренда приміщень» feed cell, and
// this route survives only as a redirect (page-canon §6, the ProductListPage shape). What the page used to
// do is now covered where it lives: the grantee's dock keys and their actor check in HostLeaseDetailTests
// (Side=Grantee), the row's own projection in LeasedHallFeedItemTests, the cell's read in
// LeasedHallsFeedSourceTests.
public sealed class HostLeasesPageTests : FlowOSTestContext
{
    [Fact]
    public void Route_RedirectsToTheFeedCell()
    {
        Render<HostLeasesPage>();

        var nav = Services.GetRequiredService<NavigationManager>();

        // The GROUP (and, since #6296, the sub-VIEW) matters, not just "somewhere in the feed": a redirect
        // to a bare /me/feed would land on «Актуальне» and the offer the link was followed for would be
        // nowhere on screen.
        Assert.EndsWith($"/me/feed?group={FeedGroupPolicy.StudioRelationsId}&view={FeedGroupPolicy.ViewLeases}", nav.Uri);
    }
}
