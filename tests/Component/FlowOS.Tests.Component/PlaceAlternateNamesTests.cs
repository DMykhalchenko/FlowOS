using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Guides;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-412 item 6 (owner 2026-11-16, #10476) — a Russian spelling reaches the public pages only as the alternateName of a place in JSON-LD and, once, in a parenthesis in the
// text («Поділ (Подол)»), from the ONE table of the city list: never a sentence, a title or a heading, never typed by hand into a guide.
public sealed class PlaceAlternateNamesTests
{
    private static JsonCityReference RealCities()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        return JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    private static string Json(string alternates) =>
        "{ \"version\": \"v1\", \"cities\": [ { \"slug\": \"kyiv\", \"nameUk\": \"Київ\", \"locativeUk\": \"у Києві\", \"aliases\": [], \"districts\": [ { \"slug\": \"podil\", \"nameUk\": \"Поділ\", \"locativeUk\": \"на Подолі\", \"alternateNames\": " + alternates + " } ] } ] }";

    // ─── the table ───────────────────────────────────────────────────────────

    [Fact]
    public void TheCityList_NamesTheOtherNamesOfKyivAndPodil()
    {
        var cities = RealCities();

        Assert.True(cities.TryGetBySlug("kyiv", out var kyiv));
        Assert.Equal(["Киев", "Kyiv"], kyiv.AlternateNames);
        Assert.True(kyiv.TryGetDistrict("podil", out var podil));
        Assert.Equal(["Подол", "Podil"], podil.AlternateNames);
    }

    // Owner 2026-12-31: people say «Лівий берег» for the district the table calls «Лівобережна», so the spoken name is the one in the parenthesis; the Russian spelling stays in the structured data.
    [Fact]
    public void Livoberezhna_CarriesItsSpokenNameFirst_AndKeepsTheRussianSpelling()
    {
        RealCities().TryGetBySlug("kyiv", out var kyiv);
        Assert.True(kyiv.TryGetDistrict("livoberezhna", out var district));

        Assert.Equal("Лівобережна", district.NameUk);
        Assert.Equal(["Лівий берег", "Левобережная", "Livoberezhna"], district.AlternateNames);
        Assert.Equal("Лівобережна (Лівий берег)", district.WithRussianInParentheses());
    }

    [Fact]
    public void NoPlace_ListsItsUkrainianNameAgain_OrAnEmptyOrRepeatedOne()
    {
        foreach (var city in RealCities().All)
        {
            var places = new List<IHasAlternateNames> { city };
            places.AddRange(city.Districts);
            Assert.All(places, p =>
            {
                Assert.DoesNotContain(p.NameUk, p.AlternateNames);
                Assert.All(p.AlternateNames, n => Assert.False(string.IsNullOrWhiteSpace(n)));
                Assert.Equal(p.AlternateNames.Count, p.AlternateNames.Distinct(StringComparer.Ordinal).Count());
            });
        }
    }

    [Theory]
    [InlineData("[\"\"]")]
    [InlineData("[\"Поділ\"]")]
    [InlineData("[\"Подол\", \"Подол\"]")]
    public void AMistakeInTheTable_IsRefusedAtLoad(string alternates) =>
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Json(alternates)));

    [Fact]
    public void TheParenthesis_UsesTheFirstCyrillicOtherName_AndNeverALatinOne()
    {
        var cities = RealCities();
        cities.TryGetBySlug("kyiv", out var kyiv);
        kyiv.TryGetDistrict("podil", out var podil);
        kyiv.TryGetDistrict("tsentr", out var tsentr);

        Assert.Equal("Поділ (Подол)", podil.WithRussianInParentheses());
        Assert.Equal("Київ (Киев)", kyiv.WithRussianInParentheses());
        Assert.Equal("Центр", tsentr.WithRussianInParentheses());
    }

    // ─── a guide never spells it by hand ─────────────────────────────────────

    private const string Header = "---\ntitle: T\ndescription: D\nupdated: 2026-11-16\nstatus: published\n---\n";

    [Fact]
    public void ATokenInAGuide_BecomesTheNameWithTheOtherNameOnce_FromTheTable()
    {
        var cities = RealCities();
        var guide = GuideParser.Parse("g", Header + "{{district:kyiv/podil}} — район Києва.\n", (kind, path) =>
            kind == "district" && path == "kyiv/podil" && cities.TryGetBySlug("kyiv", out var c) && c.TryGetDistrict("podil", out var d) ? d.WithRussianInParentheses() : null);

        var paragraph = Assert.IsType<GuideParagraph>(Assert.Single(guide.Blocks));
        Assert.Equal("Поділ (Подол) — район Києва.", string.Concat(paragraph.Inlines.Select(i => i.Text)));
        Assert.DoesNotContain("(Подол)", guide.Title + guide.Description + guide.Kicker);
    }

    [Fact]
    public void AnUnknownPlaceToken_IsAFindingNotASilentGap()
    {
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", Header + "{{district:kyiv/nowhere}}\n", (_, _) => null));
        Assert.Throws<FormatException>(() => GuideParser.Parse("g", Header + "{{district:kyiv/podil}}\n"));
    }

    [Fact]
    public void ThePublishedGuide_CarriesTheOtherNameOnce_AndNoRussianSentence()
    {
        var catalogue = new EmbeddedGuideCatalogue(typeof(EmbeddedGuideCatalogue).Assembly, RealCities());

        var guide = catalogue.Find("yoga-na-podoli")!;

        var text = string.Join('\n', guide.Blocks.OfType<GuideParagraph>().Select(p => string.Concat(p.Inlines.Select(i => i.Text))));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(text, "Подол\\)"));
        Assert.Contains("Поділ (Подол) — один із найзручніших районів Києва", text);
        Assert.DoesNotContain("(Подол)", guide.Title);
        Assert.DoesNotContain("(Подол)", guide.Description);
    }

    // ─── JSON-LD: alternateName, name stays Ukrainian ────────────────────────

    [Fact]
    public void TheBreadcrumbs_CarryTheOtherNamesOfTheCityAndTheDistrict_AndKeepTheUkrainianName()
    {
        var cities = RealCities();
        var catalogue = JsonCatalogueReader.FromJson("""
            { "version": "v4", "directions": [ { "key": "movement-body", "nameUk": "Рух", "nameEn": "Movement", "families": [
              { "key": "yoga", "nameUk": "Йога", "nameEn": "Yoga", "classesOfUk": "з йоги" } ] } ],
              "disciplines": [ { "name": "Vinyasa", "element": "Wood", "nameUk": "Віньяса", "nameEn": "Vinyasa", "direction": "movement-body", "family": "yoga" } ] }
            """);
        var text = new ClassCatalogueText(
            new TestLocalizer(), System.Globalization.CultureInfo.GetCultureInfo("uk"), cities, catalogue);

        using var doc = JsonDocument.Parse(ClassCatalogueJsonLd.Breadcrumbs(new ClassCatalogueTarget("kyiv", "yoga", "podil"), "https://flowos.test", text, cities, "Заняття", "Каталог"));
        var elements = doc.RootElement.GetProperty("itemListElement").EnumerateArray().ToList();

        var city = elements.Single(e => e.GetProperty("name").GetString() == "Київ");
        Assert.Equal(["Киев", "Kyiv"], city.GetProperty("alternateName").EnumerateArray().Select(x => x.GetString()));
        var district = elements.Single(e => e.GetProperty("name").GetString() == "Поділ");
        Assert.Equal(["Подол", "Podil"], district.GetProperty("alternateName").EnumerateArray().Select(x => x.GetString()));
        Assert.All(elements.Where(e => e.GetProperty("name").GetString() is "Каталог" or "Заняття"), e => Assert.False(e.TryGetProperty("alternateName", out _)));
    }

    private sealed class TestLocalizer : Microsoft.Extensions.Localization.IStringLocalizer<FlowOS.Web.Localization.PublicResource>
    {
        public Microsoft.Extensions.Localization.LocalizedString this[string name] => new(name, name);

        public Microsoft.Extensions.Localization.LocalizedString this[string name, params object[] arguments] => new(name, name);

        public IEnumerable<Microsoft.Extensions.Localization.LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
