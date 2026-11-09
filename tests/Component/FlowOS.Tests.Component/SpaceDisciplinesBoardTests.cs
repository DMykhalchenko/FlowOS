// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Taxonomy;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// «Дисципліни простору» by the board SpaceDisc (#8317): the title and search, «Обрані вами», «Напрями» as folds.
public sealed class SpaceDisciplinesBoardTests : FlowOSTestContext
{
    private readonly List<string> _toggled = [];

    public SpaceDisciplinesBoardTests()
    {
        var document = File.ReadAllText(RepoFile("config", "disciplines", "taxonomy.json"));
        Services.AddSingleton<ICatalogueReader>(JsonCatalogueReader.FromJson([document]));
        Services.AddSingleton<IDisciplineTaxonomyReader>(JsonDisciplineTaxonomyReader.FromJson(document));
    }

    private static string RepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine([dir.FullName, .. parts])))
            dir = dir.Parent;
        return Path.Combine([dir!.FullName, .. parts]);
    }

    private IReadOnlyList<string> _taught = [];

    private IRenderedComponent<SpaceDisciplinesBoard> RenderBoard(params string[] selected) =>
        Render<SpaceDisciplinesBoard>(p => p
            .Add(c => c.Selected, new HashSet<string>(selected, StringComparer.OrdinalIgnoreCase))
            .Add(c => c.Taught, _taught)
            .Add(c => c.OnToggle, EventCallback.Factory.Create<string>(this, key => _toggled.Add(key))));

    [Fact]
    public void Board_HasTheTitleTheExplanationAndTheSearch()
    {
        var cut = RenderBoard();

        Assert.Equal("Space disciplines", cut.Find(".sdb-title").TextContent);
        Assert.NotEmpty(cut.Find(".sdb-intro").TextContent);
        Assert.NotNull(cut.Find("input[type=search]"));
    }

    [Fact]
    public void Board_ListsTheDirectionsAsClosedFolds_TheOneWithAChoiceSaysHowMany_AndOpensOnATap()
    {
        var cut = RenderBoard("Hatha");

        Assert.NotEmpty(cut.FindAll(".sdb-fold"));
        Assert.All(cut.FindAll(".sdb-fold"), f => Assert.Equal("false", f.GetAttribute("aria-expanded")));
        var withChoice = cut.FindAll(".sdb-fold").Single(f => f.TextContent.Contains("1 chosen"));
        Assert.Empty(cut.FindAll("[name=space-disc-Hatha]"));

        withChoice.Click();

        Assert.NotNull(cut.Find("[name=space-disc-Hatha]"));
    }

    [Fact]
    public void Board_AChosenOne_ShowsUnderChosen_AndATapTakesItOff()
    {
        var cut = RenderBoard("Hatha");

        cut.Find("[name=space-disc-chosen-Hatha]").Click();

        Assert.Equal(["Hatha"], _toggled);
    }

    [Fact]
    public void Board_ATapOnAChip_ReportsItsKey()
    {
        var cut = RenderBoard("Hatha");

        cut.FindAll(".sdb-fold").Single(f => f.TextContent.Contains("1 chosen")).Click();
        cut.Find("[name=space-disc-Hatha]").Click();

        Assert.Equal(["Hatha"], _toggled);
    }

    [Fact]
    public void Board_Search_ListsOnlyTheDirectionsWithAMatch_AllOpen()
    {
        var cut = RenderBoard();
        var all = cut.FindAll(".sdb-fold").Count;

        cut.Find("input[type=search]").Input("hatha");

        var folds = cut.FindAll(".sdb-fold");
        Assert.InRange(folds.Count, 1, all - 1);
        Assert.All(folds, f => Assert.Equal("true", f.GetAttribute("aria-expanded")));
        Assert.NotNull(cut.Find("[name=space-disc-Hatha]"));
    }

    [Fact]
    public void Board_SearchWithNoMatch_SaysSo()
    {
        var cut = RenderBoard();

        cut.Find("input[type=search]").Input("zzzzzzzzz");

        Assert.Empty(cut.FindAll(".sdb-fold"));
        Assert.Equal("Nothing found", cut.Find(".sdb-empty").TextContent);
    }

    [Fact]
    public void Board_OnlyOffersWhatTheStudiosOwnSaveAccepts()
    {
        var cut = RenderBoard();
        var taxonomy = Services.GetRequiredService<IDisciplineTaxonomyReader>();
        cut.Find("input[type=search]").Input("a");

        var keys = cut.FindAll(".sdb-chip[name^=space-disc-]").Select(c => c.GetAttribute("name")!["space-disc-".Length..]);
        Assert.All(keys, k => Assert.True(taxonomy.TryGetElement(k, out _), k));
    }

    [Fact]
    public void Board_FromYourClasses_ShowsWhatTheClassesCarry_AsPillsNothingToTap()
    {
        _taught = ["Hatha", "vinyasa", "not-in-the-catalogue"];

        var cut = RenderBoard();

        Assert.Equal("From your classes", cut.Find(".sdb-head-name").TextContent);
        var pills = cut.FindAll("[name^=space-disc-taught-]");
        Assert.Equal(["space-disc-taught-Hatha", "space-disc-taught-Vinyasa"], pills.Select(p => p.GetAttribute("name")!).OrderBy(n => n).ToArray());
        Assert.DoesNotContain(pills, p => p.TagName == "BUTTON");
    }

    [Fact]
    public void Board_NoClassesYet_HasNoSuchBlock_AndWhileSearchingItStepsAside()
    {
        Assert.Empty(RenderBoard().FindAll("[name^=space-disc-taught-]"));

        _taught = ["Hatha"];
        var cut = RenderBoard();
        Assert.NotEmpty(cut.FindAll("[name^=space-disc-taught-]"));

        cut.Find("input[type=search]").Input("hatha");

        Assert.Empty(cut.FindAll("[name^=space-disc-taught-]"));
    }
}
