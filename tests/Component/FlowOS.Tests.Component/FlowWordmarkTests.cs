using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

public sealed class FlowWordmarkTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AccessibleWordmark_WithThemeableCurrentColorPaths()
    {
        var cut = Render<FlowWordmark>();

        var svg = cut.Find("svg.flow-wordmark");
        Assert.Equal("FlowOS", svg.GetAttribute("aria-label"));
        Assert.Equal("img", svg.GetAttribute("role"));

        // currentColor is what lets the washi ink token theme the mark per [data-theme].
        var paths = cut.FindAll("path");
        Assert.NotEmpty(paths);
        Assert.All(paths, p => Assert.Equal("currentColor", p.GetAttribute("fill")));

        Assert.DoesNotContain("忍", cut.Markup);   // no kanji (brand-mark.md)
    }

    [Theory]
    [InlineData(FlowWordmarkSize.Nav, "flow-wordmark-nav")]
    [InlineData(FlowWordmarkSize.Header, "flow-wordmark-header")]
    [InlineData(FlowWordmarkSize.Splash, "flow-wordmark-splash")]
    public void AppliesOpticalSizeClass(FlowWordmarkSize size, string expectedClass)
    {
        var cut = Render<FlowWordmark>(parameters => parameters.Add(c => c.Size, size));

        Assert.Contains(expectedClass, cut.Find("svg.flow-wordmark").GetAttribute("class"));
    }
}
