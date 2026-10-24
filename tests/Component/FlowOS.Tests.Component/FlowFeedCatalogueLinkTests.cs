using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #8449 — «Знайти ще заняття ›», the last row of a feed cell (boards Actual, ActualStudent, DeskActual, Favorites):
// a forward door to the public catalogue.
public sealed class FlowFeedCatalogueLinkTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AnAnchorToTheCatalogue_WithTheLabel()
    {
        var cut = Render<FlowFeedCatalogueLink>(ps => ps.Add(p => p.Label, "Знайти ще заняття ›"));

        var link = cut.Find("a.fcl-pill");
        Assert.Equal("/practitioners", link.GetAttribute("href"));
        Assert.Equal("Знайти ще заняття ›", link.TextContent);
    }
}
