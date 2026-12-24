using Bunit;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #6831 — component-canon §4d: every sheet closes by the same means and carries no × and no dock key. FlowSheet is the one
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

    // D52-D1 (#10828): from 1024 px the sheet is the right-hand panel BY DEFAULT — what the CSS does with `.fsh-sheet:not(.fsh-sheet--centered)`; the one exception says so with Centered.
    [Fact]
    public void ASheet_IsThePanelByDefault_AndOnlyACenteredOneCarriesTheCenteredClass()
    {
        var plain = RenderSheet();
        var centered = Render<FlowSheet>(p => p
            .Add(c => c.Label, "Confirm")
            .Add(c => c.Centered, true)
            .Add(c => c.OnClose, EventCallback.Factory.Create(this, () => _closed++))
            .AddChildContent("<p>content</p>"));

        Assert.DoesNotContain("fsh-sheet--centered", plain.Find(".fsh-sheet").ClassList);
        Assert.Contains("fsh-sheet--centered", centered.Find(".fsh-sheet").ClassList);
    }

    [Fact]
    public void OpeningASheet_LeavesTheDockUntouched()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(new DockContext(EventCallback.Empty, "Зберегти", () => { }, "Закрити"));

        RenderSheet();

        Assert.True(dock.ContextActive);
        Assert.Equal("Зберегти", dock.Current!.SaveLabel);
    }

    [Fact]
    public void Escape_AndAScrimTap_CloseTheSheet()
    {
        var cut = RenderSheet();

        cut.Find(".fsh-sheet").KeyDown(new KeyboardEventArgs { Key = "Escape" });
        cut.Find(".fsh-scrim").Click();

        // #13404: this owner keeps the sheet up, so the second means asks again (FlowSheetCloseRequestTests pins the one request in flight).
        Assert.Equal(2, _closed);
    }
}
