using Bunit;
using Bunit.TestDoubles;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace FlowOS.Tests.Component;

// #8179 / D47-L2 — the multiple choice of OptionPicker (the part of #7658 that was closed and never built). Opt-in, so no call site
// changes: Multiple + Values/ValuesChanged. On a desktop the popover keeps open and every pick applies at once; on a phone the sheet
// holds a DRAFT that «Готово» applies and «Скасувати» drops.
public sealed class OptionPickerMultipleTests : FlowOSTestContext
{
    // Three options on purpose: Auto would draw chips (Inline) for them — Multiple must still be the popover / sheet.
    private static readonly IReadOnlyList<PickerOption<string>> Options =
        [new("maria", "Maria Bondar"), new("kateryna", "Kateryna Lysenko"), new("olena", "Olena Koval")];

    private List<string> _values = [];
    private readonly List<IReadOnlyList<string>> _emitted = [];

    private void Module(bool desktop)
    {
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isDesktop").SetResult(desktop);
    }

    private IRenderedComponent<OptionPicker<string>> RenderPicker(bool desktop = true, int? max = null, string[]? initial = null)
    {
        Module(desktop);
        _values = [.. initial ?? []];
        IRenderedComponent<OptionPicker<string>>? cut = null;
        cut = Render<OptionPicker<string>>(p =>
        {
            p.Add(x => x.Options, Options);
            p.Add(x => x.Label, "Free for");
            p.Add(x => x.Placeholder, "by arrangement");
            p.Add(x => x.Multiple, true);
            p.Add(x => x.Values, _values);
            if (max is { } m) p.Add(x => x.MaxValues, m);
            p.Add(x => x.ValuesChanged, EventCallback.Factory.Create<IReadOnlyList<string>>(this, v =>
            {
                _emitted.Add(v);
                _values = [.. v];
                cut!.Render(q => q.Add(x => x.Values, _values));
            }));
        });
        return cut;
    }

    private static void Open(IRenderedComponent<OptionPicker<string>> cut) => cut.Find(".op-sheet-trigger").Click();

    private static string[] Chips(IRenderedComponent<OptionPicker<string>> cut) =>
        [.. cut.FindAll(".op-picked-label").Select(e => e.TextContent.Trim())];

    [Fact]
    public void Multiple_EvenForThreeOptions_IsAPopoverNotChips()
    {
        var cut = RenderPicker();

        Open(cut);

        Assert.Empty(cut.FindAll(".opt-chip"));
        Assert.NotEmpty(cut.FindAll(".op-pop"));
        Assert.Equal("true", cut.Find(".op-pop-list").GetAttribute("aria-multiselectable"));
    }

    [Fact]
    public void ARowToggles_TheListStaysOpen_AndEveryPickIsApplied()
    {
        var cut = RenderPicker();
        Open(cut);

        cut.FindAll(".op-pop-opt")[2].Click();
        cut.FindAll(".op-pop-opt")[0].Click();

        Assert.NotEmpty(cut.FindAll(".op-pop"));
        Assert.Equal(["olena", "maria"], _emitted.Last());
        Assert.Equal(["Olena Koval", "Maria Bondar"], Chips(cut));   // in the order they were picked
        Assert.Equal("true", cut.FindAll(".op-pop-opt")[0].GetAttribute("aria-selected"));
        Assert.Single(cut.FindAll(".op-pop-opt")[0].QuerySelectorAll(".op-check--on"));
        Assert.Empty(cut.FindAll(".op-pop-opt")[0].QuerySelectorAll(":scope > svg"));   // the tick is the box on the left, no ✓ on the right
    }

    [Fact]
    public void APickedRow_TogglesOff()
    {
        var cut = RenderPicker(initial: new[] { "maria" });
        Open(cut);

        cut.FindAll(".op-pop-opt")[0].Click();

        Assert.Empty(_emitted.Last());
        Assert.Empty(Chips(cut));
    }

    [Fact]
    public void TheChipsCarryAnX_ThatRemovesJustThatOne()
    {
        var cut = RenderPicker(initial: new[] { "maria", "olena" });

        Assert.Equal(["Maria Bondar", "Olena Koval"], Chips(cut));
        Assert.Equal("Remove: Maria Bondar", cut.FindAll(".op-picked-x")[0].GetAttribute("aria-label"));

        cut.FindAll(".op-picked-x")[0].Click();

        Assert.Equal(["olena"], _emitted.Last());
    }

