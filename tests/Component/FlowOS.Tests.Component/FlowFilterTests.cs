// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// components/FlowFilter/spec.md (spec-first #8114, built by #8115): the FAB → fan → card state machine, the badge that counts
// CATEGORIES (D13-F5), and the card choices — Multi applies live and stays open, Single applies and returns to the fan.
public sealed class FlowFilterTests : FlowOSTestContext
{
    private static readonly FilterOption[] Disciplines = [new("vinyasa", "Віньяса"), new("yin", "Інь-йога"), new("hatha", "Хатха")];

    private static FilterCategory Search(params string[] selected) =>
        new("q", "Пошук", "search", FilterCategoryKind.Search, [], selected);

    private static FilterCategory Discipline(params string[] selected) =>
        new("discipline", "Дисципліна", "discipline-tag", FilterCategoryKind.Multi, Disciplines, selected);

    private static FilterCategory Hall(params string[] selected) =>
        new("hall", "Зал", "room", FilterCategoryKind.Single, [new("light", "Світлий"), new("dark", "Темний")], selected);

    private IRenderedComponent<FlowFilter> RenderFilter(IReadOnlyList<FilterCategory> categories, Action<FilterChange>? onChange = null) =>
        Render<FlowFilter>(p => p
            .Add(x => x.Categories, categories)
            .Add(x => x.OnChange, Microsoft.AspNetCore.Components.EventCallback.Factory.Create<FilterChange>(this, c => onChange?.Invoke(c))));

    // S2b (#8171): a single category with a default always names its value, as the boards' fan draws it («Період · Усе», «Вид · Відкриті»), and the default is no narrowing.
    private static FilterCategory Period(params string[] selected) =>
        new("period", "Період", "clock", FilterCategoryKind.Single,
            [new("today", "Сьогодні"), new("week", "Тиждень"), new("all", "Усе")], selected, DefaultKey: "all", Help: "Період запамʼятовується для цієї стрічки на цьому пристрої.");

    // FeedFanSearching (#8171, layer 2): a category that cannot be changed right now stays in the fan, muted, with its reason in the place of its value. It is no action
    // and no narrowing — even though a period was picked before the search, the badge does not count it.
    [Fact]
    public void AnUnavailableCategory_IsDisabledAndNamesItsReason_AndIsNoNarrowing()
    {
        var muted = Period("week") with { Unavailable = "пошук читає все" };
        var cut = RenderFilter([Search("ран"), muted]);

        Assert.Equal("1", cut.Find(".ff-badge").TextContent.Trim());
        cut.Find(".ff-fab").Click();

        var item = cut.FindAll(".ff-cat")[1];
        Assert.True(item.HasAttribute("disabled"));
        Assert.Equal("Період · пошук читає все", item.GetAttribute("aria-label"));
        Assert.Equal("Період · пошук читає все", cut.FindAll(".ff-fan-label")[1].TextContent.Replace("\u00A0", " ").Trim());
        Assert.Contains("ff-off", cut.FindAll(".ff-fan-label")[1].ClassList);
        Assert.False(cut.FindAll(".ff-cat")[0].HasAttribute("disabled"));
        Assert.DoesNotContain("ff-lit", item.ClassList);
    }

    [Fact]
    public void ASingleWithADefault_NamesItsDefaultAtRest_WithoutBeingANarrowing()
    {
        var cut = RenderFilter([Search(), Period()]);

        cut.Find(".ff-fab").Click();

        Assert.Equal("Період · Усе", cut.FindAll(".ff-fan-label")[1].TextContent.Replace("\u00A0", " ").Trim());
        Assert.Equal("Період · Усе", cut.FindAll(".ff-cat")[1].GetAttribute("aria-label"));
        Assert.Empty(cut.FindAll(".ff-lit"));
        Assert.Empty(cut.FindAll(".ff-badge"));
    }

    [Fact]
    public void ThePeriodCard_ShowsTheDefaultAsChosen_TheHintAndTheHelpLine()
    {
        var cut = RenderFilter([Search(), Period()]);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        // Board FeedCard: three short options are the underlined segment, the default chosen, and the hint on the right says «Усі» — not the default's name.
        var options = cut.FindAll(".ff-seg .seg-item");
        Assert.Equal(["Сьогодні", "Тиждень", "Усе"], options.Select(o => o.TextContent.Trim()));
        Assert.Equal(["false", "false", "true"], options.Select(o => o.GetAttribute("aria-checked")));
        Assert.Empty(cut.FindAll(".ff-option"));
        Assert.Equal("All", cut.Find(".ff-card-hint").TextContent.Trim());
        Assert.Equal("Період запамʼятовується для цієї стрічки на цьому пристрої.", cut.Find(".ff-card-help").TextContent.Trim());
    }

