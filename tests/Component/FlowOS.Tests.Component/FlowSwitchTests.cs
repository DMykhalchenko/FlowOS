// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-K7 (board KeyStyleControls): the one switch. State is aria-checked, so the consent script that flips
// only that attribute restyles it too; a locked switch is announced as locked, not merely disabled.
public sealed class FlowSwitchTests : FlowOSTestContext
{
    [Theory]
    [InlineData(true, "true")]
    [InlineData(false, "false")]
    public void Renders_AsASwitch_WithTheCheckedStateInAriaChecked(bool value, string expected)
    {
        var cut = Render<FlowSwitch>(p => p.Add(c => c.Checked, value));

        var sw = cut.Find("button.flow-switch");
        Assert.Equal("switch", sw.GetAttribute("role"));
        Assert.Equal(expected, sw.GetAttribute("aria-checked"));
    }

    [Fact]
    public void Click_RaisesOnToggle()
    {
        var clicks = 0;
        var cut = Render<FlowSwitch>(p => p.Add(c => c.OnToggle, () => clicks++));

        cut.Find("button").Click();

        Assert.Equal(1, clicks);
    }

    [Fact]
    public void Disabled_RendersTheDisabledAttribute()
    {
        var cut = Render<FlowSwitch>(p => p.Add(c => c.Disabled, true));

        Assert.True(cut.Find("button").HasAttribute("disabled"));
    }

    [Fact]
    public void Locked_IsMarkedOnTheElement_AndUnlockedIsNot()
    {
        Assert.Equal("true", Render<FlowSwitch>(p => p.Add(c => c.Locked, true)).Find("button").GetAttribute("data-locked"));
        Assert.False(Render<FlowSwitch>().Find("button").HasAttribute("data-locked"));
    }

    [Fact]
    public void UnmatchedAttributes_AndClass_ReachTheButton()
    {
        var cut = Render<FlowSwitch>(p => p
            .Add(c => c.Class, "extra")
            .AddUnmatched("aria-label", "Показати")
            .AddUnmatched("name", "leader-show"));

        var sw = cut.Find("button");
        Assert.Contains("extra", sw.ClassList);
        Assert.Equal("Показати", sw.GetAttribute("aria-label"));
        Assert.Equal("leader-show", sw.GetAttribute("name"));
    }
}
