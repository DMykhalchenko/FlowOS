using Bunit;
using Bunit.TestDoubles;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace FlowOS.Tests.Component;

// #7658 / D47-L1..L3 — slice A: from 600px the Sheet mode opens a POPOVER under the field, a combobox whose
// focus stays in the search and whose keyboard cursor (aria-activedescendant) is not the selection. A phone, and a host
// that cannot answer «desktop», keep the sheet — the 32 call sites do not change.
public sealed class OptionPickerPopoverTests : FlowOSTestContext
{
    // 14 options: past InlineLimit (12), so Auto resolves to Sheet. «Dance» and «Darts» share an initial on purpose.
    private static readonly string[] Names =
        ["Aikido", "Boxing", "Calligraphy", "Dance", "Darts", "Etching", "Fencing", "Gardening", "Hiking", "Iaido",
         "Judo", "Kendo", "Luge", "Mime"];

    private static readonly IReadOnlyList<PickerOption<string>> Options = Names.Select(n => new PickerOption<string>(n.ToLowerInvariant(), n)).ToList();

    private BunitJSModuleInterop Module(bool desktop)
    {
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isDesktop").SetResult(desktop);
        return module;
    }

    private IRenderedComponent<OptionPicker<string>> RenderPicker(
        bool desktop = true, string? value = null, Action<string?>? onChanged = null, bool withAdd = false)
    {
        Module(desktop);
        return Render<OptionPicker<string>>(p =>
        {
            p.Add(x => x.Options, Options);
            p.Add(x => x.Label, "Дисципліна");
            p.Add(x => x.Value, value);
            p.Add(x => x.ValueChanged, EventCallback.Factory.Create<string?>(this, v => onChanged?.Invoke(v)));
            if (withAdd) p.Add(x => x.OnAddNew, EventCallback.Factory.Create(this, () => { }));
        });
    }

    private static void Open(IRenderedComponent<OptionPicker<string>> cut) => cut.Find(".op-sheet-trigger").Click();

