// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components.Web;
using Xunit;

namespace FlowOS.Tests.Component;

// #14115 (boards EventStoryStyle, DeskEventStory)
public sealed class FlowSwatchesTests : FlowOSTestContext
{
    private static readonly FlowSwatches.Swatch[] Items = [new("White", [(0, "#ffffff")]), new("Green", [(0, "#8a9a6a"), (1, "#3d4f2a")]), new("Dark", [(0, "#2a2620")])];

    [Fact]
    public void EveryColour_HasAName_AndOneIsChosen()
    {
        var cut = Render<FlowSwatches>(p => p.Add(c => c.Items, Items).Add(c => c.ActiveIndex, 1).Add(c => c.AriaLabel, "Colour"));
        var radios = cut.FindAll("[role=radio]");

        Assert.Equal(["White", "Green", "Dark"], radios.Select(r => r.GetAttribute("aria-label")));
        Assert.Equal(["false", "true", "false"], radios.Select(r => r.GetAttribute("aria-checked")));
        Assert.Equal(["-1", "0", "-1"], radios.Select(r => r.GetAttribute("tabindex")));
        Assert.Equal("#ffffff", radios[0].QuerySelector("circle")!.GetAttribute("fill"));
        Assert.StartsWith("url(#", radios[1].QuerySelector("circle")!.GetAttribute("fill"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ArrowRight", 0)]
    [InlineData("ArrowLeft", 1)]
    public void TheArrows_GoRound(string key, int expected)
    {
        JSInterop.SetupVoid("flowSegmentedFocus", _ => true).SetVoidResult();
        var picked = -1;
        var cut = Render<FlowSwatches>(p => p.Add(c => c.Items, Items).Add(c => c.ActiveIndex, 2).Add(c => c.ActiveIndexChanged, i => picked = i));

        cut.Find("[role=radiogroup]").KeyDown(new KeyboardEventArgs { Key = key });

        Assert.Equal(expected, picked);
        Assert.Equal(expected, Assert.Single(JSInterop.Invocations["flowSegmentedFocus"]).Arguments[1]);
    }

    [Fact]
    public void WithNoneChosen_TheFirstIsReachedByTheKeyboard()
    {
        var cut = Render<FlowSwatches>(p => p.Add(c => c.Items, Items).Add(c => c.ActiveIndex, -1));

        Assert.Empty(cut.FindAll(".fsw-item--on"));
        Assert.Equal("0", cut.FindAll("[role=radio]")[0].GetAttribute("tabindex"));
    }
}
