using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

/// <summary>
/// Tier-2 canon guard (TRC-SHELL-001, TRC-UI-CONTROLS-001): FlowDock must render exactly
/// three nav keys, in this order — Календар (calendar) · Меню (the launcher sheet) · Профіль (profile).
/// Adding or removing a key changes the shell contract and requires a deliberate design decision.
/// «Меню» replaced «Робочий простір» (#6368, docs/ui/pages/workspace/spec.md): it is a button that
/// raises the sheet, not a link to a page.
/// </summary>
public sealed class FlowDockNavGuardTests : FlowOSTestContext
{
    [Fact]
    public void FlowDock_RendersExactlyThreeNavKeys()
    {
        var cut = Render<FlowDock>();

        var keys = cut.FindAll(".dk-key");
        Assert.Equal(3, keys.Count);
    }

    [Fact]
    public void FlowDock_NavKeys_AreCalendar_Menu_Profile_InThatOrder()
    {
        var cut = Render<FlowDock>();

        var keys = cut.FindAll(".dk-key");

        Assert.Equal("/calendar", keys[0].GetAttribute("href"));
        Assert.Equal("BUTTON", keys[1].TagName);
        Assert.Contains("dk-key--menu", keys[1].GetAttribute("class") ?? string.Empty);
        Assert.Null(keys[1].GetAttribute("href"));
        Assert.Equal("/practitioner/profile", keys[2].GetAttribute("href"));
    }
}
