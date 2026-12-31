using System.Globalization;
using BbTenantId = FlowOS.BuildingBlocks.Domain.Tenancy.TenantId;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Guides;
using FlowOS.Web.Localization;
using FlowOS.Web.Platform;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Xunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;

namespace FlowOS.Tests.Component;

// #10476 (boards of #10497: SpaceSched, DeskSpacePublic, ClassCatalogue, DeskClassCatalogue, ClassCatalogueDistrict, DeskClassCatalogueDistrict) — the guide of a district is reached from the page of a space in it and from the
// catalogue pages of its city, and the last crumb of a district page names the district once with its other name. /guides had no inbound link at all, which is a signal a search engine reads as «unimportant».
public sealed class GuideLinksTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Start = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
          "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі", "alternateNames": ["Подол", "Podil"] }, { "slug": "obolon", "nameUk": "Оболонь", "locativeUk": "на Оболоні" } ] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
              { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
              { "key": "pilates-barre", "nameUk": "Пілатес", "nameEn": "Pilates", "classesOfUk": "з пілатесу" } ] } ],
          "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public GuideLinksTests()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton<ICatalogueReader>(Catalogue);
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private sealed class Guides(params Guide[] all) : IGuideCatalogue
    {
        public IReadOnlyList<Guide> All => all;

        public IReadOnlyList<string> Failed => [];

        public Guide? Find(string slug) => all.FirstOrDefault(g => g.Slug == slug);
    }

    private static Guide GuideOf(string slug, string city, string district, string group = "yoga") =>
        new(slug, "T", "D", "K", new DateOnly(2026, 11, 16), true, [new GuideClassesBlock(city, group, district, null, 4)], []);

    // ─── which guide is about which district ─────────────────────────────────

    [Fact]
    public void AGuide_IsAboutTheDistrictItsBlockOfClassesNames()
    {
        var catalogue = new Guides(GuideOf("yoga-na-podoli", "kyiv", "podil"));

        Assert.Equal("yoga-na-podoli", catalogue.ForDistrict("kyiv", "podil", "yoga")!.Slug);
        Assert.Null(catalogue.ForDistrict("kyiv", "obolon", "yoga"));
        Assert.Null(catalogue.ForDistrict("lviv", "podil", "yoga"));
        Assert.Equal("yoga", catalogue.ForDistrict("kyiv", "podil", "yoga")!.BlockFor("kyiv", "podil")!.Group);
    }

    // #13906 — two guides about one district: the newest comes first in the list, and the yoga guide shows pilates classes too, as its second block.
    private static readonly Guide PilatesGuide = GuideOf("pilates-na-podoli", "kyiv", "podil", "pilates-barre");
    private static readonly Guide YogaGuide = new("yoga-na-podoli", "T", "D", "K", new DateOnly(2026, 11, 16), true,
        [new GuideClassesBlock("kyiv", "yoga", "podil", null, 4), new GuideClassesBlock("kyiv", "pilates-barre", "podil", null, 4)], []);

    [Theory]
    [InlineData("yoga", "yoga-na-podoli")]
    [InlineData("pilates-barre", "pilates-na-podoli")]
    [InlineData("dance", "pilates-na-podoli")]
    public void OfTwoGuidesAboutADistrict_TheOneOfTheDirectionIsTaken_WhicheverIsNewer(string group, string slug)
    {
        Assert.Equal(slug, new Guides(PilatesGuide, YogaGuide).ForDistrict("kyiv", "podil", group)!.Slug);
        Assert.Equal(group == "dance" ? "yoga-na-podoli" : slug, new Guides(YogaGuide, PilatesGuide).ForDistrict("kyiv", "podil", group)!.Slug);
    }

    [Fact]
    public void AGuideThatShowsTheDirectionSecond_IsTakenBeforeAGuideThatDoesNotShowIt() =>
        Assert.Equal("yoga-na-podoli", new Guides(GuideOf("dance-na-podoli", "kyiv", "podil", "dance"), YogaGuide).ForDistrict("kyiv", "podil", "pilates-barre")!.Slug);

    // ─── the space's line (boards SpaceSched, DeskSpacePublic) ────────────────

    private static ClassCataloguePlaced Placed(string? district, string space = "prostir", string group = "yoga") =>
        new("kyiv", group, new PublicSlotDto(Guid.NewGuid(), Tenant, "Клас", Start, Start.AddHours(1), 10, "T", Guid.NewGuid(), "Vinyasa", null, 30_000),
            new ListablePlaceRef(new BbTenantId(Tenant), space, "Простір", null, "Київ"))
        { District = district };

    private sealed class Client(IReadOnlyList<ClassCataloguePlaced> classes) : IClassCatalogueClient
    {
        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], 0, 0, new Dictionary<string, int>(), []));

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCataloguePageContent(target, [], 0, 0, null));

        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) => Task.FromResult(classes);
    }

    private sealed class NoPages : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueResolution(target, ClassCataloguePageState.Absent, 0, 0));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([]);
    }

    private IClassCatalogueLinks Links(IReadOnlyList<ClassCataloguePlaced> classes, params Guide[] guides) =>
        new ClassCatalogueLinks(new Client(classes), new NoPages(), Cities, Catalogue, Services.GetRequiredService<IStringLocalizer<PublicResource>>(), new Guides(guides));

    [Fact]
    public async Task ASpaceInADistrictWithAGuide_LinksToItWithTheWordsOfTheBoard()
    {
        var link = await Links([Placed("podil")], GuideOf("yoga-na-podoli", "kyiv", "podil")).GuideForSpaceAsync("prostir", CancellationToken.None);

        Assert.Equal("/guides/yoga-na-podoli", link!.Path);
        Assert.Equal("У гіді: йога на Подолі ›", link.Label);
    }

    [Theory]
    [InlineData("yoga", "pilates-barre", "/guides/yoga-na-podoli", "У гіді: йога на Подолі ›")]
    [InlineData("pilates-barre", "yoga", "/guides/pilates-na-podoli", "У гіді: пілатес на Подолі ›")]
    public async Task ASpaceInADistrictWithTwoGuides_LinksTheGuideOfMostOfItsClasses(string most, string fewer, string path, string label)
    {
        var link = await Links([Placed("podil", group: fewer), Placed("podil", group: most), Placed("podil", group: most)], PilatesGuide, YogaGuide)
            .GuideForSpaceAsync("prostir", CancellationToken.None);

        Assert.Equal((path, label), (link!.Path, link.Label));
    }

    [Fact]
    public async Task ASpaceWithNoDistrict_OrWhoseDistrictHasNoGuide_OrWithNoClass_HasNoGuideLine()
    {
        var guide = GuideOf("yoga-na-podoli", "kyiv", "podil");

        Assert.Null(await Links([Placed(null)], guide).GuideForSpaceAsync("prostir", CancellationToken.None));
        Assert.Null(await Links([Placed("obolon")], guide).GuideForSpaceAsync("prostir", CancellationToken.None));
        Assert.Null(await Links([Placed("podil", "another")], guide).GuideForSpaceAsync("prostir", CancellationToken.None));
        Assert.Null(await Links([Placed("podil")]).GuideForSpaceAsync("prostir", CancellationToken.None));
    }

    // ─── the catalogue pages (boards ClassCatalogue*, ClassCatalogueDistrict*) ─

    private readonly List<ClassCatalogueResolution> _pages = [];

    private void Page(ClassCatalogueTarget target, ClassCataloguePageState state, int classes, int teachers)
    {
        _pages.Add(new ClassCatalogueResolution(target, state, classes, teachers));
        _content[target] = new ClassCataloguePageContent(target, [], teachers, 1, 35_000);
    }

    private readonly Dictionary<ClassCatalogueTarget, ClassCataloguePageContent> _content = [];

    private sealed class PageClient(Dictionary<ClassCatalogueTarget, ClassCataloguePageContent> content) : IClassCatalogueClient
    {
        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) => Task.FromResult(content[target]);

        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]);
    }

    private sealed class PageResolver(List<ClassCatalogueResolution> pages) : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(pages.FirstOrDefault(r => r.Target == target) ?? new ClassCatalogueResolution(target, ClassCataloguePageState.Absent, 0, 0));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>([.. pages]);
    }

    private void UseCatalogue(params Guide[] guides)
    {
        Services.AddSingleton<IClassCatalogueClient>(new PageClient(_content));
        Services.AddSingleton<IClassCatalogueResolver>(new PageResolver(_pages));
        Services.AddSingleton<IGuideCatalogue>(new Guides(guides));
    }

    [Fact]
    public void TheGroupPage_NamesTheGuidesOfItsDistricts_UnderTheDistrictLine()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "obolon"), ClassCataloguePageState.Thin, 2, 1);
        UseCatalogue(GuideOf("yoga-na-podoli", "kyiv", "podil"));

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var lines = cut.FindAll(".cc-also");
        Assert.StartsWith("Йога за районами:", lines[0].TextContent.Trim(), StringComparison.Ordinal);
        Assert.StartsWith("Гіди:", lines[1].TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(["/guides/yoga-na-podoli"], lines[1].QuerySelectorAll("a").Select(a => a.GetAttribute("href")));
        Assert.Equal(["Йога на Подолі"], lines[1].QuerySelectorAll("a").Select(a => a.TextContent.Trim()));
    }

    // #10495 — on an English catalogue page the links to the other catalogue pages (the city and the district) go to their /en/ address; a guide has no English version and keeps its own.
    [Fact]
    public void AnEnglishCataloguePage_LinksTheOtherCataloguePagesUnderEn_AndAGuideAtItsOwnAddress()
    {
        Services.AddSingleton<NavigationManager>(new PublicPageNavigation("http://localhost/en/"));
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);
        UseCatalogue(GuideOf("yoga-na-podoli", "kyiv", "podil"));

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var hrefs = cut.FindAll("a[href^='/']").Select(a => a.GetAttribute("href")!).ToArray();
        Assert.Contains("/en/classes/kyiv", hrefs);
        Assert.Contains("/en/classes/kyiv/yoga/podil", hrefs);
        Assert.Contains("/guides/yoga-na-podoli", hrefs);
        Assert.DoesNotContain(hrefs, h => PublicLanguage.HasEnglish(h.Split('?', '#')[0]) && !PublicLanguage.TryStripEnglishPrefix(h.Split('?', '#')[0], out _));
    }

    [Fact]
    public void TheGroupPage_WithNoGuide_HasNoGuidesLine()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);
        UseCatalogue();

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.DoesNotContain(cut.FindAll(".cc-also"), l => l.TextContent.TrimStart().StartsWith("Гіди:", StringComparison.Ordinal));
    }

    [Fact]
    public void ADistrictPage_LinksItsGuide_AboveTheMoreInTheCatalogueLine()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 23, 6);
        UseCatalogue(GuideOf("yoga-na-podoli", "kyiv", "podil"));

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga").Add(c => c.District, "podil"));

        var lines = cut.FindAll(".cc-also");
        Assert.StartsWith("Гід:", lines[0].TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal("/guides/yoga-na-podoli", lines[0].QuerySelector("a")!.GetAttribute("href"));
        Assert.StartsWith("Ще в каталозі:", lines[1].TextContent.Trim(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("yoga", "podil", "/guides/yoga-na-podoli")]
    [InlineData("yoga", null, "/guides/yoga-na-podoli")]
    [InlineData("pilates-barre", "podil", "/guides/pilates-na-podoli")]
    [InlineData("pilates-barre", null, "/guides/pilates-na-podoli")]
    public void ACataloguePage_LinksTheGuideOfItsOwnDirection(string group, string? district, string guide)
    {
        Page(new ClassCatalogueTarget("kyiv", group), ClassCataloguePageState.Indexable, 23, 6);
        Page(new ClassCatalogueTarget("kyiv", group, "podil"), ClassCataloguePageState.Indexable, 10, 3);
        UseCatalogue(PilatesGuide, YogaGuide);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, group).Add(c => c.District, district));

        Assert.Equal([guide], cut.FindAll(".cc-also a[href^='/guides/']").Select(a => a.GetAttribute("href")));
    }

    // ─── DEC-412 item 6: the other name once, in the last crumb, never in the h1 or the title ──

    [Fact]
    public void TheLastCrumbOfADistrictPage_NamesTheDistrictWithItsOtherNameInBrackets_AndTheHeadingDoesNot()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);
        UseCatalogue();

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga").Add(c => c.District, "podil"));

        Assert.Equal("Поділ (Подол)", cut.Find(".cc-crumbs [aria-current=page]").TextContent.Trim());
        Assert.Equal("Йога на Подолі", cut.Find("h1.cc-title").TextContent.Trim());
        Assert.DoesNotContain("Подол)", cut.Find("h1.cc-title").TextContent);
        Assert.DoesNotContain("Подол)", cut.Markup.Substring(0, Math.Max(0, cut.Markup.IndexOf("<h1", StringComparison.Ordinal))).Split("<nav", 2)[0]);
    }

    [Fact]
    public void ADistrictWithNoOtherName_KeepsItsPlainCrumb()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga", "obolon"), ClassCataloguePageState.Indexable, 10, 3);
        UseCatalogue();

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga").Add(c => c.District, "obolon"));

        Assert.Equal("Оболонь", cut.Find(".cc-crumbs [aria-current=page]").TextContent.Trim());
    }

    // ─── the line itself on the space's page ─────────────────────────────────

    [Fact]
    public void TheSpacesLine_DrawsTheGuideLink_UnderTheCatalogueLine()
    {
        Services.AddScoped<IClassCatalogueLinks>(_ => new StubLinks());

        var cut = Render<CatalogueMoreLine>(p => p.Add(c => c.SpaceSlug, "prostir"));

        var links = cut.FindAll("a.cml");
        Assert.Equal(["/classes/kyiv/yoga", "/guides/yoga-na-podoli"], links.Select(a => a.GetAttribute("href")));
        Assert.Equal("У гіді: йога на Подолі ›", links[1].TextContent.Trim());
    }

    private sealed class StubLinks : IClassCatalogueLinks
    {
        public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(new("/classes/kyiv/yoga", "Ще йога у Києві ›"));

        public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(new("/guides/yoga-na-podoli", "У гіді: йога на Подолі ›"));

        public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
