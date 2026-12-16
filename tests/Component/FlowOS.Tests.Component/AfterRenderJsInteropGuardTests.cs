using Bunit;
using FlowOS.Web.Components.Shared;
using Microsoft.JSInterop;
using Xunit;

namespace FlowOS.Tests.Component;

// #11152 (BL0016, SDK 11): a JS call made from OnAfterRenderAsync with no try/catch took the circuit down when the browser had already gone
// (JSDisconnectedException) or the page lacked the script (JSException) — the same shape as #8021 / #2702. These pin the components that now
// answer both by leaving their default in place. Each test fails with the try/catch removed.
public sealed class AfterRenderJsInteropGuardTests : FlowOSTestContext
{
    [Fact]
    public void FlowThemeSwitch_WhenTheCircuitIsGone_KeepsItsLightDefault()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetException(new JSDisconnectedException("circuit already gone"));

        var cut = Render<FlowThemeSwitch>();

        Assert.Contains("Switch to dark theme", cut.Find("button").GetAttribute("aria-label"));
    }

    [Fact]
    public void FlowThemeSwitch_WhenThePageHasNoThemeScript_KeepsItsLightDefault()
    {
        JSInterop.Setup<string>("flowosTheme.get").SetException(new JSException("flowosTheme is not defined"));

        var cut = Render<FlowThemeSwitch>();

        Assert.Contains("Switch to dark theme", cut.Find("button").GetAttribute("aria-label"));
    }

    [Fact]
    public void GalleryTileGrid_WhenTheCircuitIsGone_StillRenders()
    {
        JSInterop.SetupVoid("flowosGalleryReorder.attach", _ => true).SetException(new JSDisconnectedException("circuit already gone"));
        JSInterop.SetupVoid("flowosGalleryReorder.detach", _ => true).SetVoidResult();

        var cut = Render<GalleryTileGrid>(p => p.Add(c => c.Refs, ["a", "b"]));

        Assert.NotNull(cut.Find("*"));
    }

    [Fact]
    public void GalleryTileGrid_WhenThePageHasNoReorderScript_StillRenders()
    {
        JSInterop.SetupVoid("flowosGalleryReorder.attach", _ => true).SetException(new JSException("flowosGalleryReorder is not defined"));
        JSInterop.SetupVoid("flowosGalleryReorder.detach", _ => true).SetVoidResult();

        var cut = Render<GalleryTileGrid>(p => p.Add(c => c.Refs, ["a", "b"]));

        Assert.NotNull(cut.Find("*"));
    }
}