    [Fact]
    public void PickingTheDefault_SendsNothing_AndAnotherOptionSendsItsKey()
    {
        FilterChange? last = null;
        var cut = RenderFilter([Search(), Period("week")], c => last = c);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        Assert.Equal(["false", "true", "false"], cut.FindAll(".ff-seg .seg-item").Select(o => o.GetAttribute("aria-checked")));
        cut.FindAll(".ff-seg .seg-item")[2].Click();   // «Усе», the default → back to nothing

        Assert.NotNull(last);
        Assert.Equal("period", last!.CategoryId);
        Assert.Empty(last.Values);
    }

    [Fact]
    public void AtRest_NothingIsOpenAndThereIsNoBadge()
    {
        var cut = RenderFilter([Search(), Discipline()]);

        Assert.Empty(cut.FindAll(".ff-fan"));
        Assert.Empty(cut.FindAll(".ff-badge"));
        Assert.Equal("false", cut.Find(".ff-fab").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void TheFab_OpensTheFan_WithEveryCategory_AndAgainClosesIt()
    {
        var cut = RenderFilter([Search(), Discipline()]);

        cut.Find(".ff-fab").Click();
        Assert.Equal(2, cut.FindAll(".ff-cat").Count);
        Assert.Equal("true", cut.Find(".ff-fab").GetAttribute("aria-expanded"));

        cut.Find(".ff-fab").Click();
        Assert.Empty(cut.FindAll(".ff-fan"));
    }

    [Fact]
    public void TheBadge_CountsNarrowedCategories_NotTheirValues()
    {
        var cut = RenderFilter([Search("ран"), Discipline("vinyasa", "yin")]);

        Assert.Equal("2", cut.Find(".ff-badge").TextContent);
    }

    [Fact]
    public void ADefaultCategory_DoesNotCountInTheBadge()
    {
        var cut = RenderFilter([Search(), Discipline("yin")]);

        Assert.Equal("1", cut.Find(".ff-badge").TextContent);
    }

    [Fact]
    public void TheFan_NamesANarrowedCategorysValue_OnItsPlate()
    {
        var cut = RenderFilter([Search(), Discipline("yin")]);

        cut.Find(".ff-fab").Click();

        var plates = cut.FindAll(".ff-fan-label");
        Assert.DoesNotContain("·", plates[0].TextContent);
        Assert.Contains("Інь-йога", plates[1].TextContent);
    }

    [Fact]
    public void Multi_AppliesEveryPick_AndTheCardStaysOpen()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Discipline()], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option")[0].Click();

        var change = Assert.Single(changes);
        Assert.Equal("discipline", change.CategoryId);
        Assert.Equal(["vinyasa"], change.Values);
        Assert.NotEmpty(cut.FindAll(".ff-card"));
    }

