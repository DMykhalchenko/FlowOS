using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// #1962 — onto the shared FlowIcon washi system (was a custom 16x16 hand-drawn SVG pair,
// mismatched glyph source/weight against the bell/gear/logout cluster next to it). The two-state
// affordance (shows what you'll get on click) is preserved via a moon/sun glyph pair.
public sealed class FlowThemeSwitchTests : FlowOSTestContext
{
    [Fact]
    public void DarkTheme_ShowsTheSunGlyph_ViaSharedFlowIconSystem()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("dark");

        var cut = Render<FlowThemeSwitch>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".s-crest")));

        var icon = cut.FindComponent<FlowIcon>();
        Assert.Equal("theme-toggle", icon.Instance.Name);
        Assert.Contains("Switch to light theme", cut.Find("button").GetAttribute("aria-label"));
    }

    [Fact]
    public void LightTheme_ShowsTheMoonGlyph_ViaSharedFlowIconSystem()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");

        var cut = Render<FlowThemeSwitch>();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".s-crest")));

        var icon = cut.FindComponent<FlowIcon>();
        Assert.Equal("moon", icon.Instance.Name);
        Assert.Contains("Switch to dark theme", cut.Find("button").GetAttribute("aria-label"));
    }
}
