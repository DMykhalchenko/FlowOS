using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

/// <summary>
/// Tier-2 canon guard (TRC-SHELL-001, TRC-UI-CONTROLS-001): FlowDock must render exactly
/// three nav keys, in this order — Актуальне (the feed) · Меню (the launcher sheet) · Календар (calendar).
/// Adding or removing a key changes the shell contract and requires a deliberate design decision.
/// «Меню» replaced «Робочий простір» (#6368, docs/ui/pages/workspace/spec.md): it is a button that
/// raises the sheet, not a link to a page. «Профіль» left the dock for the header account menu and
/// «Актуальне» returned to it as a key (#6944, epic #6941).
/// </summary>
public sealed class FlowDockNavGuardTests : FlowOSTestContext
{
    [Fact]
    public void FlowDock_RendersExactlyThreeNavKeys()
    {
        var cut = Render<FlowDock>();

        var keys = cut.FindAll(".dk-key:not(.dk-key--actions)");
        Assert.Equal(3, keys.Count);
    }

    [Fact]
    public void FlowDock_NavKeys_AreActual_Calendar_Menu_InThatOrder()
    {
        var cut = Render<FlowDock>();

        var keys = cut.FindAll(".dk-key");

        Assert.Equal("/me/feed", keys[0].GetAttribute("href"));
        Assert.Equal("/calendar", keys[1].GetAttribute("href"));
        Assert.Equal("BUTTON", keys[2].TagName);
        Assert.Contains("dk-key--menu", keys[2].GetAttribute("class") ?? string.Empty);
        Assert.Null(keys[2].GetAttribute("href"));
    }

    [Fact]
    public void FlowDock_HasNoProfileKey()
    {
        var cut = Render<FlowDock>();

        Assert.DoesNotContain(cut.FindAll(".dk-key"), k =>
            k.GetAttribute("href") is "/me/profile" or "/practitioner/profile");
    }
}