    private static void Key(IRenderedComponent<OptionPicker<string>> cut, string key) =>
        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = key });

    private static string? Cursor(IRenderedComponent<OptionPicker<string>> cut)
    {
        var id = cut.Find(".op-pop-search").GetAttribute("aria-activedescendant");
        return id is null ? null : cut.Find($"[id='{id}']").TextContent.Trim();
    }

    [Fact]
    public void APhone_KeepsTheSheet_AndDrawsNoPopover()
    {
        var cut = RenderPicker(desktop: false);

        Open(cut);

        Assert.Empty(cut.FindAll(".op-pop"));
        Assert.Equal("dialog", cut.Find(".op-sheet-trigger").GetAttribute("aria-haspopup"));
    }

    [Fact]
    public void OnADesktop_TheTriggerOpensAPopover_WhoseSearchIsTheCombobox()
    {
        var cut = RenderPicker();

        Open(cut);

        var trigger = cut.Find(".op-sheet-trigger");
        var search = cut.Find(".op-pop-search");
        var list = cut.Find(".op-pop-list");
        Assert.Equal("listbox", trigger.GetAttribute("aria-haspopup"));
        Assert.Equal("true", trigger.GetAttribute("aria-expanded"));
        Assert.Equal(list.Id, trigger.GetAttribute("aria-controls"));
        Assert.Equal("combobox", search.GetAttribute("role"));
        Assert.Equal(list.Id, search.GetAttribute("aria-controls"));
        Assert.Equal("list", search.GetAttribute("aria-autocomplete"));
        Assert.Equal("listbox", list.GetAttribute("role"));
        Assert.Equal(Names.Length, cut.FindAll(".op-pop-opt").Count);
        Assert.All(cut.FindAll(".op-pop-opt"), o => Assert.Equal("option", o.GetAttribute("role")));
    }

    // A fixed box inside a sheet takes the sheet as its containing block; the top layer does not (measured live). The browser
    // does no light-dismiss of its own for «manual» — the outside press and Escape are the component's.
    [Fact]
    public void ThePanelIsAManualPopover_SoItIsShownInTheTopLayer()
    {
        var cut = RenderPicker();

        Open(cut);

        Assert.Equal("manual", cut.Find(".op-pop").GetAttribute("popover"));
    }

    [Fact]
    public void BeforeItIsPressed_TheTriggerPromisesAListbox_OnADesktop_AndADialog_OnAPhone()
    {
        var desktop = RenderPicker(desktop: true);
        desktop.WaitForAssertion(() => Assert.Equal("listbox", desktop.Find(".op-sheet-trigger").GetAttribute("aria-haspopup")));

        var phone = RenderPicker(desktop: false);
        Assert.Equal("dialog", phone.Find(".op-sheet-trigger").GetAttribute("aria-haspopup"));
    }

    // #11686 (the shape of #11585): opening renders twice, and the second pass reached «reveal» while the first still awaited «place» (which shows the panel), so the flag was
    // spent on a row of a panel that was not displayed and the list opened at the top. The pass must wait for «place» to finish, and then reveal.
    [Fact]
    public void TheCursorRowIsNotRevealed_UntilThePanelIsPlaced()
    {
        JSRuntimeInvocationHandler? place = null;
        var module = JSInterop.SetupModule($"./js/option-popover.js?v={FlowOS.Web.AssetVersion.Current}");
        module.Mode = JSRuntimeMode.Loose;
        module.Setup<bool>("isDesktop").SetResult(true);
        place = module.SetupVoid("place", _ => true);
        var cut = Render<OptionPicker<string>>(p =>
        {
            p.Add(x => x.Options, Options);
            p.Add(x => x.Label, "Дисципліна");
            p.Add(x => x.Value, "mime");
        });

        Open(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-pop-opt")));
        Key(cut, "ArrowUp");

        Assert.DoesNotContain(module.Invocations, i => i.Identifier == "reveal");

        place.SetVoidResult();

        cut.WaitForAssertion(() => Assert.Contains(module.Invocations, i => i.Identifier == "reveal"));
    }

    [Fact]
    public void TheCursorStartsOnTheSelectedRow_AndIsNotTheSelection()
    {
        var cut = RenderPicker(value: "dance");

        Open(cut);
        Key(cut, "ArrowDown");

        var selected = Assert.Single(cut.FindAll(".op-pop-opt--sel"));
        var cursor = Assert.Single(cut.FindAll(".op-pop-opt--cur"));
        Assert.Equal("Dance", selected.TextContent.Trim());
        Assert.Equal("true", selected.GetAttribute("aria-selected"));
        Assert.NotNull(selected.QuerySelector("svg"));
        Assert.Equal("Darts", cursor.TextContent.Trim());
        Assert.Equal("false", cursor.GetAttribute("aria-selected"));
        Assert.Equal(cursor.Id, cut.Find(".op-pop-search").GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public void TheArrowsHomeAndEnd_MoveTheCursor_AndStopAtTheEnds()
    {
        var cut = RenderPicker();
        Open(cut);
        Assert.Equal("Aikido", Cursor(cut));

        Key(cut, "ArrowUp");
        Assert.Equal("Aikido", Cursor(cut));
        Key(cut, "ArrowDown");
        Assert.Equal("Boxing", Cursor(cut));
        Key(cut, "End");
        Assert.Equal("Mime", Cursor(cut));
        Key(cut, "ArrowDown");
        Assert.Equal("Mime", Cursor(cut));
        Key(cut, "Home");
        Assert.Equal("Aikido", Cursor(cut));
    }

    [Fact]
    public void Enter_PicksTheRowUnderTheCursor_AndCloses()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);
        Key(cut, "ArrowDown");
        Key(cut, "ArrowDown");

        Key(cut, "Enter");

        Assert.Equal("calligraphy", picked);
        Assert.Empty(cut.FindAll(".op-pop"));
        Assert.Equal("false", cut.Find(".op-sheet-trigger").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void AClickOnARow_PicksIt_AndCloses()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);

        cut.FindAll(".op-pop-opt")[7].Click();

        Assert.Equal("gardening", picked);
        Assert.Empty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public void Typing_IsTheTypeAhead_TheListNarrows_AndTheCursorGoesToTheFirstMatch()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);

        cut.Find(".op-pop-search").Input("da");

        // Substring, case-insensitive — the search the sheet already had, not a prefix match.
        Assert.Equal(["Dance", "Darts"], cut.FindAll(".op-pop-opt").Select(o => o.TextContent.Trim()).ToList());
        Assert.Equal("Dance", Cursor(cut));
        Key(cut, "Enter");
        Assert.Equal("dance", picked);
    }

    [Fact]
    public void NothingFound_IsARealLine_TheCursorIsNowhere_AndEnterPicksNothing()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);

        cut.Find(".op-pop-search").Input("zzz");
        Key(cut, "Enter");

        Assert.Equal("Nothing found", cut.Find(".op-pop-empty").TextContent.Trim());
        Assert.Null(cut.Find(".op-pop-search").GetAttribute("aria-activedescendant"));
        Assert.Null(picked);
        Assert.NotEmpty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public void Escape_ClosesWithoutPicking()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);
        Key(cut, "ArrowDown");

        Key(cut, "Escape");

        Assert.Null(picked);
        Assert.Empty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public void Tab_Closes_WithoutPicking()
    {
        string? picked = null;
        var cut = RenderPicker(onChanged: v => picked = v);
        Open(cut);

        Key(cut, "Tab");

        Assert.Null(picked);
        Assert.Empty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public async Task APressOutside_Closes()
    {
        var cut = RenderPicker();
        Open(cut);

        await cut.InvokeAsync(() => cut.Instance.CloseFromOutside());

        Assert.Empty(cut.FindAll(".op-pop"));
    }

    [Fact]
    public void TheClosedTrigger_OpensOnArrowDown_AndOnAPrintableCharacterWhichSeedsTheSearch()
    {
        var cut = RenderPicker();

        cut.Find(".op-sheet-trigger").KeyDown(new KeyboardEventArgs { Key = "ArrowDown" });
        Assert.NotEmpty(cut.FindAll(".op-pop"));
        Key(cut, "Escape");

        cut.Find(".op-sheet-trigger").KeyDown(new KeyboardEventArgs { Key = "k" });
        Assert.Equal("k", cut.Find(".op-pop-search").GetAttribute("value"));
        Assert.Equal(["Aikido", "Hiking", "Kendo"], cut.FindAll(".op-pop-opt").Select(o => o.TextContent.Trim()).ToList());
        Assert.Equal("Aikido", Cursor(cut));
    }

    [Fact]
    public void TheAddRow_IsTheLastStop_AndEnterOnItRaisesOnAddNew()
    {
        var added = false;
        Module(desktop: true);
        var cut = Render<OptionPicker<string>>(p => p
            .Add(x => x.Options, Options)
            .Add(x => x.OnAddNew, EventCallback.Factory.Create(this, () => added = true)));
        Open(cut);

        Key(cut, "End");
        Assert.Contains("op-pop-opt--add", cut.Find($"[id='{cut.Find(".op-pop-search").GetAttribute("aria-activedescendant")}']").ClassList);
        Key(cut, "Enter");

        Assert.True(added);
        Assert.Empty(cut.FindAll(".op-pop"));
    }

    // FlowSheetPanel listens for Escape in .NET on its own element and Blazor lets an event bubble to it, so an Escape
    // that closed only the popover must not also close the sheet the picker sits in.
    [Fact]
    public void Escape_DoesNotReachTheHostSheet()
    {
        Module(desktop: true);
        var hostGotEscape = false;
        var cut = Render<EscapeHost>(p => p
            .Add(x => x.Options, Options)
            .Add(x => x.OnHostKey, () => hostGotEscape = true));
        cut.Find(".op-sheet-trigger").Click();

        cut.Find(".op-pop-search").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".op-pop"));
        Assert.False(hostGotEscape);
    }

    [Fact]
    public void OpeningTheDesktopPopover_GuardsTheKeys_PlacesIt_AndWatchesForAPressOutside()
    {
        var module = Module(desktop: true);
        var cut = Render<OptionPicker<string>>(p => p.Add(x => x.Options, Options));

        cut.Find(".op-sheet-trigger").Click();

        cut.WaitForAssertion(() =>
        {
            module.VerifyInvoke("place");
            module.VerifyInvoke("watchOutside");
        });
        Assert.Contains(module.Invocations, i => i.Identifier == "guardKeys" && i.Arguments[1] is string[] keys && keys.Contains("Enter") && keys.Contains("Escape"));
    }

    private sealed class EscapeHost : ComponentBase
    {
        [Parameter] public IReadOnlyList<PickerOption<string>> Options { get; set; } = [];
        [Parameter] public Action? OnHostKey { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            builder.OpenElement(0, "div");
            builder.AddAttribute(1, "onkeydown", EventCallback.Factory.Create<KeyboardEventArgs>(this, e =>
            {
                if (e.Key == "Escape") OnHostKey?.Invoke();
            }));
            builder.OpenComponent<OptionPicker<string>>(2);
            builder.AddAttribute(3, nameof(OptionPicker<string>.Options), Options);
            builder.CloseComponent();
            builder.CloseElement();
        }
    }
}
