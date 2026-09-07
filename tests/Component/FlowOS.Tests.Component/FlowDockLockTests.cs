using FlowOS.Web.Components.Shared;
using Xunit;

namespace FlowOS.Tests.Component;

// F3b — the nav-dock locks during a hard gate (page-canon §5).
public sealed class FlowDockLockTests : FlowOSTestContext
{
    [Fact]
    public void Dock_Unlocked_HasNavigableKeys_AndNoLockGlyph()
    {
        var cut = Render<FlowDock>();

        Assert.DoesNotContain("is-locked", cut.Markup);
        Assert.DoesNotContain("dock-lock", cut.Markup);
        Assert.Contains("href=\"/me/workspace\"", cut.Markup);
    }

    [Fact]
    public void Dock_Locked_DimsAndShowsLockGlyph()
    {
        var cut = Render<FlowDock>(ps => ps.Add(p => p.Locked, true));

        Assert.Contains("is-locked", cut.Markup);
        Assert.Contains("dock-lock", cut.Markup);
        Assert.Contains("aria-disabled=\"true\"", cut.Markup);
    }
}
