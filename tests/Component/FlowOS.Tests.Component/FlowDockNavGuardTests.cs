using FlowOS.Web.Components.Shared;

namespace FlowOS.Tests.Component;

/// <summary>
/// Tier-2 canon guard (TRC-SHELL-001, TRC-UI-CONTROLS-001): FlowDock must render exactly
/// three nav keys — Робочий простір (workspace), Календар (calendar), Профіль (profile). Adding or
/// removing a key changes the shell contract and requires a deliberate design decision.
/// Робочий простір replaced Стрічка as the home key in #5335 (docs/ui/pages/workspace/spec.md).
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
    public void FlowDock_NavKeys_LinkToWorkspaceCalendarProfile()
    {
        var cut = Render<FlowDock>();

        var hrefs = cut.FindAll(".dk-key")
            .Select(el => el.GetAttribute("href"))
            .ToArray();

        Assert.Contains("/me/workspace", hrefs);
        Assert.Contains("/calendar", hrefs);
        Assert.Contains("/practitioner/profile", hrefs);
    }
}
