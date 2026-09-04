// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Pages;

namespace FlowOS.Tests.Component;

// #5096 — the footer's 15 links sat in one flat, unordered, unlabelled row (1040x135px over two
// wrapped lines) and read as unfinished. They are now four labelled clusters. These tests guard
// the two decisions, not the CSS: that every cluster is labelled, and that no cluster member is a
// non-destination.
public sealed class LandingFooterGroupingTests : FlowOSTestContext
{
    [Fact]
    public void FooterLinks_AreGroupedIntoLabelledClusters()
    {
        var cut = Render<Home>();

        var groups = cut.FindAll(".lp-footer-links .lp-footer-group");
        Assert.Equal(4, groups.Count);

        // Each cluster carries BOTH a visible title and an accessible name. A cluster labelled only
        // visually is not grouped for a screen reader, which is most of the point of grouping.
        Assert.All(groups, g =>
        {
            Assert.Equal("NAV", g.NodeName);
            Assert.False(string.IsNullOrWhiteSpace(g.GetAttribute("aria-label")));
            Assert.False(string.IsNullOrWhiteSpace(g.QuerySelector(".lp-footer-group-title")?.TextContent));
        });
    }

    // The `data-coming-soon` spans ("Наша теза", "Відкритий код") are removed rather than regrouped:
    // #4911 had already demoted them from <a> to non-interactive <span> because a link that goes
    // nowhere reads worse than a 404, and that fix is not available twice — inside a LABELLED
    // cluster the label itself promises its members are destinations.
    [Fact]
    public void NoClusterMemberIsANonDestination()
    {
        var cut = Render<Home>();

        var footer = cut.Find("footer.lp-footer");
        Assert.Empty(footer.QuerySelectorAll("[data-coming-soon]"));

        foreach (var member in footer.QuerySelectorAll(".lp-footer-group .lp-link"))
        {
            // The cookie manager is the one deliberate non-<a>: it opens the consent manager in
            // place (component-canon §12), so it is a real control, not a dead link.
            if (member.NodeName == "BUTTON")
            {
                Assert.True(member.HasAttribute("data-cc-open"));
                continue;
            }

            var href = member.GetAttribute("href");
            Assert.False(string.IsNullOrWhiteSpace(href) || href == "#",
                $"Footer cluster member '{member.TextContent.Trim()}' has no destination.");
        }
    }

    [Fact]
    public void EveryFooterDestinationIsReachedExactlyOnce()
    {
        var cut = Render<Home>();

        var hrefs = cut.FindAll("footer.lp-footer .lp-footer-group a[href]")
            .Select(a => a.GetAttribute("href")!)
            .ToArray();

        Assert.Equal(12, hrefs.Length);
        Assert.Equal(hrefs.Length, hrefs.Distinct(StringComparer.Ordinal).Count());
    }
}
