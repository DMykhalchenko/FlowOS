using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D52-K5 (boards DockActions, DockActionsOpen, DockActions360): the fourth dock key «Дії» exists only for a screen that registered page actions; tapping it raises the column, which closes on its ✕, the background and Escape.
public sealed class FlowDockActionsKeyTests : FlowOSTestContext
{
    private List<FilterChange> _changes = [];
    private int _resets;

    private static FilterCategory Period(params string[] selected) => new("period", "Період", "calendar", FilterCategoryKind.Single,
        [new FilterOption("week", "Тиждень"), new FilterOption("month", "Місяць"), new FilterOption("all", "Усе")], selected, DefaultKey: "week");

    private static FilterCategory Status(params string[] selected) => new("state", "Стан", "check", FilterCategoryKind.Single,
        [new FilterOption("a", "A"), new FilterOption("b", "B"), new FilterOption("c", "C"), new FilterOption("d", "D")], selected);

    private static FilterCategory Search(params string[] selected) => new("q", "Пошук", "search", FilterCategoryKind.Search, [], selected);

    private ShellActionsState Register(bool filter = true, params DockPageAction[] actions) => RegisterFilter(filter ? [Period()] : null, actions);

    private ShellActionsState RegisterFilter(IReadOnlyList<FilterCategory>? categories, params DockPageAction[] actions)
    {
        var state = Services.GetRequiredService<ShellActionsState>();
        var filter = categories is null ? null : new DockFilter(categories, EventCallback.Factory.Create<FilterChange>(this, c => _changes.Add(c)), EventCallback.Factory.Create(this, () => _resets++));
        state.Set(this, Guid.NewGuid().ToString(), new DockPageActions(actions, filter));
        return state;
    }

