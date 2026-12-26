// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// D52-K22 (boards DockPrimary*): with Release.Shell.DockPrimaryAction on, the phone's filter is a row of chips under the title and the dock's column offers no «Фільтр».
public sealed class FlowFilterChipRowTests : FlowOSTestContext
{
    private readonly List<FilterChange> _changes = [];
    private int _resets;

    public FlowFilterChipRowTests() =>
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.ShellDockPrimaryAction));

    private static FilterCategory Search(params string[] selected) => new("q", "Пошук", "search", FilterCategoryKind.Search, [], selected);

    private static FilterCategory Period(params string[] selected) => new("period", "Період", "clock", FilterCategoryKind.Single,
        [new("today", "Сьогодні"), new("week", "Тиждень"), new("all", "Усе")], selected, DefaultKey: "all");

    private static FilterCategory Role(params string[] selected) => new("role", "Роль", "clients", FilterCategoryKind.Single,
        [new("teach", "Я веду"), new("go", "Я ходжу")], selected);

    private static FilterCategory Discipline(params string[] selected) => new("discipline", "Дисципліна", "discipline-tag", FilterCategoryKind.Multi,
        [new("yin", "Інь-йога"), new("hatha", "Хатха")], selected);

    private IRenderedComponent<FlowFilter> RenderRow(params FilterCategory[] categories) => Render<FlowFilter>(p => p
        .Add(x => x.Categories, categories)
        .Add(x => x.OnChange, EventCallback.Factory.Create<FilterChange>(this, c => _changes.Add(c)))
        .Add(x => x.OnReset, EventCallback.Factory.Create(this, () => _resets++)));

    private static string[] Chips(IRenderedComponent<FlowFilter> cut) => [.. cut.FindAll(".ff-chipline .ff-chip-key").Select(b => b.TextContent.Trim())];

    [Fact]
    public void TheRow_ShowsTwoFacets_AndKeepsTheRestBehindMore()
    {
        var cut = RenderRow(Search(), Period(), Role(), Discipline());

        Assert.Equal(["Період", "Роль", "More"], Chips(cut));
        Assert.Single(cut.FindAll(".ff-chip-find"));
        Assert.Empty(cut.FindAll(".ff-chip-reset"));
    }

    [Fact]
    public void TwoFacets_AllStandInTheRow()
    {
        var cut = RenderRow(Search(), Period(), Role());

        Assert.Equal(["Період", "Роль"], Chips(cut));
    }

    [Fact]
    public void ANarrowedRow_NamesTheValues_CountsWhatIsInsideMore_AndOffersReset()
    {
        var cut = RenderRow(Search(), Period("week"), Role(), Discipline("yin"));

        Assert.Equal(["Тиждень", "Роль", "More · 1"], Chips(cut));
        Assert.Equal("Період · Тиждень", cut.FindAll(".ff-chipline .ff-chip-key")[0].GetAttribute("aria-label"));
        cut.Find(".ff-chip-reset").Click();
        Assert.Equal(1, _resets);
    }

    [Fact]
    public void AChip_OpensTheSheetOfItsValues_AndASingleChoiceClosesIt()
    {
        var cut = RenderRow(Search(), Period(), Role());

        cut.FindAll(".ff-chipline .ff-chip-key")[1].Click();
        cut.FindAll(".ff-chips .ff-chip").First(c => c.TextContent.Trim() == "Я веду").Click();

        Assert.Equal(["teach"], Assert.Single(_changes).Values);
        Assert.Empty(cut.FindAll(".ff-chips"));
    }

    [Fact]
    public void More_ListsTheOtherFacets_AndARowOpensItsValues()
    {
        var cut = RenderRow(Search(), Period(), Role(), Discipline());

        cut.Find(".ff-chip-more").Click();
        cut.Find(".ff-more-row").Click();

        Assert.Equal(["Інь-йога", "Хатха"], cut.FindAll(".ff-chips .ff-chip").Select(c => c.TextContent.Trim()));
    }

    [Fact]
    public void WithTheFlagOn_TheDockKeyRunsThePrimaryAction_AndTheSearchChipOpensItsField()
    {
        var state = Services.GetRequiredService<ShellActionsState>();
        var filter = new DockFilter([Search(), Period("week")], EventCallback.Factory.Create<FilterChange>(this, c => _changes.Add(c)));
        var ran = 0;
        state.Set(this, "s", new DockPageActions([new DockPageAction("Записати платіж", "plus", Create: true, OnClick: EventCallback.Factory.Create(this, () => ran++))], filter));
        var dock = Render<FlowDock>();
        var row = RenderRow(Search(), Period("week"));

        dock.Find(".dk-key--actions").Click();
        Assert.Equal(1, ran);
        Assert.Empty(dock.FindAll(".dka"));
        Assert.Empty(dock.FindAll(".dk-dot"));

        row.Find(".ff-chip-find").Click();
        Assert.Single(dock.FindAll(".dka--typing .dka-field"));
    }

    [Fact]
    public void AScreenWithOnlyAFilter_LeavesTheSlotEmpty_AndStillOpensTheSearch()
    {
        var state = Services.GetRequiredService<ShellActionsState>();
        state.Set(this, "s", new DockPageActions([], new DockFilter([Search()], EventCallback.Factory.Create<FilterChange>(this, c => _changes.Add(c)))));
        var dock = Render<FlowDock>();

        Assert.Single(dock.FindAll(".dk-wrap--idle"));
        dock.InvokeAsync(state.OpenSearch);
        Assert.Single(dock.FindAll(".dka--typing .dka-field"));
        dock.Find(".dka-scrim").Click();
        Assert.Empty(dock.FindAll(".dka"));
    }

    [Fact]
    public void APeriodSheet_DrawsItsValuesAsChips_NotAsASegment()
    {
        var cut = RenderRow(Search(), Period(), Role());

        cut.FindAll(".ff-chipline .ff-chip-key")[0].Click();

        Assert.Equal(["Сьогодні", "Тиждень", "Усе"], cut.FindAll(".ff-chips .ff-chip").Select(c => c.TextContent.Trim()));
        Assert.Empty(cut.FindAll(".ff-seg"));
    }

    [Fact]
    public void AFilterSheet_KeepsTheDockAboveIt_AnyOtherBareSheetHidesIt()
    {
        var sheets = Services.GetRequiredService<SheetHostState>();
        var dock = Render<FlowDock>();

        sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "Період", null, null, () => Task.CompletedTask, null, KeepsDock: true));
        dock.Render();
        Assert.Empty(dock.FindAll(".dk-wrap.dock--under-sheet, nav.dock--under-sheet"));

        sheets.Upsert(new SheetEntry(Guid.NewGuid(), _ => { }, "x", null, null, () => Task.CompletedTask, null));
        dock.Render();
        Assert.Single(dock.FindAll("nav.dock--under-sheet"));
    }
}
