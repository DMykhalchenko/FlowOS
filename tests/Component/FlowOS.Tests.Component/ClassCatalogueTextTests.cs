// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Tests.Component;

// #9976 layer 4 — the title, the h1 and the opening sentence are built from data by the templates of the baseline §4.5: a clause with no number is dropped, the count nouns take their
// Ukrainian forms, and the prices and times are set with a no-break space.
public sealed class ClassCatalogueTextTests : FlowOSTestContext
{
    private static readonly CultureInfo Uk = new("uk");
    private static readonly DateTimeOffset Today = new(2026, 11, 10, 0, 0, 0, TimeSpan.FromHours(2));

    private static readonly JsonCityReference Cities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] },
          { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }
        """);

    private static readonly JsonCatalogueReader Catalogue = JsonCatalogueReader.FromJson("""
        { "version": "v4",
          "directions": [
            { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
                { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" },
                { "key": "pilates-barre", "nameUk": "Пілатес", "nameEn": "Pilates", "classesOfUk": "з пілатесу" } ] } ],
          "disciplines": [
            { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
        """);

    private readonly CultureInfo _before = CultureInfo.CurrentUICulture;

    public ClassCatalogueTextTests() => CultureInfo.CurrentUICulture = Uk;

    protected override void Dispose(bool disposing)
    {
        CultureInfo.CurrentUICulture = _before;
        base.Dispose(disposing);
    }

    private ClassCatalogueText Text() => new(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), Uk, Cities, Catalogue);

    private static ClassCatalogueRow Row(int hour, string? space = "Простір Дихання", string day = "2026-11-10") =>
        new(Guid.NewGuid(), DateTimeOffset.Parse(day + "T00:00:00Z").AddHours(hour), DateTimeOffset.Parse(day + "T00:00:00Z").AddHours(hour + 1), "Клас", "yoga", "Марія", "space", space, null, 35_000, false);

    private static ClassCataloguePageContent Page(ClassCatalogueTarget t, int rows, int teachers, int spaces, long? min, params ClassCatalogueRow[] first) =>
        new(t, [.. first, .. Enumerable.Range(0, Math.Max(0, rows - first.Length)).Select(i => Row(20 + i % 3))], teachers, spaces, min);

    private static DateTimeOffset Kyiv(DateTimeOffset utc) => utc.ToOffset(TimeSpan.FromHours(2));

    [Theory]
    [InlineData("kyiv", "yoga", "Йога у Києві")]
    [InlineData("kyiv", null, "Заняття у Києві")]
    [InlineData("online", "yoga", "Онлайн-йога")]
    [InlineData(null, null, "Заняття")]
    public void TheHeading_IsTheGroupAndTheCityInTheLocative(string? city, string? group, string expected) =>
        Assert.Equal(expected, Text().Heading(new ClassCatalogueTarget(city, group)));

    [Fact]
    public void TheTitle_CarriesTheCountOfClassesInItsUkrainianForm()
    {
        var kyivYoga = new ClassCatalogueTarget("kyiv", "yoga");

        Assert.Equal("Йога у Києві: 23 заняття на два тижні — FlowOS", Text().Title(kyivYoga, 23));
        Assert.Equal("Йога у Києві: 25 занять на два тижні — FlowOS", Text().Title(kyivYoga, 25));
        Assert.Equal("Йога у Києві: 1 заняття на два тижні — FlowOS", Text().Title(kyivYoga, 1));
    }

    [Fact]
    public void TheOpening_FollowsTheTemplate_WithTheNearestClassSpacedSoItNeverSplits()
    {
        var page = Page(new ClassCatalogueTarget("kyiv", "yoga"), 23, 6, 3, 20_000, Row(17));

        var text = Text().Opening(page, Today, Kyiv);

        Assert.Equal("23 заняття з йоги у Києві на найближчі 14 днів: 6 викладачів, 3 простори, від 200 ₴. Найближче — сьогодні, 19:00, Простір Дихання.", text);
    }

    [Fact]
    public void TheOpening_DropsAClauseWithNoNumber_AndNamesTheDayWhenItIsNeitherTodayNorTomorrow()
    {
        var page = Page(new ClassCatalogueTarget("kyiv", "yoga"), 2, 1, 0, null, Row(16, space: null, day: "2026-11-12"));

        var text = Text().Opening(page, Today, Kyiv);

        Assert.Equal("2 заняття з йоги у Києві на найближчі 14 днів: 1 викладач. Найближче — четвер, 18:00.", text);
    }

    [Fact]
    public void AnOnlinePage_SaysOnlineClasses_AndHasNoCityAndNoSpaces()
    {
        var page = Page(new ClassCatalogueTarget("online", "yoga"), 9, 3, 0, 15_000, Row(18, space: null));

        var text = Text().Opening(page, Today, Kyiv);

        Assert.StartsWith("9 онлайн-занять з йоги на найближчі 14 днів: 3 викладачі, від 150 ₴.", text);
        Assert.DoesNotContain("Києві", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheRootOpening_NamesTheCitiesThatHaveAPage_ThenOnline() =>
        Assert.Equal("68 занять на найближчі 14 днів: у Києві й онлайн.", Text().RootOpening(68, ["kyiv"], hasOnline: true));

    [Fact]
    public void TheRootOpening_WithNoOnlinePage_NamesTheCitiesAlone() =>
        Assert.Equal("51 заняття на найближчі 14 днів: у Києві, у Львові.", Text().RootOpening(51, ["kyiv", "lviv"], hasOnline: false));
    // #12647 — an English page names the place and the discipline in English, whatever the stored Ukrainian locative says.
    private static readonly JsonCityReference EnglishCities = JsonCityReference.FromJson("""
        { "version": "v1", "cities": [
          { "slug": "kyiv", "nameUk": "Київ", "nameEn": "Kyiv", "locativeUk": "у Києві", "aliases": [],
            "districts": [ { "slug": "podil", "nameUk": "Поділ", "nameEn": "Podil", "locativeUk": "на Подолі", "alternateNames": ["Подол"] } ] } ] }
        """);

    private ClassCatalogueText EnglishText()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        return new ClassCatalogueText(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), new CultureInfo("en"), EnglishCities, Catalogue);
    }

    [Fact]
    public void AnEnglishPage_HasNoUkrainianInItsTitleHeadingOrDescription()
    {
        var text = EnglishText();
        var kyivYoga = new ClassCatalogueTarget("kyiv", "yoga");
        var podilYoga = new ClassCatalogueTarget("kyiv", "yoga", "podil");

        Assert.Equal("Classes in Kyiv: 47 classes in the next two weeks — FlowOS", text.Title(new ClassCatalogueTarget("kyiv", null), 47));
        Assert.Equal("Yoga in Kyiv", text.Heading(kyivYoga));
        Assert.Equal("Yoga in Podil: 34 classes in the next two weeks — FlowOS", text.Title(podilYoga, 34));
        Assert.Equal("Podil", text.DistrictCrumb("kyiv", "podil"));
        Assert.Equal("Online yoga", text.Heading(new ClassCatalogueTarget("online", "yoga")));

        var opening = text.Opening(Page(podilYoga, 34, 6, 3, 20_000, Row(17, space: null)), Today, Kyiv);
        Assert.StartsWith("34 classes of yoga in Podil in the next 14 days", opening, StringComparison.Ordinal);
        Assert.DoesNotContain(opening, c => c is >= '\u0400' and <= '\u04FF');
    }

    [Fact]
    public void ACityWithoutAnEnglishName_FallsBackToItsUkrainianOne_NeverToABlank()
    {
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        Assert.Equal("Classes in Львів", new ClassCatalogueText(Services.GetRequiredService<IStringLocalizer<PublicResource>>(), new CultureInfo("en"), Cities, Catalogue)
            .Heading(new ClassCatalogueTarget("lviv", null)));
    }

    [Fact]
    public void EveryCityAndDistrictOfTheShippedList_HasAnEnglishName()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        var shipped = JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));

        Assert.All(shipped.All, c =>
        {
            Assert.False(string.IsNullOrWhiteSpace(c.NameEn), c.Slug);
            Assert.All(c.Districts, d => Assert.False(string.IsNullOrWhiteSpace(d.NameEn), c.Slug + "/" + d.Slug));
        });
    }
}
