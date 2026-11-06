// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K7 (board KeyStyleControls): the one slider is a native range input; the range and value reach the element,
// a caller's own class rides along with the component's (app.js finds the crop rail by fu-zoom-range), and the
// filled part is written by app.js, not by an inline style (CSP).
public sealed class FlowSliderTests : FlowOSTestContext
{
    [Fact]
    public void Renders_ANativeRange_WithTheRangeAndValue()
    {
        var cut = Render<FlowSlider>(p => p.Add(c => c.Min, 1).Add(c => c.Max, 500).Add(c => c.Step, 1).Add(c => c.Value, 120));

        var input = cut.Find("input[type=range].flow-slider");
        Assert.Equal("1", input.GetAttribute("min"));
        Assert.Equal("500", input.GetAttribute("max"));
        Assert.Equal("120", input.GetAttribute("value"));
        Assert.False(input.HasAttribute("style"));
    }

    [Fact]
    public void CallersClass_RidesAlongWithTheComponents_AndOtherAttributesReachTheInput()
    {
        var cut = Render<FlowSlider>(p => p
            .AddUnmatched("class", "fu-zoom-range")
            .AddUnmatched("data-stage", "stage-1")
            .AddUnmatched("aria-label", "Масштаб"));

        var input = cut.Find("input");
        Assert.Contains("flow-slider", input.ClassList);
        Assert.Contains("fu-zoom-range", input.ClassList);
        Assert.Equal("stage-1", input.GetAttribute("data-stage"));
        Assert.Equal("Масштаб", input.GetAttribute("aria-label"));
    }
}
