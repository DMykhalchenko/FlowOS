using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #6831 — component-canon §4d: every sheet closes by the same means and carries no ×. FlowSheet is the one
// mechanism, so these tests pin the contract once instead of once per sheet.
public sealed class FlowSheetTests : FlowOSTestContext
{
    private int _closed;

    private IRenderedComponent<FlowSheet> RenderSheet() => Render<FlowSheet>(p => p
        .Add(c => c.Label, "Test sheet")
        .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => _closed++))
        .AddChildContent("<p class=\"body\">content</p>"));

    [Fact]
    public void ARenderedSheet_IsAModalDialog_AndHasNoCloseButton()
    {
        var cut = RenderSheet();

        var sheet = cut.Find(".fsh-sheet");
        Assert.Equal("dialog", sheet.GetAttribute("role"));
        Assert.Equal("Test sheet", sheet.GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll("button"));
        Assert.DoesNotContain("×", sheet.TextContent);
    }

    [Fact]
    public void OpeningASheet_PutsTheDockCloseKeyUp_AndClosingItRemovesTheLayer()
    {
        var dock = Services.GetRequiredService<ShellDockState>();

        var cut = RenderSheet();

        Assert.True(dock.SheetCloseVisible);
        cut.Instance.Dispose();
        Assert.False(dock.SheetActive);
    }

    [Fact]
    public async Task TheDockKey_ClosesTheSheet()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        RenderSheet();

        await dock.CloseTopSheetAsync();

        Assert.Equal(1, _closed);
    }

    [Fact]
    public void Escape_AndAScrimTap_CloseTheSheet()
    {
        var cut = RenderSheet();

        cut.Find(".fsh-sheet").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.Find(".fsh-scrim").Click();

        // A second means after the first is a no-op: one close per open, however many gestures arrive.
        Assert.Equal(1, _closed);
    }

    [Fact]
    public void ASurfaceThatEntersItsOwnDockAfterTheSheetOpened_KeepsItsKeys()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        RenderSheet();

        dock.Enter(new DockContext(EventCallback.Empty, "Зберегти", () => { }, "Закрити"));

        Assert.True(dock.SheetActive);
        Assert.False(dock.SheetCloseVisible);
    }

    [Fact]
    public async Task ADockLayerClosedByAStaleToken_IsANoOp()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var first = dock.OpenSheet(() => Task.CompletedTask);
        dock.CloseSheet(first);

        dock.CloseSheet(first);
        await dock.CloseTopSheetAsync();

        Assert.False(dock.SheetActive);
    }
}
