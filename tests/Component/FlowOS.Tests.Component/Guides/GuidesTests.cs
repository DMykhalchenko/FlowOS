// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Reflection;
using System.Text.Json.Nodes;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Guides;
using FlowOS.Web.SEO;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component.Guides;

// #10319 (boards Guide, DeskGuide, Guides, DeskGuides) — the guide file format, the embedded catalogue, the page, the block of nearest classes and the FAQ markup.
public sealed class GuidesTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 10, 0, 0, TimeSpan.Zero);
    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public GuidesTests() => CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private static readonly JsonCityReference KyivWithPodil = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [], "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі", "alternateNames": ["Подол"] } ] } ] }""");

    private const string Header = "---\ntitle: T\ndescription: D\nupdated: 2026-11-13\nstatus: published\n---\n";

    [Fact]
    public void TheOwnersFirstGuide_Parses_AsPublished_WithItsTableItsBlockAndFourQuestions()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "yoga-na-podoli.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("yoga-na-podoli", reader.ReadToEnd(), (_, _) => "Поділ (Подол)");

        Assert.True(guide.Published);
        Assert.Equal(5, guide.Faq.Count);
        Assert.Equal("Скільки коштує перше заняття з йоги на Подолі?", guide.Faq[0].Question);
        Assert.Single(guide.Blocks.OfType<GuideTable>());
        var blocks = guide.Blocks.OfType<GuideClassesBlock>().ToList();
        Assert.Equal(2, blocks.Count);
        Assert.Equal([("kyiv", "yoga", "podil", "syntez", 4), ("kyiv", "pilates-barre", "podil", "syntez", 4)],
            blocks.Select(x => (x.City, x.Group, x.District, x.Space, x.Limit)).ToArray());
        Assert.Equal("g1-guest-books", Assert.Single(guide.Blocks.OfType<GuideVideoBlock>()).Clip);
        Assert.Equal(GuideAudience.Learners, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        var catalogue = new EmbeddedGuideCatalogue(assembly, KyivWithPodil);
        Assert.Empty(catalogue.Failed);
        Assert.Equal(("kyiv", "Київ"), (catalogue.Find("yoga-na-podoli")!.CitySlug, catalogue.Find("yoga-na-podoli")!.CityName));   // #12036: the row's city comes from the table
    }

    // #12023 — the first guide for space owners: published by the owner after a fact check (03.12), three how-to clips in the order of the work, four questions, and the spaces' card.
    [Fact]
    public void TheRentalGuide_IsPublished_WithThreeClipsFourQuestionsAndTheSpacesCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "orenda-zalu-pohodynno-kyiv.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("orenda-zalu-pohodynno-kyiv", reader.ReadToEnd());

        Assert.True(guide.Published);
        Assert.Equal(["h1-add-space", "h2-rental-rules", "h2-confirm-request"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(4, guide.Faq.Count);
        Assert.Equal(GuideAudience.Spaces, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("orenda-zalu-pohodynno-kyiv"));
    }

    // #12027 — the guide for teachers: published by the owner after a fact check (03.12), four how-to clips in the order of the work, four questions, and the teachers' card.
    [Fact]
    public void TheTeachersGuide_IsPublished_WithFourClipsFourQuestionsAndTheTeachersCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "zapys-na-hrupovi-zanyattya-dlya-vykladacha.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("zapys-na-hrupovi-zanyattya-dlya-vykladacha", reader.ReadToEnd());

        Assert.True(guide.Published);
        Assert.Equal(["t2-create-class", "t2-share-class", "t3-create-series", "t6-invite-student"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(4, guide.Faq.Count);
        Assert.Equal(GuideAudience.Teachers, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("zapys-na-hrupovi-zanyattya-dlya-vykladacha"));
    }

    [Fact]
    public void TheStudioGuide_IsPublished_WithThreeClipsFourQuestionsAndTheSpacesCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "abonementy-i-kasa-studiyi.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("abonementy-i-kasa-studiyi", reader.ReadToEnd());

        Assert.True(guide.Published);
        Assert.Equal(["h3-sell-membership", "h3-record-payment", "h4-add-instructor"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(4, guide.Faq.Count);
        Assert.Equal(GuideAudience.Spaces, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("abonementy-i-kasa-studiyi"));
    }

    // #13871 — the guide that answers «програма для йога-студії».
    [Fact]
    public void TheStudioSoftwareGuide_IsPublished_WithItsTableTwoClipsFourQuestionsAndTheSpacesCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "prohrama-dlya-yoga-studiyi.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("prohrama-dlya-yoga-studiyi", reader.ReadToEnd());

        Assert.True(guide.Published);
        Assert.Single(guide.Blocks.OfType<GuideTable>());
        Assert.Equal(["t3-create-series", "h3-sell-membership"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(4, guide.Faq.Count);
        Assert.Equal(GuideAudience.Spaces, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("prohrama-dlya-yoga-studiyi"));
    }

    [Fact]
    public void TheStudentGuide_IsPublished_WithItsClipFourQuestionsAndTheLearnersCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "yak-zapysatysya-na-zanyattya.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("yak-zapysatysya-na-zanyattya", reader.ReadToEnd());

        Assert.True(guide.Published);
        Assert.Equal(["s1-student-books"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(4, guide.Faq.Count);
        Assert.Equal(GuideAudience.Learners, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("yak-zapysatysya-na-zanyattya"));
    }

    // #13906 — the second guide about one district: published by the owner on 31.12; the spoken name of the district stands in its text, never in its title.
    [Fact]
    public void ThePilatesGuide_IsPublished_WithItsClassesItsClipFiveQuestionsAndTheLearnersCard()
    {
        var assembly = typeof(EmbeddedGuideCatalogue).Assembly;
        using var stream = assembly.GetManifestResourceStream(EmbeddedGuideCatalogue.ResourcePrefix + "pilates-na-podoli.md")!;
        using var reader = new StreamReader(stream);

        var guide = GuideParser.Parse("pilates-na-podoli", reader.ReadToEnd(), (_, _) => "Поділ (Подол)");

        Assert.True(guide.Published);
        Assert.Equal([("kyiv", "pilates-barre", "podil")], guide.Blocks.OfType<GuideClassesBlock>().Select(b => (b.City, b.Group, b.District!)));
        Assert.Equal(["g1-guest-books"], guide.Blocks.OfType<GuideVideoBlock>().Select(v => v.Clip));
        Assert.Equal(5, guide.Faq.Count);
        Assert.Equal(GuideAudience.Learners, Assert.Single(guide.Blocks.OfType<GuideCallBlock>()).Audience);
        Assert.DoesNotContain("Подол)", guide.Title, StringComparison.Ordinal);
        Assert.NotNull(new EmbeddedGuideCatalogue(assembly, KyivWithPodil).Find("pilates-na-podoli"));
    }

    [Fact]
    public void ThePublishedGuide_IsServed_ByTheCatalogue()
    {
        var catalogue = new EmbeddedGuideCatalogue(typeof(EmbeddedGuideCatalogue).Assembly, KyivWithPodil);

        Assert.NotNull(catalogue.Find("yoga-na-podoli"));
        Assert.Contains(catalogue.All, g => g.Slug == "yoga-na-podoli");
    }

    [Fact]
    public void ADraftFile_IsParsed_ButNotPublished() =>
        Assert.False(GuideParser.Parse("g", Header.Replace("status: published", "status: draft")).Published);

    [Fact]
    public void TheBody_IsASmallMarkdown_HeadingsListsBoldAndLinks_AndAFaqHeadingOpensTheQuestions()
    {
        var guide = GuideParser.Parse("g", Header + "Text **bold** and [a link](/classes/kyiv/yoga).\n\n- one\n- two\n\n## Q {faq}\n\n### Why?\n\nBecause.\n");

        var paragraph = Assert.IsType<GuideParagraph>(guide.Blocks[0]);
        Assert.Equal(["Text ", "bold", " and ", "a link", "."], paragraph.Inlines.Select(i => i.Text));
        Assert.True(paragraph.Inlines[1].Bold);
        Assert.Equal("/classes/kyiv/yoga", paragraph.Inlines[3].Href);
        Assert.Equal(2, Assert.IsType<GuideList>(guide.Blocks[1]).Items.Count);
        Assert.True(Assert.IsType<GuideHeading>(guide.Blocks[2]).IsFaq);
        Assert.Equal(new GuideFaqItem("Why?", "Because."), Assert.Single(guide.Faq));
    }

    [Theory]
    [InlineData("[x](javascript:alert(1))")]
    [InlineData("[x](//evil.example)")]
    [InlineData("[x](http://plain.example)")]
    [InlineData("<script>x</script>\n:::classes group=yoga")]
    [InlineData(":::classes city=kyiv")]
    [InlineData(":::classes city=kyiv group=yoga limit=99")]
    [InlineData(":::classes city=kyiv group=yoga colour=red")]
    [InlineData("## Q {faq}\n\n### No answer?\n")]
    public void ABrokenBody_IsRefused_NotHalfRead(string body) =>
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", Header + body));

    [Fact]
    public void TheFrontmatter_NeedsATitleADescriptionAndADate_AndAStatusThatIsKnown()
    {
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", "---\ndescription: D\nupdated: 2026-11-13\n---\n"));
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", "---\ntitle: T\ndescription: D\nupdated: 13.11.2026\n---\n"));
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", "---\ntitle: T\ndescription: D\nupdated: 2026-11-13\nstatus: live\n---\n"));
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", "no frontmatter"));
    }

    [Fact]
    public void FaqMarkup_IsOneQuestionPerItem_WithItsAnswerAsPlainText()
    {
        var json = JsonNode.Parse(JsonLdSchemas.FaqPage([("Q1?", "A1."), ("Q2?", "A2.")]))!;

        Assert.Equal("FAQPage", (string?)json["@type"]);
        var items = json["mainEntity"]!.AsArray();
        Assert.Equal(2, items.Count);
        Assert.Equal("Question", (string?)items[0]!["@type"]);
        Assert.Equal("Q1?", (string?)items[0]!["name"]);
        Assert.Equal("A1.", (string?)items[0]!["acceptedAnswer"]!["text"]);
    }

    private sealed class Catalogue(params Guide[] guides) : IGuideCatalogue
    {
        public IReadOnlyList<Guide> All => guides;

        public IReadOnlyList<string> Failed => [];

        public Guide? Find(string slug) => guides.FirstOrDefault(g => g.Slug == slug);
    }

    private static Guide Sample(string slug = "yoga", bool faq = true) =>
        GuideParser.Parse(slug, Header.Replace("title: T", "title: Йога на Подолі") + "Lead text.\n\n## Таблиця\n\n| A | B |\n| --- | --- |\n| [x](/s/syntez) | 300 ₴ |\n"
            + (faq ? "\n## Часті запитання {faq}\n\n### Скільки?\n\nВід 300 ₴.\n" : string.Empty));

    [Fact]
    public void ThePage_DrawsTheTitleTheCrumbsTheBlocksAndLinksOnlyTheSafeWay()
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(Sample()));

        var cut = Render<GuidePage>(p => p.Add(c => c.Slug, "yoga"));

        Assert.Equal("Йога на Подолі", cut.Find("h1.gd-title").TextContent);
        Assert.Equal(["Головна", "Гіди"], cut.FindAll(".gd-crumbs a").Select(a => a.TextContent));
        Assert.Equal("Таблиця", cut.Find("h2.gd-h2").TextContent);
        Assert.Equal(["/s/syntez"], cut.FindAll(".gd-table a").Select(a => a.GetAttribute("href")));
        Assert.Equal(["A", "B"], cut.FindAll(".gd-table td").Select(td => td.GetAttribute("data-label")));
        Assert.Contains("Оновлено 13 лист. 2026", cut.Find(".gd-meta").TextContent);
    }

    [Fact]
    public void TheIndex_SaysHowManyGuidesThereAre_AndLinksEach()
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(Sample("a"), Sample("b")));

        var cut = Render<GuidesPage>();

        Assert.Equal("Гіди", cut.Find("h1.gx-title").TextContent);
        Assert.Contains("— 2 статті.", cut.Find(".gx-fact").TextContent);
        Assert.Equal(["/guides/a", "/guides/b"], cut.FindAll(".gx-row").Select(a => a.GetAttribute("href")));
        Assert.Equal("/help", cut.Find(".gx-cross a").GetAttribute("href"));
    }

    // #12036 (boards Guides / DeskGuides via PR #12035, D52-X56): two shelves by the guide's role card, the role word only on the mixed shelf, the city from the table.
    private static Guide ForAudience(string slug, string? cta, string? city = null, string updated = "2026-12-03") =>
        GuideParser.Parse(slug, Header.Replace("updated: 2026-11-13", "updated: " + updated)
            + "Lead.\n" + (cta is null ? "" : $"\n:::cta {cta}\nH\nT\n:::\n")) with
        { CityName = city };

    [Fact]
    public void TheIndex_PutsLearnersGuidesOnTheirShelf_AndTeachersAndSpacesOnTheMixedOne_EachEndingInItsKey()
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(
            ForAudience("podil", "learners", city: "Київ"), ForAudience("rent", "spaces", city: "Київ"), ForAudience("teach", "teachers"), ForAudience("book", null)));

        var cut = Render<GuidesPage>();

        var shelves = cut.FindAll("section.gx-shelf");
        Assert.Equal(["Учням", "Викладачам і просторам"], shelves.Select(s => s.QuerySelector("h2")!.TextContent));
        Assert.Equal(["/guides/podil", "/guides/book"], shelves[0].QuerySelectorAll(".gx-row").Select(a => a.GetAttribute("href")));
        Assert.Equal(["/guides/rent", "/guides/teach"], shelves[1].QuerySelectorAll(".gx-row").Select(a => a.GetAttribute("href")));

        Assert.Equal(["Київ · оновлено 3 груд. 2026", "оновлено 3 груд. 2026"], shelves[0].QuerySelectorAll(".gx-meta").Select(m => m.TextContent));
        Assert.Equal(["Просторам · Київ · оновлено 3 груд. 2026", "Викладачам · оновлено 3 груд. 2026"], shelves[1].QuerySelectorAll(".gx-meta").Select(m => m.TextContent));

        var keys = shelves.Select(s => s.QuerySelector("a.gx-key")!).ToList();
        Assert.Equal(["Знайти заняття", "Почати безкоштовно"], keys.Select(k => k.TextContent));
        Assert.Equal(["/practitioners?intent=learn", "/account/sign-in?intent=teach"], keys.Select(k => k.GetAttribute("href")));
        Assert.Equal(["find_class", "start_free"], keys.Select(k => k.GetAttribute("data-track-click-cta")));
        Assert.All(keys, k => Assert.Equal(("cta_click", "guides"), (k.GetAttribute("data-track-click"), k.GetAttribute("data-track-click-guide"))));
    }

    [Fact]
    public void AShelfWithNoPublishedGuide_IsNotDrawn_AndTheFactCountsOnlyWhatIsListed()
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(ForAudience("podil", "learners")));

        var cut = Render<GuidesPage>();

        Assert.Equal(["Учням"], cut.FindAll("section.gx-shelf h2").Select(h => h.TextContent));
        Assert.Equal(["Знайти заняття"], cut.FindAll("a.gx-key").Select(k => k.TextContent));
        Assert.DoesNotContain("Почати безкоштовно", cut.Markup);
        Assert.Contains("— 1 стаття.", cut.Find(".gx-fact").TextContent);
    }

    [Fact]
    public void TheMixedShelfAlone_IsDrawnWithoutTheLearnersShelf()
    {
        Services.AddSingleton<IGuideCatalogue>(new Catalogue(ForAudience("teach", "teachers")));

        var cut = Render<GuidesPage>();

        Assert.Equal(["Викладачам і просторам"], cut.FindAll("section.gx-shelf h2").Select(h => h.TextContent));
        Assert.Equal(["/account/sign-in?intent=teach"], cut.FindAll("a.gx-key").Select(k => k.GetAttribute("href")));
    }

    [Fact]
    public void TheCityKey_IsReadAsASlug_ResolvedByTheCatalogue_AndABadOneFailsTheParse()
    {
        var guide = GuideParser.Parse("x", Header.Replace("status: published", "status: published\ncity: kyiv") + "Lead.\n");
        Assert.Equal("kyiv", guide.CitySlug);
        Assert.Null(guide.CityName);

        Assert.Throws<FormatException>(() => GuideParser.Parse("x", Header.Replace("status: published", "status: published\ncity: Kyiv/x") + "Lead.\n"));
    }

    private sealed class Links(bool exists) : IClassCatalogueLinks
    {
        public Task<ClassCatalogueLink?> ForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> GuideForSpaceAsync(string spaceSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForTeacherAsync(string teacherSlug, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<ClassCatalogueLink?> ForDirectionAsync(string directionKey, CancellationToken cancellationToken) => Task.FromResult<ClassCatalogueLink?>(null);

        public Task<string?> CityPathAsync(string city, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

        public Task<bool> CatalogueExistsAsync(CancellationToken cancellationToken) => Task.FromResult(exists);
    }

    private sealed class Catalog(IReadOnlyList<ClassCatalogueRow> rows) : IClassCatalogueClient
    {
        public Task<ClassCatalogueSupply> GetSupplyAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<ClassCataloguePlaced>> GetPlacedAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<ClassCataloguePageContent> GetPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
            Task.FromResult(new ClassCataloguePageContent(target, rows, 0, 0, null));
    }

    private static ClassCatalogueRow Row(int day, string title, string space = "syntez", long? price = 30_000) =>
        new(Guid.NewGuid(), Now.AddDays(day), Now.AddDays(day).AddHours(1), title, "yoga", "Ольга Русіна", space, "Синтез", null, price, false, FreeSeats: 5);

    private IRenderedComponent<GuideClasses> Block(bool catalogueExists, int limit, string? space, params ClassCatalogueRow[] rows)
    {
        Services.AddSingleton<ICityReference>(JsonCityReference.FromJson("""{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] } ] }"""));
        Services.AddSingleton<ICatalogueReader>(JsonCatalogueReader.FromJson("""
            { "version": "v4",
              "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [ { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
              "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
            """));
        Services.AddSingleton<IClassCatalogueLinks>(new Links(catalogueExists));
        Services.AddSingleton<IClassCatalogueClient>(new Catalog(rows));
        return Render<GuideClasses>(p => p.Add(c => c.City, "kyiv").Add(c => c.Group, "yoga").Add(c => c.District, "podil").Add(c => c.Space, space).Add(c => c.Limit, limit));
    }

    [Fact]
    public void TheBlock_ShowsTheNextClassesInTimeOrder_UpToTheLimit_EachALinkToBookIt()
    {
        var cut = Block(true, 2, null, Row(3, "Третя"), Row(1, "Перша"), Row(2, "Друга"));

        Assert.Equal(["Перша", "Друга"], cut.FindAll(".gc-title").Select(t => t.TextContent));
        Assert.StartsWith("/s/syntez/book/", cut.FindAll(".gc-row")[0].GetAttribute("href"), StringComparison.Ordinal);
        Assert.Contains("Ольга Русіна", cut.Find(".gc-sub").TextContent);
        Assert.Contains("300", cut.Find(".gc-price").TextContent);
        Assert.Equal("/classes/kyiv/yoga/podil", cut.Find(".gc-all").GetAttribute("href"));
    }

    [Fact]
    public void TheBlock_KeepsToTheSpaceItNames_AndItsLastLinkGoesToThatSpace()
    {
        var cut = Block(true, 4, "syntez", Row(1, "Своя"), Row(2, "Чужа", space: "other"));

        Assert.Equal(["Своя"], cut.FindAll(".gc-title").Select(t => t.TextContent));
        Assert.Equal("/s/syntez/classes", cut.Find(".gc-all").GetAttribute("href"));
    }

    [Fact]
    public void TheBlock_DrawsNothing_WithNoClass_OrWhileTheCatalogueIsOff()
    {
        Assert.Empty(Block(true, 4, null).Markup.Trim());
    }

    [Fact]
    public void TheBlock_DrawsNothing_WhileTheCatalogueIsOff()
    {
        Assert.Empty(Block(false, 4, null, Row(1, "Перша")).Markup.Trim());
    }
}
