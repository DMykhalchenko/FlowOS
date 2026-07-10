using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Feed;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2322 — /practitioner/spaces' per-collaboration "Take slot" tiles fold into the practitioner Стрічка's
// new «Простори» feed group; each unclaimed open slot is now a feed item with «Зайняти» as its next-move
// action (SpacesFeedSourceTests / FeedPageSpacesTests). This route survives only as a deep-link fallback.
public sealed class SpacesPageTests : FlowOSTestContext
{
    [Fact]
    public void SpacesPage_RedirectsToFeedSpacesGroup()
    {
        var cut = Render<SpacesPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith($"/me/feed?group={FeedGroupPolicy.SpacesId}", nav.Uri);
    }
}
