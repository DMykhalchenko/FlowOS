using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #1784 — the «в календар» feed cap (component-canon §6a). An anchor to the calendar where history
// continues; a forward destination (TRC-IA-NAV-001), the feed's last element.
public sealed class FlowFeedTerminusTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AsAnchor_WithLabelSubAndHref()
    {
        var cut = Render<FlowFeedTerminus>(ps => ps
            .Add(p => p.Label, "В календар")
            .Add(p => p.SubLabel, "далі — історія у календарі")
            .Add(p => p.Href, "/calendar"));

        var cap = cut.Find("a.ft-cap");
        Assert.Equal("/calendar", cap.GetAttribute("href"));
        Assert.Contains("В календар", cut.Find(".ft-label").TextContent);
        Assert.Contains("далі — історія у календарі", cut.Find(".ft-sub").TextContent);
    }

    [Fact]
    public void OmitsSub_WhenNotProvided()
    {
        var cut = Render<FlowFeedTerminus>(ps => ps
            .Add(p => p.Label, "В календар"));

        Assert.Empty(cut.FindAll(".ft-sub"));
        Assert.Equal("/calendar", cut.Find("a.ft-cap").GetAttribute("href"));  // default href
    }
}