    [Fact]
    public void WithoutRegisteredActions_TheDockIsARowOfThree_TheFourthSlotTakesNoCell()
    {
        var cut = Render<FlowDock>();

        Assert.Equal(4, cut.FindAll(".dk-key").Count);
        Assert.Single(cut.FindAll(".dk-wrap--idle"));
        Assert.True(cut.Find(".dk-key--actions").HasAttribute("disabled"));
        Assert.DoesNotContain("dock--four", cut.Find(".dock").GetAttribute("class") ?? string.Empty);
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

    // #13874 — the app has no launcher sheet, so its dock has no key for it.
    [Fact]
    public void WithoutMenu_TheDockHasTheTwoScreensAndTheActions()
    {
        Register(true, new DockPageAction("Записати платіж", "plus", Create: true));

        var cut = Render<FlowDock>(p => p.Add(d => d.WithMenu, false));

        Assert.Equal(["/me/feed", "/calendar"], cut.FindAll("a.dk-key").Select(k => k.GetAttribute("href")));
        Assert.Empty(cut.FindAll(".dk-key--menu"));
        Assert.Single(cut.FindAll(".dk-key--actions"));
    }

    // #13874 — the system «back» of the app closes the column one step at a time, and the host hears when there is nothing left to close.
    [Fact]
    public async Task StepBack_LeavesTheFilter_ThenTheColumn_AndTheHostHearsIt()
    {
        Register(true, new DockPageAction("Записати платіж", "plus", Create: true));
        List<bool> told = [];
        var cut = Render<FlowDock>(p => p.Add(d => d.OnColumn, open => told.Add(open)));

        await cut.InvokeAsync(cut.Instance.StepBack);
        Assert.Empty(told);

        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-plaque").Last().Click();
        Assert.Equal([true], told);

        await cut.InvokeAsync(cut.Instance.StepBack);
        Assert.Contains(cut.FindAll(".dka-plaque"), p => p.TextContent == "Записати платіж");
        Assert.Equal([true], told);

        await cut.InvokeAsync(cut.Instance.StepBack);
        Assert.Empty(cut.FindAll(".dka-plaque"));
        Assert.Equal([true, false], told);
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
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".dk-wrap--idle")));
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

    [Fact]
    public void Filter_ReplacesTheColumnWithFacets_TheKeyBecomesBack_AndBackReturns()
    {
        RegisterFilter([Search(), Period(), Status()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();

        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        Assert.Equal(["Пошук", "Період · Тиждень", "Стан"], cut.FindAll(".dka-plaque").Select(p => p.TextContent).ToList());
        Assert.Contains("Back", cut.Find(".dk-key--actions").TextContent);
        Assert.Empty(cut.FindAll(".dka-plaque--rose"));

        cut.Find(".dk-key--actions").Click();
        Assert.Equal(["Записати платіж", "Filter"], cut.FindAll(".dka-plaque").Select(p => p.TextContent).ToList());
    }

    [Fact]
    public void AFacet_Expands_ItsOptionsInARow_AnOptionApplies_AndFoldsBack()
    {
        RegisterFilter([Period()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        cut.Find("[data-facet=period] .dka-key").Click();
        Assert.Equal(["Тиждень", "Місяць", "Усе"], cut.FindAll(".dka-opts .dka-plaque").Select(p => p.TextContent).ToList());
        Assert.Contains("dka-plaque--on", cut.FindAll(".dka-opts .dka-plaque")[0].GetAttribute("class") ?? string.Empty);
        Assert.Empty(cut.FindAll(".dka-opts--col"));

        cut.FindAll(".dka-opts .dka-plaque")[1].Click();

        Assert.Equal("period", _changes.Single().CategoryId);
        Assert.Equal(["month"], _changes.Single().Values);
        Assert.Empty(cut.FindAll(".dka-opts"));
    }

    [Fact]
    public void AFacetWithMoreThanThreeOptions_IsAColumnOfPlaques()
    {
        RegisterFilter([Status()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        cut.Find("[data-facet=state] .dka-key").Click();

        Assert.Single(cut.FindAll(".dka-opts--col"));
        Assert.Equal(4, cut.FindAll(".dka-opts .dka-plaque").Count);
    }

    [Fact]
    public void Search_BecomesAField_AndTypingAppliesLive()
    {
        RegisterFilter([Search()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        cut.Find("[data-facet=q] .dka-key").Click();
        cut.Find(".dka-field").Input("Ірина");

        Assert.Equal(["Ірина"], _changes.Single().Values);
    }

    // D52-K5c (board DockActionsSearchKeyboard): the open search field is the typing state — the dock and the paper fade are hidden, the column is one search row.
    [Fact]
    public void Search_OpenField_IsTheTypingState_AndTheKeyClosesIt()
    {
        RegisterFilter([Period("month"), Search()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();
        Assert.Empty(cut.FindAll(".dka--typing"));
        Assert.Empty(cut.FindAll(".dock--typing"));

        cut.Find("[data-facet=q] .dka-key").Click();

        Assert.Single(cut.FindAll(".dka--typing"));
        Assert.Single(cut.FindAll("nav.dock--typing"));
        Assert.Single(cut.FindAll(".dock-fade.is-hidden"));
        Assert.Single(cut.FindAll(".dka-row--search .dka-field"));

        cut.Find("[data-facet=q] .dka-key").Click();

        Assert.Empty(cut.FindAll(".dka--typing"));
        Assert.Empty(cut.FindAll(".dock--typing"));
    }

    [Fact]
    public void AnOpenOptionFacet_IsNotTheTypingState()
    {
        RegisterFilter([Status()], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        cut.Find("[data-facet=state] .dka-key").Click();

        Assert.Empty(cut.FindAll(".dka--typing"));
        Assert.Empty(cut.FindAll(".dock--typing"));
    }

    [Fact]
    public void Reset_IsDrawnOnlyWhileSomethingIsNarrowed_AndCallsTheScreen()
    {
        RegisterFilter([Period("month")], new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();
        cut.Find(".dk-key--actions").Click();
        cut.FindAll(".dka-row").Last().QuerySelector(".dka-key")!.Click();

        Assert.Single(cut.FindAll(".dka-plaque--rose"));
        cut.Find(".dka-key--rose").Click();

        Assert.Equal(1, _resets);
    }

    [Fact]
    public void WithoutAFilter_TheColumnHasNoFilterRow()
    {
        Register(false, new DockPageAction("Записати платіж", "plus", Create: true));
        var cut = Render<FlowDock>();

        cut.Find(".dk-key--actions").Click();

        Assert.Equal(["Записати платіж"], cut.FindAll(".dka-plaque").Select(p => p.TextContent).ToList());
    }

    // K5a (8): the dot on the key while at least one facet is off its default, none otherwise.
    [Fact]
    public void TheKey_CarriesTheFilterOnDot_OnlyWhileAFacetIsNarrowed()
    {
        RegisterFilter([Period()], new DockPageAction("Записати платіж", "plus", Create: true));
        Assert.Empty(Render<FlowDock>().FindAll(".dk-dot"));

        Services.GetRequiredService<ShellActionsState>().Clear(this);
        RegisterFilter([Period("month")], new DockPageAction("Записати платіж", "plus", Create: true));
        Assert.Single(Render<FlowDock>().FindAll(".dk-key--actions .dk-dot"));
    }

    // Layer 8: the dot is drawn only, so the key names it — «Дії, фільтр увімкнено» / «Фільтр, увімкнено» — and without the dot it has no aria-label (the visible text is the name).
    [Fact]
    public void TheActionsKey_NamesTheFilterOnState_OnlyWhileTheDotIsDrawn()
    {
        RegisterFilter([Period()], new DockPageAction("Записати платіж", "plus", Create: true));
        Assert.Null(Render<FlowDock>().Find(".dk-key--actions").GetAttribute("aria-label"));

        Services.GetRequiredService<ShellActionsState>().Clear(this);
        RegisterFilter([Period("month")], new DockPageAction("Записати платіж", "plus", Create: true));
        var key = Render<FlowDock>().Find(".dk-key--actions");
        Assert.Equal("Actions, filter on", key.GetAttribute("aria-label"));
        Assert.Contains("Actions", key.TextContent);
    }

    [Fact]
    public void TheFilterOnlyKey_NamesTheOnState_OnlyWhileTheDotIsDrawn()
    {
        RegisterFilter([Search(), Period()]);
        Assert.Null(Render<FlowDock>().Find(".dk-key--actions").GetAttribute("aria-label"));

        Services.GetRequiredService<ShellActionsState>().Clear(this);
        RegisterFilter([Search(), Period("month")]);
        Assert.Equal("Filter, on", Render<FlowDock>().Find(".dk-key--actions").GetAttribute("aria-label"));
    }

    // K5a (2): a screen with a filter and no actions — the fourth key is «Фільтр», a tap opens the facets at once and the key shows ✕ (it closes), not «Назад».
    [Fact]
    public void AFilterOnlyScreen_GetsAFilterKey_ThatOpensTheFacetsAtOnce_AndCloses()
    {
        RegisterFilter([Search(), Period()]);
        var cut = Render<FlowDock>();

        Assert.Contains("Filter", cut.Find(".dk-key--actions").TextContent);
        cut.Find(".dk-key--actions").Click();

        Assert.Equal(["Пошук", "Період · Тиждень"], cut.FindAll(".dka-plaque").Select(p => p.TextContent).ToList());
        Assert.DoesNotContain("Back", cut.Find(".dk-key--actions").TextContent);

        cut.Find(".dk-key--actions").Click();
        Assert.Empty(cut.FindAll(".dka"));
    }
}
