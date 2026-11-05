using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D52-K5 (boards DockActions, DockActionsOpen, DockActions360): the fourth dock key «Дії» exists only for a screen that registered page actions; tapping it raises the column, which closes on its ✕, the background and Escape.
public sealed class FlowDockActionsKeyTests : FlowOSTestContext
{
    private ShellActionsState Register(bool filter = true, params DockPageAction[] actions)
    {
        var state = Services.GetRequiredService<ShellActionsState>();
        state.Set(this, "t", new DockPageActions(actions, filter ? EventCallback.Factory.Create(this, () => { }) : default));
        return state;
    }

    [Fact]
    public void WithoutRegisteredActions_TheDockHasThreeKeys_AndNoActionsKey()
    {
        var cut = Render<FlowDock>();

        Assert.Equal(3, cut.FindAll(".dk-key").Count);
        Assert.Empty(cut.FindAll(".dk-key--actions"));
    }

    [Fact]
    public void WithRegisteredActions_TheFourthKeyStandsLast_AfterMenu()
    {
        Register(true, new DockPageAction("Записати платіж", "plus", Create: true));

        var cut = Render<FlowDock>();
        var keys = cut.FindAll(".dk-key");

        Assert.Equal(4, keys.Count);
        Assert.Contains("dk-key--menu", keys[2].GetAttribute("class") ?? string.Empty);
        Assert.Contains("dk-key--actions", keys[3].GetAttribute("class") ?? string.Empty);
        Assert.Contains("dock--four", cut.Find(".dock").GetAttribute("class") ?? string.Empty);
    }

    [Fact]
    public void Tapping_TheKey_RaisesTheColumn_PageActionsFirst_FilterLast_AndTheKeyIsPressed()
    {
        Register(true, new DockPageAction("Записати платіж", "plus", Create: true), new DockPageAction("Надіслати посилання", "link", Href: "/admin/payments/checkout"));
        var cut = Render<FlowDock>();

        cut.Find(".dk-key--actions").Click();

        var plaques = cut.FindAll(".dka-plaque").Select(p => p.TextContent).ToList();
        Assert.Equal(["Записати платіж", "Надіслати посилання", "Filter"], plaques);
        Assert.Contains("dka-plaque--create", cut.FindAll(".dka-plaque")[0].GetAttribute("class") ?? string.Empty);
        Assert.Contains("is-on", cut.Find(".dk-key--actions").GetAttribute("class") ?? string.Empty);
        Assert.Equal("true", cut.Find(".dk-key--actions").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void Escape_AndTheBackground_AndTheKey_CloseTheColumn()
    {
        Register(true, new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();

        cut.Find(".dk-key--actions").Click();
        cut.Find("nav").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".dka"));

        cut.Find(".dk-key--actions").Click();
        cut.Find(".dka-scrim").Click();
        Assert.Empty(cut.FindAll(".dka"));

        cut.Find(".dk-key--actions").Click();
        cut.Find(".dk-key--actions").Click();
        Assert.Empty(cut.FindAll(".dka"));
    }

    [Fact]
    public void ATappedAction_RunsItsCallback_AndClosesTheColumn()
    {
        var ran = false;
        Register(false, new DockPageAction("Записати платіж", "plus", Create: true, OnClick: EventCallback.Factory.Create(this, () => ran = true)));
        var cut = Render<FlowDock>();

        cut.Find(".dk-key--actions").Click();
        cut.Find(".dka-key").Click();

        Assert.True(ran);
        Assert.Empty(cut.FindAll(".dka"));
    }

    [Fact]
    public void AScreenThatWithdrawsItsActions_TakesTheKeyAway()
    {
        var state = Register(true, new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        Assert.Single(cut.FindAll(".dk-key--actions"));

        state.Clear(this);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".dk-key--actions")));
    }

    [Fact]
    public void AnotherScreensRegistration_IsNotClearedByTheOldScreensDispose()
    {
        var state = Services.GetRequiredService<ShellActionsState>();
        var old = new object();
        var next = new object();
        state.Set(old, "a", new DockPageActions([new DockPageAction("A", "plus")]));
        state.Set(next, "b", new DockPageActions([new DockPageAction("B", "plus")]));

        state.Clear(old);

        Assert.Equal("B", state.Current!.Actions.Single().Label);
    }
}
