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

    // #13842 — the system can change the theme of the page after the glyph was drawn.
    [Fact]
    public void APress_TurnsTheThemeOnScreen_NotTheOneTheGlyphWasDrawnFor()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetResult("dark");
        var set = JSInterop.SetupVoid("flowosTheme.set", _ => true);
        set.SetVoidResult();
        var cut = Render<FlowThemeSwitch>();
        cut.WaitForAssertion(() => Assert.Equal("theme-toggle", cut.FindComponent<FlowIcon>().Instance.Name));

        JSInterop.Setup<string>("flowosTheme.get").SetResult("light");
        cut.Find("button").Click();

        Assert.Equal("dark", Assert.Single(set.Invocations).Arguments[0]);
        Assert.Equal("theme-toggle", cut.FindComponent<FlowIcon>().Instance.Name);
    }
}
