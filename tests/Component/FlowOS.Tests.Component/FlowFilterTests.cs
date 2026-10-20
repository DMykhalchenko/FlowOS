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

    [Fact]
    public void TheSearchAllLink_IsAbsent_UntilTheSurfaceCanHonourIt()
    {
        var cut = RenderFilter([Search()]);
        cut.Find(".ff-fab").Click();
        cut.Find(".ff-cat").Click();

        Assert.Empty(cut.FindAll(".ff-card-link"));
    }
}
