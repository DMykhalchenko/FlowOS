// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Pages.Help;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Help;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #9976 layer 4d — where the links into the catalogue are drawn: a space's and a teacher's line under the schedule, the landing chip of a direction with one group, and the help line of the booking article — each only
// when the catalogue has a page to lead to, and none of them anywhere else.
public sealed class ClassCatalogueLinkPlacementTests : FlowOSTestContext
{
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueLinkPlacementTests()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        Services.AddSingleton<IHelpCatalogue>(new EmbeddedHelpCatalogue(typeof(EmbeddedHelpCatalogue).Assembly));
        Services.AddSingleton<IHelpShotCatalogue>(new NoShots());
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private sealed class NoShots : IHelpShotCatalogue
    {
        public string? Window => null;

        public IReadOnlyList<HelpShot> For(string slug, int step) => [];
    }

    private sealed class Links(bool exists = false, string? space = null, string? teacher = null, Dictionary<string, string>? directions = null, string? guide = null) : IClassCatalogueLinks
    {
        public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) =>
            Task.FromResult(spaceSlug == guide ? new ClassCatalogueLink("/guides/yoga-na-podoli", "У гіді: йога на Подолі ›") : null);

        public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) =>
            Task.FromResult(spaceSlug == space ? new ClassCatalogueLink("/classes/kyiv/yoga", "Ще йога у Києві ›") : null);

        public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) =>
            Task.FromResult(teacherSlug == teacher ? new ClassCatalogueLink("/classes/kyiv/yoga", "Ще йога у Києві ›") : null);

        public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) =>
            Task.FromResult(directions is not null && directions.TryGetValue(directionKey, out var path) ? new ClassCatalogueLink(path, "x") : null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(exists);
    }

    private void Use(IClassCatalogueLinks links) => Services.AddScoped(_ => links);

    [Fact]
    public void ASpacesLine_IsALinkToItsGroupPage_AndIsAbsentWhenThereIsNone()
    {
        Use(new Links(space: "prostir"));

        var line = Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir")).Find("a.cml");
        Assert.Equal("/classes/kyiv/yoga", line.GetAttribute("href"));
        Assert.Equal("Ще йога у Києві ›", line.TextContent.Trim());

        Assert.Empty(Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "another-space")).FindAll("a.cml"));
        Assert.Empty(Render<CatalogueMoreLine>().FindAll("a.cml"));
    }

    [Fact]
    public void ATeachersLine_IsReadByTheProfileSlug()
    {
        Use(new Links(teacher: "maria"));

        Assert.Single(Render<CatalogueMoreLine>(p => p.Add(c => c.TeacherSlug, "maria")).FindAll("a.cml"));
        Assert.Empty(Render<CatalogueMoreLine>(p => p.Add(c => c.TeacherSlug, "nobody")).FindAll("a.cml"));
    }

    [Fact]
    public void ALandingChip_LeadsToItsGroupPage_AndEveryOtherKeepsTheDirectory()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.LandingDirections));
        Use(new Links(directions: new() { ["music"] = "/classes/kyiv/music" }));

        var hrefs = Render<LandingDirections>().FindAll(".ld-link").Select(a => a.GetAttribute("href")).ToList();

        Assert.Equal("/classes/kyiv/music", hrefs[4]);
        Assert.Equal("/practitioners?dir=movement-body", hrefs[0]);
        Assert.Equal(1, hrefs.Count(h => h!.StartsWith("/classes", StringComparison.Ordinal)));
    }

    [Fact]
    public void TheBookingArticle_HasTheCatalogueLine_OnlyWhileTheCatalogueExists_AndNoOtherArticleHasIt()
    {
        Use(new Links(exists: true));
        Assert.Equal("/classes", Render<HelpArticlePage>(p => p.Add(x => x.Slug, "book-a-class")).Find("a.chl").GetAttribute("href"));
        Assert.Empty(Render<HelpArticlePage>(p => p.Add(x => x.Slug, "create-series")).FindAll("a.chl"));
    }

    [Fact]
    public void TheBookingArticle_HasNoCatalogueLine_WhileThereIsNoCatalogue()
    {
        Use(new Links(exists: false));

        Assert.Empty(Render<HelpArticlePage>(p => p.Add(x => x.Slug, "book-a-class")).FindAll("a.chl"));
    }

    [Fact]
    public void TheSeekLine_IsNotDrawnWhileSeekIsOff()
    {
        Use(new Links());

        Assert.Empty(Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir")).FindAll("a.cml-seek"));
    }

    [Fact]
    public void TheSeekLine_LeadsToTheFormOfThisSpaceOrTeacher()
    {
        Use(new Links());
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));

        Assert.Equal("/s/prostir/%D1%88%D1%83%D0%BA%D0%B0%D1%8E",
            Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir")).Find("a.cml-seek").GetAttribute("href"));
        Assert.Equal("/p/maria/%D1%88%D1%83%D0%BA%D0%B0%D1%8E",
            Render<CatalogueMoreLine>(p => p.Add(c => c.TeacherSlug, "maria")).Find("a.cml-seek").GetAttribute("href"));
        Assert.Empty(Render<CatalogueMoreLine>().FindAll("a.cml-seek"));
    }

    // D52-K35 (#13780): the key and the seek line come first, the quiet links after them in one row.
    [Fact]
    public void TheMonthAndTheSeekLine_StandAboveOneRowOfQuietLinks()
    {
        Use(new Links(space: "prostir", guide: "prostir"));
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));

        var cut = Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir").Add(c => c.MonthHref, "/s/prostir/classes")
            .Add(c => c.Also, "<a href='/feed.ics'>x</a>"));

        Assert.Equal(["cml-month", "cml-seek"], cut.FindAll(".cml-top > a").Select(a => a.ClassName));
        Assert.Equal(["/classes/kyiv/yoga", "/guides/yoga-na-podoli", "/feed.ics"], cut.FindAll(".cml-top + .cml-quiet > a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void WithNothingToLeadTo_NoRowAndNoLineAreLeft()
    {
        Use(new Links());

        Assert.Empty(Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir")).Markup.Trim());
        Assert.Empty(Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir").Add(c => c.MonthHref, "/s/prostir/classes")).FindAll(".cml-quiet"));
    }
}
