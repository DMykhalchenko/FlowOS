// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using CataloguePage = FlowOS.Web.Components.Pages.Public.ClassCataloguePage;

namespace FlowOS.Tests.Component;

// #9976 layer 4 — the class catalogue page (boards ClassCatalogue*, DeskClassCatalogue*): its h1 and opening are the templates' words, its rows lead on to the space's booking page, its breadcrumbs back to the
// catalogue, its cards and chips to the group pages — the edges the storefront discovery graph owes it — and a Thin page says so and offers the pages that exist.
public sealed class ClassCataloguePageTests : FlowOSTestContext
{
    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [],
          "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" }, { "slug": "obolon", "nameUk": "Оболонь", "locativeUk": "на Оболоні" } ] },
          { "slug": "kharkiv", "nameUk": "Харків", "locativeUk": "у Харкові", "aliases": [], "districts": [] } ] }
        """);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;
    private readonly FakeClient _client = new();
    private readonly List<ClassCatalogueResolution> _pages = [];

    public ClassCataloguePageTests()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("uk");
        Services.AddSingleton<ICityReference>(Cities);
        Services.AddSingleton<IClassCatalogueClient>(_client);
        Services.AddSingleton<IClassCatalogueResolver>(new FakeResolver(_pages));
    }

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static readonly DateTimeOffset Day = new(2026, 11, 11, 10, 0, 0, TimeSpan.Zero);

    private static ClassCatalogueRow Row(int minutes, string title = "Вечірня віньяса") =>
        new(Guid.NewGuid(), Day.AddMinutes(minutes), Day.AddHours(1), title, "yoga", "Марія Бондар", "prostir", "Простір Дихання", "вул. Сагайдачного, 12", 35_000, false);

    private void Page(ClassCatalogueTarget target, ClassCataloguePageState state, int classes, int teachers, IReadOnlyList<ClassCatalogueRow>? rows = null)
    {
        _pages.Add(new ClassCatalogueResolution(target, state, classes, teachers));
        _client.Pages[target] = new ClassCataloguePageContent(target, rows ?? [], teachers, 1, 35_000);
    }

    [Fact]
    public void AGroupPage_HasTheH1AndTheOpening_AndEachRowLeadsOnToTheBookingPageOfItsSpace()
    {
        var rows = new[] { Row(0), Row(30, "Хатха") };
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, rows);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Equal("Йога у Києві", cut.Find("h1.cc-title").TextContent.Trim());
        Assert.StartsWith("2 заняття з йоги у Києві на найближчі 14 днів: 4 викладачі, 1 простір, від 350", cut.Find(".cc-opening").TextContent, StringComparison.Ordinal);
        var links = cut.FindAll(".cc-row a.cc-class").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(rows.Select(r => $"/s/prostir/book/{r.SlotId}"), links);
        Assert.Equal("/practitioners", cut.Find(".cc-crumbs a").GetAttribute("href"));
    }

    // #9976 layer 4c — a teacher's own online class has no space: it books on the slug-less door, as the public schedules do.
    // #12646 — every catalogue page carries the share card (og:image and the twitter:* tags) the other public pages carry, and /classes a snippet longer than its 40-character opening.
    [Theory]
    [InlineData(null, null)]
    [InlineData("kyiv", "yoga")]
    public void EveryCataloguePage_CarriesTheShareCard(string? city, string? group)
    {
        var target = new ClassCatalogueTarget(city, group);
        Page(target, ClassCataloguePageState.Indexable, 12, 4, [Row(0)]);
        if (city is null)
            Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 12, 4, [Row(0)]);

        JSInterop.Mode = Bunit.JSRuntimeMode.Loose;

        var cut = Render(builder =>
        {
            builder.OpenComponent<Microsoft.AspNetCore.Components.Web.HeadOutlet>(0);
            builder.CloseComponent();
            builder.OpenComponent<CataloguePage>(1);
            builder.AddAttribute(2, nameof(CataloguePage.City), city);
            builder.AddAttribute(3, nameof(CataloguePage.Group), group);
            builder.CloseComponent();
        });

        cut.WaitForAssertion(() =>
        {
            var image = cut.Find("meta[property='og:image']").GetAttribute("content");
            Assert.EndsWith(".png", image, StringComparison.Ordinal);
            Assert.StartsWith("http", image, StringComparison.Ordinal);
            Assert.Equal("summary_large_image", cut.Find("meta[name='twitter:card']").GetAttribute("content"));
            Assert.Equal(image, cut.Find("meta[name='twitter:image']").GetAttribute("content"));
            Assert.Equal(cut.Find("meta[property='og:title']").GetAttribute("content"), cut.Find("meta[name='twitter:title']").GetAttribute("content"));
            Assert.Equal(cut.Find("meta[name='description']").GetAttribute("content"), cut.Find("meta[name='twitter:description']").GetAttribute("content"));
            if (city is null)
                Assert.True(cut.Find("meta[name='description']").GetAttribute("content")!.Length > 90);
        });
    }

    [Fact]
    public void ARowOfATeacherWithNoSpace_BooksOnTheSlugLessDoor()
    {
        var target = new ClassCatalogueTarget("online", "yoga");
        var online = Row(0) with { SpaceSlug = null, SpaceName = null, Street = null, Online = true };
        Page(target, ClassCataloguePageState.Thin, 1, 1, [online]);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "online").Add(c => c.Group, "yoga"));

        Assert.Equal($"/events/{online.SlotId}/book", cut.Find(".cc-row a.cc-class").GetAttribute("href"));
        Assert.Contains("Онлайн", cut.Find(".cc-row").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void ATeacherWithAnActiveProfile_IsALinkToIt_AndOneWithNoneIsPlainText()
    {
        var rows = new[] { Row(0) with { TeacherSlug = "maria-bondar" }, Row(30) with { Teacher = "Без сторінки", TeacherSlug = null } };
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, rows);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var link = Assert.Single(cut.FindAll("a.cc-teacher"));
        Assert.Equal("/p/maria-bondar", link.GetAttribute("href"));
        Assert.Equal("Марія Бондар", link.TextContent.Trim());
        Assert.Contains(cut.FindAll("span.cc-teacher"), t => t.TextContent.Trim() == "Без сторінки");
    }

    [Fact]
    public void ARowNeverNestsALinkInsideALink()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, [Row(0) with { TeacherSlug = "maria-bondar" }]);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Empty(cut.FindAll("a a"));
    }

    // #10317 (board DeskClassCatalogue) — the group page names its district pages under the list, the one with more classes first; nothing when the group has none.
    [Fact]
    public void AGroupPage_NamesItsDistrictPages_UnderTheList()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, [Row(0)]);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "obolon"), ClassCataloguePageState.Thin, 2, 1);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var line = cut.Find(".cc-also");
        Assert.StartsWith("Йога за районами:", line.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(["/classes/kyiv/yoga/podil", "/classes/kyiv/yoga/obolon"], line.QuerySelectorAll("a").Select(a => a.GetAttribute("href")));
        Assert.Equal(["Поділ", "Оболонь"], line.QuerySelectorAll("a").Select(a => a.TextContent.Trim()));
    }

    [Fact]
    public void AGroupPageWithNoDistrictPages_HasNoDistrictLine()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, [Row(0)]);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Empty(cut.FindAll(".cc-also"));
    }

    // #10317 (board ClassCatalogueDistrict) — a district page: the district in the h1 and the crumbs (the group a link back), and under the list the city's page of the group, the other districts and online.
    [Fact]
    public void ADistrictPage_HasTheDistrictInItsWords_AndLeadsToTheGroupItsSiblingsAndOnline()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga", "podil"), ClassCataloguePageState.Indexable, 10, 3, [Row(0)]);
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 23, 6);
        Page(new ClassCatalogueTarget("kyiv", "yoga", "obolon"), ClassCataloguePageState.Thin, 2, 1);
        Page(new ClassCatalogueTarget("online", "yoga"), ClassCataloguePageState.Thin, 3, 1);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga").Add(c => c.District, "podil"));

        Assert.Equal("Йога на Подолі", cut.Find("h1.cc-title").TextContent.Trim());
        Assert.Equal(["/practitioners", "/classes/kyiv", "/classes/kyiv/yoga"], cut.FindAll(".cc-crumbs a").Select(a => a.GetAttribute("href")));
        Assert.Equal("Поділ", cut.Find(".cc-crumbs [aria-current=page]").TextContent.Trim());
        var line = cut.Find(".cc-also");
        Assert.StartsWith("Ще в каталозі:", line.TextContent.Trim(), StringComparison.Ordinal);
        Assert.Equal(["/classes/kyiv/yoga", "/classes/kyiv/yoga/obolon", "/classes/online/yoga"], line.QuerySelectorAll("a").Select(a => a.GetAttribute("href")));
        Assert.Equal(["Йога у Києві", "Йога на Оболоні", "Онлайн-йога"], line.QuerySelectorAll("a").Select(a => a.TextContent.Trim()));
    }

    [Fact]
    public void AThinGroupPage_SaysSo_AndOffersTheCityAndTheOnlinePageThatExist()
    {
        Page(new ClassCatalogueTarget("kyiv", "pilates-barre"), ClassCataloguePageState.Thin, 1, 1, [Row(0, "Пілатес на мат")]);
        Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 20, 5);
        Page(new ClassCatalogueTarget("online", "pilates-barre"), ClassCataloguePageState.Thin, 3, 1);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "pilates-barre"));

        var note = cut.Find(".cc-thin");
        Assert.Contains("Поки що мало занять", note.TextContent, StringComparison.Ordinal);
        Assert.Equal(["/classes/kyiv", "/classes/online/pilates-barre"], note.QuerySelectorAll("a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void AThinPage_OffersNoLinkToAPageThatDoesNotExist()
    {
        Page(new ClassCatalogueTarget("kyiv", "pilates-barre"), ClassCataloguePageState.Thin, 1, 1, [Row(0)]);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "pilates-barre"));

        Assert.Empty(cut.Find(".cc-thin").QuerySelectorAll("a"));
    }

    [Fact]
    public void AnIndexableGroupPage_HasNoThinNote()
    {
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, [Row(0)]);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Empty(cut.FindAll(".cc-thin"));
    }

    [Fact]
    public void ACityPage_LeadsOnToItsGroupPages_ThroughCardsForIndexableOnesAndLinksForTheRest()
    {
        Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 30, 8, [Row(0)]);
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 23, 6);
        Page(new ClassCatalogueTarget("kyiv", "pilates-barre"), ClassCataloguePageState.Thin, 2, 1);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv"));

        Assert.Equal("Заняття у Києві", cut.Find("h1.cc-title").TextContent.Trim());
        Assert.Equal(["/classes/kyiv/yoga", "/classes/kyiv/pilates-barre"], cut.FindAll("a.cc-card, .cc-card--rest a").Select(a => a.GetAttribute("href")));
    }

    [Fact]
    public void TheIndexPage_ListsTheCitiesThatHaveAPage_WithTheirGroupsAsChips()
    {
        Page(new ClassCatalogueTarget(null, null), ClassCataloguePageState.Indexable, 51, 9);
        Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 51, 9);
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 23, 6);

        var cut = Render<CataloguePage>();

        Assert.Equal("Заняття", cut.Find("h1.cc-title").TextContent.Trim());
        Assert.Equal("/classes/kyiv", cut.Find("a.cc-card-name").GetAttribute("href"));
        Assert.Equal(["/classes/kyiv?view=week", "/classes/kyiv/yoga"], cut.FindAll("a.cc-chip").Select(c => c.GetAttribute("href")));
        Assert.Contains("Міста з’являються тут", cut.Find(".cc-foot").TextContent, StringComparison.Ordinal);
    }

    // #11449 (F6, L1) — the index reads its cities by the name on the card (Київ before Харків), not by the slug the supply happens to use (kharkiv before kyiv), and the chips of a
    // city of equal counts by the name they read (Йога before Танці), not by the order the supply listed them in.
    [Fact]
    public void TheIndexPage_ListsCitiesAndChipsByTheNameRead_NotBySlugOrSupplyOrder()
    {
        Page(new ClassCatalogueTarget(null, null), ClassCataloguePageState.Indexable, 80, 9);
        Page(new ClassCatalogueTarget("kharkiv", null), ClassCataloguePageState.Indexable, 20, 3);
        Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 60, 9);
        Page(new ClassCatalogueTarget("kyiv", "dance"), ClassCataloguePageState.Indexable, 10, 2);
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 10, 2);

        var cut = Render<CataloguePage>();

        Assert.Equal(["/classes/kyiv", "/classes/kharkiv"], cut.FindAll("a.cc-card-name").Select(a => a.GetAttribute("href")));
        Assert.Equal(["/classes/kyiv/yoga", "/classes/kyiv/dance"], cut.FindAll("a.cc-chip:not(.cc-chip--calendar)").Select(a => a.GetAttribute("href")));
    }

    // #13668 (D52-K23) — a place of the index is a cover: its photo for the cities that have one and for «Онлайн», the aura for the rest.
    [Fact]
    public void TheIndexPage_CoversEachPlace_WithItsPhotoOrTheAura()
    {
        Page(new ClassCatalogueTarget(null, null), ClassCataloguePageState.Indexable, 80, 9);
        Page(new ClassCatalogueTarget("kharkiv", null), ClassCataloguePageState.Indexable, 20, 3);
        Page(new ClassCatalogueTarget("kyiv", null), ClassCataloguePageState.Indexable, 60, 9);
        Page(new ClassCatalogueTarget("online", "yoga"), ClassCataloguePageState.Indexable, 5, 2);

        var cut = Render<CataloguePage>();

        Assert.Equal(["/img/catalogue/kyiv.jpg", "/img/catalogue/online.jpg"], cut.FindAll(".cc-hero img").Select(i => i.GetAttribute("src")));
        Assert.Equal("/classes/kharkiv", cut.Find(".cc-hero--aura a.cc-card-name").GetAttribute("href"));
    }

    [Fact]
    public void AListLongerThanASheet_ShowsSixtyRows_AndTheRestAfterTheButton()
    {
        var rows = Enumerable.Range(0, 75).Select(i => Row(i)).ToArray();
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 75, 6, rows);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Equal(60, cut.FindAll(".cc-row").Count);
        cut.Find("button.cc-more").Click();
        Assert.Equal(75, cut.FindAll(".cc-row").Count);
        Assert.Empty(cut.FindAll("button.cc-more"));
    }

    [Fact]
    public void APageThatIsNotThere_SaysSo_AndOffersTheWayHome()
    {
        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Empty(cut.FindAll("h1"));
        Assert.Equal("/", cut.Find("a.cc-link").GetAttribute("href"));
    }


    // #9976 layer 4b — seats, the trial price and the filters of the board, as links that carry one query value each.
    [Fact]
    public void ARow_SaysItsFreeSeats_AndTheFirstClassPriceOfItsSpace()
    {
        var rows = new[] { Row(0) with { FreeSeats = 4, TrialKopecks = 15_000 }, Row(30) with { FreeSeats = 0 }, Row(60) with { TrialKopecks = 0 } };
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, rows);

        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var seats = cut.FindAll(".cc-seats").Select(e => e.TextContent.Trim()).ToList();
        Assert.Equal(["4 місця", "повно"], seats);
        Assert.Equal(["перше — 150\u00A0₴", "перше — безкоштовно"], cut.FindAll(".cc-trial").Select(e => e.TextContent.Trim()));
    }

    [Fact]
    public void TheChips_AreLinksToTheSamePageWithOneQueryValue_AndAChipThatIsOnLinksBackWithoutIt()
    {
        var rows = new[] { Row(0) with { Discipline = "Hatha" }, Row(30) with { Discipline = "Vinyasa" } };
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, rows);

        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/classes/kyiv/yoga?d=Hatha");
        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        var chips = cut.FindAll("a.cc-chip").ToDictionary(a => a.TextContent.Trim(), a => a);
        Assert.Equal("/classes/kyiv/yoga?d=Vinyasa", chips["Віньяса"].GetAttribute("href"));
        Assert.Equal("/classes/kyiv/yoga", chips["Хатха"].GetAttribute("href"));
        Assert.Equal("true", chips["Хатха"].GetAttribute("aria-pressed"));
        Assert.Equal("/classes/kyiv/yoga?d=Hatha&free=1", chips["Є місця"].GetAttribute("href"));
        Assert.Single(cut.FindAll(".cc-row"));
    }

    [Fact]
    public void AFilterThatLeavesNothing_SaysSo_OffersTheNearestClass_AndAWayBack()
    {
        var rows = new[] { Row(0) with { FreeSeats = 0 } };
        Page(new ClassCatalogueTarget("kyiv", "yoga"), ClassCataloguePageState.Indexable, 12, 4, rows);

        Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().NavigateTo("/classes/kyiv/yoga?free=1");
        var cut = Render<CataloguePage>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga"));

        Assert.Empty(cut.FindAll(".cc-row"));
        Assert.Contains("За цими фільтрами занять немає", cut.Find(".cc-nothing").TextContent, StringComparison.Ordinal);
        Assert.Contains("Найближче", cut.Find(".cc-nothing-line").TextContent, StringComparison.Ordinal);
        Assert.Equal("/classes/kyiv/yoga", cut.Find("a.cc-key").GetAttribute("href"));
    }

    private sealed class FakeClient : IClassCatalogueClient
    {
        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCataloguePlaced>>([]);

        public Dictionary<ClassCatalogueTarget, ClassCataloguePageContent> Pages { get; } = [];

        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCatalogueSupply(DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, [], 0, 0, new Dictionary<string, int>(), []));

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(Pages.TryGetValue(target, out var page) ? page : new ClassCataloguePageContent(target, [], 0, 0, null));
    }

    private sealed class FakeResolver(List<ClassCatalogueResolution> pages) : IClassCatalogueResolver
    {
        public Task<ClassCatalogueResolution> ResolveAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(pages.FirstOrDefault(p => p.Target == target) ?? new ClassCatalogueResolution(target, ClassCataloguePageState.Absent, 0, 0));

        public Task<IReadOnlyList<ClassCatalogueResolution>> ResolveAllAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<ClassCatalogueResolution>>(pages);
    }
}