    [Fact]
    public void Multi_PickingASelectedOption_RemovesIt()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Discipline("vinyasa", "yin")], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option")[0].Click();

        Assert.Equal(["yin"], Assert.Single(changes).Values);
    }

    // #9446 — «Джерело»: every option is on at rest and nothing is a narrowing; picking one turns it off, and «Усі» brings them all back.
    private static FilterCategory Source(params string[] selected) =>
        new("source", "Джерело", "clients", FilterCategoryKind.Multi,
            [new("mine", "Мої події"), new("teachers", "Обрані викладачі"), new("spaces", "Обрані простори")], selected, AllOnByDefault: true);

    [Fact]
    public void AnAllOnMulti_ShowsEveryOptionOnAtRest_WithoutBeingANarrowing_AndNoAllLink()
    {
        var cut = RenderFilter([Search(), Source()]);
        Assert.Empty(cut.FindAll(".ff-badge"));
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        Assert.All(cut.FindAll(".ff-option, .ff-chip"), o => Assert.Equal("true", o.GetAttribute("aria-checked")));
        Assert.Empty(cut.FindAll(".ff-pop-all"));
    }

    [Fact]
    public void AnAllOnMulti_PickingOne_TurnsItOffAndKeepsTheOthers()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Source()], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option, .ff-chip")[1].Click();

        Assert.Equal(["mine", "spaces"], Assert.Single(changes).Values);
    }

    [Fact]
    public void AnAllOnMulti_TurningTheLastOneBackOn_IsNoNarrowing_AndTurningTheLastOffFallsBackToAll()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Source("mine", "teachers")], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option, .ff-chip")[2].Click();
        Assert.Empty(Assert.Single(changes).Values);

        changes.Clear();
        var single = RenderFilter([Search(), Source("mine")], changes.Add);
        single.Find(".ff-fab").Click();
        single.FindAll(".ff-cat")[1].Click();
        single.FindAll(".ff-option, .ff-chip")[0].Click();
        Assert.Empty(Assert.Single(changes).Values);
    }

    [Fact]
    public void AnAllOnMulti_WhenNarrowed_DrawsTheAllLink_AndItClearsTheNarrowing()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Source("mine")], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.Find(".ff-pop-all").Click();

        var change = Assert.Single(changes);
        Assert.Equal("source", change.CategoryId);
        Assert.Empty(change.Values);
    }

    private static FilterCategory Status(params string[] selected) =>
        new("status", "Статус", "clock", FilterCategoryKind.Multi, [new("upcoming", "Майбутні"), new("past", "Завершені"), new("cancelled", "Скасовані")], selected, "upcoming");

    [Fact]
    public void MultiWithADefault_AddingAnOption_KeepsTheDefaultAlongside()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Status()], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option")[1].Click();

        Assert.Equal(["upcoming", "past"], Assert.Single(changes).Values);
    }

    [Fact]
    public void MultiWithADefault_ReturningToTheDefaultAlone_IsNoNarrowing()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Status("upcoming", "past")], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.FindAll(".ff-option")[1].Click();

        Assert.Empty(Assert.Single(changes).Values);
    }

    [Fact]
    public void Single_AppliesAndReturnsToTheFan()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Hall()], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.Find(".ff-cat").Click();

        cut.FindAll(".ff-option")[1].Click();

        Assert.Equal(["dark"], Assert.Single(changes).Values);
        Assert.Empty(cut.FindAll(".ff-card"));
        Assert.NotEmpty(cut.FindAll(".ff-fan"));
    }

    [Fact]
    public void TheCardsScrim_ReturnsToTheFan()
    {
        var cut = RenderFilter([Search(), Discipline()]);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();
        Assert.NotEmpty(cut.FindAll(".ff-card"));

        cut.Find(".fsh-scrim").Click();

        Assert.Empty(cut.FindAll(".ff-card"));
        Assert.NotEmpty(cut.FindAll(".ff-fan"));
    }

    [Fact]
    public void TheFab_WhileACardIsOpen_ClosesEverything()
    {
        var cut = RenderFilter([Search(), Discipline()]);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[1].Click();

        cut.Find(".ff-fab").Click();

        Assert.Empty(cut.FindAll(".ff-card"));
        Assert.Empty(cut.FindAll(".ff-fan"));
    }

    [Fact]
    public void Escape_OnTheFan_ClosesIt()
    {
        var cut = RenderFilter([Search(), Discipline()]);
        cut.Find(".ff-fab").Click();

        cut.Find(".ff").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(cut.FindAll(".ff-fan"));
    }

    [Fact]
    public void TheSearchCard_CommitsTheTypedText_AndStaysOpen()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Search(), Discipline()], changes.Add);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[0].Click();

        cut.Find("input[name='filter-search']").Change("  ран ");

        var change = Assert.Single(changes);
        Assert.Equal("q", change.CategoryId);
        Assert.Equal(["ран"], change.Values);
        Assert.NotEmpty(cut.FindAll(".ff-card"));
    }

    [Fact]
    public void ArrowKeys_OnTheFan_DoNotCloseIt()
    {
        var cut = RenderFilter([Search(), Discipline()]);
        cut.Find(".ff-fab").Click();
        cut.FindAll(".ff-cat")[0].Focus();

        cut.Find(".ff").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "ArrowUp" });

        Assert.Equal(2, cut.FindAll(".ff-cat").Count);
    }

    // The fan runs bottom → top: Пошук, Період, Вид. While a search is applied Період is disabled and sits mid-fan, so an arrow from Пошук must step past it to Вид — the positive half is that
    // Вид IS reached; the negative half is that an arrow with nothing enabled beyond it goes nowhere.
    [Fact]
    public void TheArrows_StepPastAnUnavailableCategory_AndStopAtTheEnds()
    {
        FilterCategory[] fan = [Search("ран"), Period() with { Unavailable = "пошук читає все" }, Hall()];

        Assert.Equal(2, FilterCategories.Step(fan, 0, 1));
        Assert.Equal(0, FilterCategories.Step(fan, 2, -1));
        Assert.Null(FilterCategories.Step(fan, 2, 1));
        Assert.Null(FilterCategories.Step([Search(), Period() with { Unavailable = "x" }], 0, 1));
        Assert.Equal(1, FilterCategories.Step([Search(), Period()], 0, 1));
    }

    [Fact]
    public void TheSearchAllLink_IsAbsent_UntilTheSurfaceCanHonourIt()
    {
        var cut = RenderFilter([Search()]);
        cut.Find(".ff-fab").Click();
        cut.Find(".ff-cat").Click();

        Assert.Empty(cut.FindAll("button.ff-card-link"));
    }

    [Fact]
    public void TheSearchCard_LeadsToTheCatalogue_WhateverTheSurfaceCanHonour()
    {
        var cut = RenderFilter([Search()]);
        cut.Find(".ff-fab").Click();
        cut.Find(".ff-cat").Click();

        var link = cut.Find("a.ff-card-link");
        Assert.Equal("/practitioners", link.GetAttribute("href"));
        Assert.Equal("Search the catalogue ›", Flat(link.TextContent));
    }

    // S2b desktop half (#8171; boards Wide, DeskSpace): from 768 the categories are a row of pills and a card is a popover under its pill. Both parts are in the markup and the
    // stylesheet shows one, so these tests read the row part directly.
    private static string Flat(string text) => text.Replace("\u00A0", " ").Trim();

    [Fact]
    public void TheRow_HasOnePillPerCategory_NamingTheValueAChosenOrDefaultCategoryHas()
    {
        var cut = RenderFilter([Search(), Period(), Discipline("hatha")]);

        var pills = cut.FindAll(".ff-row .ff-pill");

        Assert.Equal(["Пошук", "Період · Усе", "Дисципліна · Хатха"], pills.Select(p => p.GetAttribute("aria-label")));
        Assert.Equal(["ff-pill", "ff-pill", "ff-pill ff-lit"], pills.Select(p => p.ClassName));
        Assert.Empty(cut.FindAll(".ff-pop"));
    }

    [Fact]
    public void APill_OpensItsPopover_AndASecondClickClosesIt()
    {
        var cut = RenderFilter([Search(), Discipline()]);

        cut.FindAll(".ff-row .ff-pill")[1].Click();
        Assert.Equal("Дисципліна", Flat(cut.Find(".ff-pop .ff-card-title").TextContent));
        Assert.Equal("true", cut.FindAll(".ff-row .ff-pill")[1].GetAttribute("aria-expanded"));
        Assert.Equal(["Віньяса", "Інь-йога", "Хатха"], cut.FindAll(".ff-pop .ff-chip").Select(c => Flat(c.TextContent)));

        cut.FindAll(".ff-row .ff-pill")[1].Click();
        Assert.Empty(cut.FindAll(".ff-pop"));
    }

    [Fact]
    public void AMultiPopover_AppliesLive_AndStaysOpen_ASinglePopoverAppliesAndCloses()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Discipline("hatha"), Hall()], changes.Add);

        cut.FindAll(".ff-row .ff-pill")[0].Click();
        cut.FindAll(".ff-pop .ff-chip")[0].Click();
        Assert.Equal(["hatha", "vinyasa"], changes.Last().Values);
        Assert.NotEmpty(cut.FindAll(".ff-pop"));

        cut.FindAll(".ff-row .ff-pill")[1].Click();
        cut.FindAll(".ff-pop .ff-chip")[0].Click();
        Assert.Equal("hall", changes.Last().CategoryId);
        Assert.Equal(["light"], changes.Last().Values);
        Assert.Empty(cut.FindAll(".ff-pop"));
    }

    [Fact]
    public void ANarrowedPopover_ClearsItsCategoryFromTheHeader_Escape_ClosesIt()
    {
        var changes = new List<FilterChange>();
        var cut = RenderFilter([Discipline("hatha")], changes.Add);
        cut.FindAll(".ff-row .ff-pill")[0].Click();

        cut.Find(".ff-pop-all").Click();
        Assert.Equal(new FilterChange("discipline", []), changes.Single());

        cut.Find(".ff").KeyDown(new Microsoft.AspNetCore.Components.Web.KeyboardEventArgs { Key = "Escape" });
        Assert.Empty(cut.FindAll(".ff-pop"));
    }

    [Fact]
    public void Reset_IsInTheRowOnlyWhileSomethingIsNarrowed_AndCallsTheSurface()
    {
        var resets = 0;
        var categories = new[] { Search(), Discipline("hatha") };
        var cut = Render<FlowFilter>(p => p
            .Add(x => x.Categories, categories)
            .Add(x => x.OnReset, Microsoft.AspNetCore.Components.EventCallback.Factory.Create(this, () => resets++)));

        cut.Find(".ff-reset").Click();
        Assert.Equal(1, resets);

        cut.Render(p => p.Add(x => x.Categories, [Search(), Discipline()]));
        Assert.Empty(cut.FindAll(".ff-reset"));
    }
}