    [Fact]
    public void Clear_IsOne_AtTheFootOfTheList_AppearsOnceSomethingIsPicked_AndEmptiesTheList()
    {
        var cut = RenderPicker();
        Open(cut);
        Assert.Empty(cut.FindAll(".op-clear"));

        cut.FindAll(".op-pop-opt")[1].Click();
        Assert.Single(cut.FindAll(".op-clear"));
        Assert.Empty(cut.FindAll(".op-anchor > .op-clear"));   // not a second one beside the chips (SelectDesk draws one)
        Assert.Contains("1 selected", cut.Find(".op-pop-foot").TextContent);

        cut.Find(".op-pop-foot .op-clear").Click();

        Assert.Empty(_emitted.Last());
        Assert.Empty(cut.FindAll(".op-clear"));
    }

    [Fact]
    public void Enter_TogglesTheRowUnderTheCursor_AndKeepsTheListOpen()
    {
        var cut = RenderPicker();
        Open(cut);

        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(["kateryna"], _emitted.Last());
        Assert.NotEmpty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public void Backspace_OnAnEmptySearch_RemovesTheLastChip_ButNotWhileTyping()
    {
        var cut = RenderPicker(initial: new[] { "maria", "olena" });
        Open(cut);

        cut.Find(".op-pop-search").Input("ol");
        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = "Backspace" });
        Assert.Empty(_emitted);

        cut.Find(".op-pop-search").Input(string.Empty);
        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = "Backspace" });

        Assert.Equal(["maria"], _emitted.Last());
    }

    [Fact]
    public void MaxValues_StopsTheNextPick_ButAPickedRowStillToggles()
    {
        var cut = RenderPicker(max: 1, initial: new[] { "maria" });
        Open(cut);

        cut.FindAll(".op-pop-opt")[1].Click();
        Assert.Equal(["maria"], _emitted.Last());

        cut.FindAll(".op-pop-opt")[0].Click();
        Assert.Empty(_emitted.Last());
    }

    [Fact]
    public void OnAPhone_PicksAreADraft_DoneAppliesIt()
    {
        var cut = RenderPicker(desktop: false, initial: new[] { "maria" });
        Open(cut);

        cut.FindAll(".op-sheet-opt button")[2].Click();
        Assert.Empty(_emitted);
        Assert.Contains("op-sheet-opt--sel", cut.FindAll(".op-sheet-opt")[2].GetAttribute("class"));
        Assert.Contains("op-sheet-opt--multi", cut.FindAll(".op-sheet-opt")[2].GetAttribute("class"));   // the single-choice green name is not the multiple choice's selection

        cut.Find(".op-sheet-done").Click();

        Assert.Equal(["maria", "olena"], _emitted.Last());
        Assert.Empty(cut.FindAll(".op-sheet-list"));
    }

    [Fact]
    public void OnAPhone_TheSheetHasATitle_ACountAndOneClear_AndClearIsPartOfTheDraft()
    {
        var cut = RenderPicker(desktop: false, initial: new[] { "maria", "olena" });
        Open(cut);

        Assert.Equal("Free for", cut.Find(".op-sheet-title").TextContent.Trim());
        Assert.Contains("2 selected", cut.Find(".op-sheet-foot").TextContent);

        cut.Find(".op-sheet-foot .op-clear").Click();
        Assert.Empty(_emitted);                                  // a draft: nothing applied before «Готово»
        Assert.Contains("0 selected", cut.Find(".op-sheet-foot").TextContent);

        cut.Find(".op-sheet-done").Click();
        Assert.Empty(_emitted.Last());
    }

    [Fact]
    public void ADetail_IsShownUnderTheName_OnThePhone()
    {
        Module(desktop: false);
        var cut = Render<OptionPicker<string>>(p => p
            .Add(x => x.Options, new List<PickerOption<string>> { new("a", "Valeria T.", Detail: "teacher"), new("b", "Ostap H.") })
            .Add(x => x.Multiple, true)
            .Add(x => x.Values, []));
        Open(cut);

        Assert.Equal("teacher", Assert.Single(cut.FindAll(".op-sheet-opt .op-detail")).TextContent.Trim());
    }

    [Fact]
    public void OnAPhone_CancelLeavesTheValueAsItWas()
    {
        var cut = RenderPicker(desktop: false, initial: new[] { "maria" });
        Open(cut);
        cut.FindAll(".op-sheet-opt button")[1].Click();

        cut.Find(".op-sheet-bar .flow-btn-link").Click();

        Assert.Empty(_emitted);
        Assert.Empty(cut.FindAll(".op-sheet-list"));
        Assert.Equal(["Maria Bondar"], Chips(cut));
    }

    [Fact]
    public void ASingleChoicePicker_IsUntouched_NoChipsNoClear()
    {
        Module(desktop: true);
        var cut = Render<OptionPicker<string>>(p =>
        {
            p.Add(x => x.Options, Options);
            p.Add(x => x.Value, "maria");
        });

        Assert.Empty(cut.FindAll(".op-picked"));
        Assert.Empty(cut.FindAll(".op-clear"));
        Assert.NotEmpty(cut.FindAll(".opt-chip"));
    }
}
