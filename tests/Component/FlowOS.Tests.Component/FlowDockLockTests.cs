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
        Assert.Contains("href=\"/calendar\"", cut.Markup);
        Assert.False(cut.Find(".dk-key--menu").HasAttribute("disabled"));
    }

    [Fact]
    public void Dock_Locked_DimsAndShowsLockGlyph()
    {
        var cut = Render<FlowDock>(ps => ps.Add(p => p.Locked, true));

        Assert.Contains("is-locked", cut.Markup);
        Assert.Contains("dock-lock", cut.Markup);
        Assert.Contains("aria-disabled=\"true\"", cut.Markup);
    }

    // #6368 — the launcher sheet cannot be raised past a hard gate: «Меню» is a button, so the
    // pointer-events rule that stops the two links does not stop a keyboard press; disabled does.
    [Fact]
    public void Dock_Locked_MenuKeyIsDisabled_AndRaisesNoSheet()
    {
        var cut = Render<FlowDock>(ps => ps.Add(p => p.Locked, true));

        var menu = cut.Find(".dk-key--menu");
        Assert.True(menu.HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".ls-sheet"));
    }

    // #6289 — the lock's reason used to be a title= on an aria-hidden span: nobody on touch saw it and
    // no screen reader reached it. It is the glyph's accessible name now.
    [Fact]
    public void Dock_Locked_LockGlyphCarriesTheHintAsItsAccessibleName_NotATitle()
    {
        var cut = Render<FlowDock>(ps => ps
            .Add(p => p.Locked, true)
            .Add(p => p.LockedHint, "Finish setup first"));

        var glyph = cut.Find(".dock-lock");
        Assert.Equal("img", glyph.GetAttribute("role"));
        Assert.Equal("Finish setup first", glyph.GetAttribute("aria-label"));
        Assert.Null(glyph.GetAttribute("aria-hidden"));
        Assert.Null(glyph.GetAttribute("title"));
    }
}
