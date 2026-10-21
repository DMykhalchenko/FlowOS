using Bunit;
using Bunit.TestDoubles;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// Owner ruling 2026-10-21: a PICKER sheet (a choice from a list, a time — D47) is modal and carries its own «Скасувати · Готово»; the page's dock is not shown while it
// is up (boards SelectPhone / SelectPhoneMulti, PickerRules). An ACTION sheet keeps the dock and takes its keys over (ShellDockState.EnterOver) — a different thing.
public sealed class PickerSheetHidesTheDockTests : FlowOSTestContext
{
    private static readonly IReadOnlyList<PickerOption<string>> Options = [new("a", "Alpha"), new("b", "Beta")];

    private SheetHostState Sheets => Services.GetRequiredService<SheetHostState>();

    private IRenderedComponent<OptionPicker<string>> PhonePicker()
    {
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isDesktop").SetResult(false);
        Sheets.Attach();   // the shell's FlowSheetHost is what draws a sheet and what the dock asks
        return Render<OptionPicker<string>>(p => p
            .Add(x => x.Options, Options)
            .Add(x => x.Multiple, true)
            .Add(x => x.Values, []));
    }

    [Fact]
    public async Task WhileAPickerSheetIsOpen_TheDockIsNotInTheDom_AndItIsBackWhenTheSheetCloses()
    {
        var dock = Render<FlowDock>();
        Assert.NotEmpty(dock.FindAll(".dock-wrap"));            // the positive half: the dock is there to begin with
        var picker = PhonePicker();

        picker.Find(".op-sheet-trigger").Click();

        Assert.True(Sheets.DockHidden);
        Assert.Empty(dock.FindAll(".dock-wrap"));
        Assert.Empty(dock.FindAll(".dock-fade"));

        var entry = Assert.Single(Sheets.Entries);
        await picker.InvokeAsync(() => entry.OnClose());   // «Скасувати», a swipe and the scrim all end here

        Assert.False(Sheets.DockHidden);
        Assert.NotEmpty(dock.FindAll(".dock-wrap"));
    }

    [Fact]
    public void AnActionSheet_KeepsTheDock()
    {
        var dock = Render<FlowDock>();
        Sheets.Attach();
        Sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "Request", null, null, () => Task.CompletedTask, null));

        Assert.False(Sheets.DockHidden);
        Assert.NotEmpty(dock.FindAll(".dock-wrap"));
    }
}
