// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #7320 (board TabletSplit, D52-L6) — the keys of an open detail are a bar at the foot of its panel. WHETHER the bar is drawn
// (768–1023 px) and whether the dock steps aside are CSS; what these tests pin is what the bar holds: the keys the detail
// handed to the dock, no second set, nothing for an editor's Close · Save triple, and nothing once the context is gone.
public sealed class FlowPanelActionsTests : FlowOSTestContext
{
    private static DockContext Keys(params DockKey[] keys) =>
        new(EventCallback.Empty, string.Empty, () => { }, string.Empty, Keys: keys);

    private static DockKey Key(string label, Action onClick, DockKeyKind kind = DockKeyKind.Default, bool enabled = true) =>
        new(label, "check", EventCallback.Factory.Create(new object(), onClick), kind, enabled);

    [Fact]
    public void TheBarHoldsTheKeysTheDetailHandedToTheDock_InTheirOrder_WithTheirTones()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(Keys(Key("Пауза", () => { }), Key("Змінити", () => { }), Key("Відмітити всіх", () => { }, DockKeyKind.Primary)));

        var cut = Render<FlowPanelActions>();

        var keys = cut.FindAll(".fpa .fpa-key");
        Assert.Equal(["Пауза", "Змінити", "Відмітити всіх"], keys.Select(k => k.TextContent.Trim()));
        Assert.Equal("Відмітити всіх", keys[2].GetAttribute("aria-label"));
        Assert.Contains("ar-key--main", keys[2].ClassName);
        Assert.DoesNotContain("ar-key--main", keys[0].ClassName);
        // D52-K1: round keys with a label, no separators between them; the main key has a label too (owner 04.11, #9494).
        Assert.Empty(cut.FindAll(".fpa-sep"));
        Assert.Equal(["Пауза", "Змінити", "Відмітити всіх"], cut.FindAll(".fpa .ar-label").Select(l => l.TextContent.Trim()));
        Assert.Equal("toolbar", cut.Find(".fpa .ar").GetAttribute("role"));
    }

    [Fact]
    public void AClick_RunsTheKeysOwnHandler_AndADisabledKeyRunsNothing()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var clicked = new List<string>();
        dock.Enter(Keys(Key("Змінити", () => clicked.Add("edit")), Key("Скасувати", () => clicked.Add("cancel"), DockKeyKind.Danger, enabled: false)));

        var cut = Render<FlowPanelActions>();
        cut.FindAll(".fpa-key")[0].Click();

        Assert.Equal(["edit"], clicked);
        Assert.True(cut.FindAll(".fpa-key")[1].HasAttribute("disabled"));
        Assert.Contains("ar-key--danger", cut.FindAll(".fpa-key")[1].ClassName);
    }

    // #9340 — the drill-in «Назад» (DockKey.Exit) is the dock's way back to a list a phone cannot show beside the detail; from 768 px the list is beside the panel
    // and no board draws it in the panel's bar. The bar holds the other keys, with no separator left behind for the one it does not draw.
    [Fact]
    public void TheDrillInExitKey_IsNotInTheBar_AndLeavesNoSeparatorBehind()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var exit = Key("Назад", () => { }) with { Role = DockRoles.Exit };
        dock.Enter(Keys(exit, Key("Усі прийшли", () => { }), Key("Готово", () => { }, DockKeyKind.Primary)));

        var cut = Render<FlowPanelActions>();

        Assert.Equal(["Усі прийшли", "Готово"], cut.FindAll(".fpa .fpa-key").Select(k => k.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".fpa-sep"));
        Assert.DoesNotContain("fpa--none", cut.Find(".fpa").ClassName);
    }

    // The control, and the reason the bar is not simply left out: a detail whose ONLY key is the exit keeps an empty bar in the page, marked hidden, because the bar's
    // presence is what keeps the contextual dock from drawing «Назад» at the bottom of the screen on a desktop (app.css).
    [Fact]
    public void ADetailWithOnlyTheExitKey_KeepsAnEmptyHiddenBar()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(Keys(Key("Назад", () => { }) with { Role = DockRoles.Exit }));

        var cut = Render<FlowPanelActions>();

        Assert.Empty(cut.FindAll(".fpa-key"));
        Assert.Contains("fpa--none", cut.Find(".fpa").ClassName);
    }

    // #13924 (boards DeskMyPlanLevels, DeskMyPlanHours) — «Готово» that only closes the sheet is the phone's key: in the panel the ✕ does it, so the other key stands alone.
    [Fact]
    public void TheDoneKeyOfASheet_IsNotInTheBar_AndABarOfItAloneIsHidden()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var done = Key("Готово", () => { }, DockKeyKind.Primary) with { Role = DockRoles.Done };
        dock.Enter(Keys(Key("Відкликати", () => { }), done));

        var cut = Render<FlowPanelActions>();

        Assert.Equal(["Відкликати"], cut.FindAll(".fpa .fpa-key").Select(k => k.TextContent.Trim()));
        Assert.Contains("ar--one", cut.Find(".fpa .ar").ClassName);

        cut.InvokeAsync(() => dock.Enter(Keys(done)));

        cut.WaitForAssertion(() => Assert.Contains("fpa--none", cut.Find(".fpa").ClassName));
    }

    // The exit factory itself carries the role, so no call site has to remember it (27 of them).
    [Fact]
    public void TheSharedExitFactory_CarriesTheExitRole()
    {
        var localizer = Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>();

        var key = DockKey.Exit(localizer, EventCallback.Empty);

        Assert.Equal(DockRoles.Exit, key.Role);
    }

    // The control: an editor's Close · Guide · Save triple is not a panel's action, and with no context there is nothing to draw.
    [Fact]
    public void NoBar_ForAnEditorsTriple_AndNoneOnceTheContextIsGone()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        var cut = Render<FlowPanelActions>();
        Assert.Empty(cut.FindAll(".fpa"));

        var token = dock.Enter(new DockContext(EventCallback.Empty, "Зберегти", () => { }, "Закрити"));
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fpa")));
        dock.Exit(token);

        token = dock.Enter(Keys(Key("Змінити", () => { })));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fpa-key")));
        dock.Exit(token);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fpa")));
    }

    [Fact]
    public void FlowMasterDetail_DrawsTheBarInsideItsDetailPane_SheetOrNot()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(Keys(Key("Змінити", () => { })));

        var sheet = Render<FlowMasterDetail>(p => p
            .Add(c => c.Sheet, true)
            .Add(c => c.DetailOpen, true)
            .Add(c => c.Master, (RenderFragment)(b => b.AddContent(0, "list")))
            .Add(c => c.Detail, (RenderFragment)(b => b.AddContent(0, "detail"))));
        Assert.Single(sheet.FindAll(".fmd-detail > .fpa"));

        var plain = Render<FlowMasterDetail>(p => p
            .Add(c => c.DetailOpen, true)
            .Add(c => c.Master, (RenderFragment)(b => b.AddContent(0, "list")))
            .Add(c => c.Detail, (RenderFragment)(b => b.AddContent(0, "detail"))));
        Assert.Single(plain.FindAll(".fmd-detail > .fpa"));
    }

    // #11012 (board DeskDetailGateClosed) — a surface whose action is not available says why in the foot, in the key's place: one passive line, never a control.
    [Fact]
    public void ANote_StandsInTheFoot_WhereTheKeyWouldBe_AndIsNotAControl()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(new DockContext(EventCallback.Empty, string.Empty, () => { }, string.Empty, Keys: [], Note: "Booking opens 28 August"));

        var cut = Render<FlowPanelActions>();

        var note = cut.Find(".fpa [data-testid=fpa-note]");
        Assert.Equal("Booking opens 28 August", note.TextContent.Trim());
        Assert.Empty(cut.FindAll(".fpa button, .fpa a"));
        Assert.DoesNotContain("fpa--none", cut.Find(".fpa").ClassName);
    }

    [Fact]
    public void ADetailWithNoKeyAndNoNote_KeepsItsFootHidden()
    {
        var dock = Services.GetRequiredService<ShellDockState>();
        dock.Enter(Keys(DockKey.Exit(Services.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>>(), EventCallback.Empty)));

        var cut = Render<FlowPanelActions>();

        Assert.Contains("fpa--none", cut.Find(".fpa").ClassName);
        Assert.Empty(cut.FindAll("[data-testid=fpa-note]"));
    }
}
