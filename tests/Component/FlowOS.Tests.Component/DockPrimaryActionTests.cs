// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D52-K22 (#13531, boards DockPrimary*): below 1024 the dock's fourth slot is the screen's primary action, the others stand in the title line.
public sealed class DockPrimaryActionTests : FlowOSTestContext
{
    private static DockPageAction Find(bool primary) => new("Знайти заняття", "compass", Href: "/discover", HeadLabel: "Знайти") { Primary = primary };

    private static DockPageAction Seek() => new("Шукаю зал", "search", Href: "/me/seek") { CompactIcon = "megaphone" };

    private static DockPageAction Create() => new("Створити заняття", "plus", Create: true, Href: "/calendar/new", HeadLabel: "Заняття");

    private void Flag(bool on) => Services.AddSingleton<IReleaseFlagGate>(on ? new OnlyReleaseFlagGate(ReleaseFlags.ShellDockPrimaryAction) : new OnlyReleaseFlagGate());

    private IRenderedComponent<FlowHeadActions> Head(params DockPageAction[] actions) =>
        Render<FlowHeadActions>(p => p.Add(c => c.Actions, actions).Add(c => c.Label, "Дії"));

    [Fact]
    public void TheFourthKey_CarriesThePrimaryActionsWord_AndNamesItself()
    {
        Flag(true);
        Services.GetRequiredService<ShellActionsState>().Set(this, "s", new DockPageActions([Find(false), Create()]));

        var key = Render<FlowDock>().Find(".dk-key--actions");

        Assert.Contains("Заняття", key.TextContent);
        Assert.Contains("Заняття", key.GetAttribute("aria-label"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dk-key--create", key.ClassName);
        Assert.False(key.HasAttribute("aria-haspopup"));
    }

    [Fact]
    public void AScreenWithoutAPrimaryAction_LeavesTheSlotEmpty()
    {
        Flag(true);
        Services.GetRequiredService<ShellActionsState>().Set(this, "s", new DockPageActions([Seek()]));

        Assert.Single(Render<FlowDock>().FindAll(".dk-wrap--idle"));
    }

    [Fact]
    public void TheTitleLine_HoldsTheOtherActions_AsTextKeys()
    {
        Flag(true);

        var head = Head(Create(), Find(false), Seek());

        Assert.Equal(["Знайти", "Шукаю зал"], head.FindAll(".fhc-text").Select(a => a.TextContent.Trim()));
        Assert.Empty(head.FindAll(".fhc-more"));
    }

    [Fact]
    public void ThreeOtherActions_GoBehindTheMoreKey()
    {
        Flag(true);
        var head = Head(Create(), Find(false), Seek(), new DockPageAction("Запросити викладача", "person_add", Href: "/invite"));

        Assert.Empty(head.FindAll(".fhc-text"));
        head.Find(".fhc-more").Click();

        Assert.Equal(["Знайти заняття", "Шукаю зал", "Запросити викладача"], head.FindAll(".fhc-plaque").Select(p => p.TextContent));
    }

    [Fact]
    public void AnUnavailableAction_StaysInItsPlace_Disabled()
    {
        Flag(true);

        var head = Head(new DockPageAction("Прочитати все", "check", OnClick: EventCallback.Factory.Create(this, () => { }), Disabled: true));

        Assert.True(head.Find("button.fhc-text").HasAttribute("disabled"));
    }

    [Fact]
    public void WithTheFlagOff_TheTitleLineIsAsBefore()
    {
        Flag(false);

        Assert.Empty(Head(Create(), Find(false)).FindAll(".fhc"));
    }
}
