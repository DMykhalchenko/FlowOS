// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application.Catalogue;

// #9976 — the cities that have a class-catalogue page. Tenant.AddressLocality is free text from a geocoder, so a locality is
// matched against a name or an alias, whole; one that matches nothing has no page (§4.1).
public sealed class JsonCityReferenceTests
{
    private static JsonCityReference Shipped()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "config", "catalogues", "cities.json")))
            dir = Path.GetDirectoryName(dir);
        Assert.NotNull(dir);
        return JsonCityReference.FromJson(File.ReadAllText(Path.Combine(dir!, "config", "catalogues", "cities.json")));
    }

    [Theory]
    [InlineData("Київ")]
    [InlineData("київ")]
    [InlineData("  КИЇВ  ")]
    [InlineData("м. Київ")]
    [InlineData("м.Київ")]
    [InlineData("місто Київ")]
    [InlineData("Київ, Україна")]
    [InlineData("Kyiv")]
    [InlineData("Kiev")]
    [InlineData("Киев")]
    public void EverySpellingOfAGeocoder_ResolvesToTheCity(string locality)
    {
        Assert.True(Shipped().TryResolveLocality(locality, out var city), locality);
        Assert.Equal("kyiv", city.Slug);
        Assert.Equal("у Києві", city.LocativeUk);
    }

    [Theory]
    [InlineData("Київська область")]
    [InlineData("Новий Київ")]
    [InlineData("Vyshhorod")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void ALocalityThatIsNotACityOfTheList_ResolvesToNothing_NotByPrefixAndNotByGuess(string? locality) =>
        Assert.False(Shipped().TryResolveLocality(locality, out _));

    [Fact]
    public void AHyphenatedCity_ResolvesThroughItsApostropheAndDashVariants()
    {
        Assert.True(Shipped().TryResolveLocality("Івано–Франківськ", out var city));
        Assert.Equal("ivano-frankivsk", city.Slug);
    }

    [Fact]
    public void TheShippedList_HasUniqueSlugs_TheOnlineSlugIsNotACity_AndEachCityHasItsLocative()
    {
        var cities = Shipped().All;

        Assert.Equal(cities.Count, cities.Select(c => c.Slug).Distinct().Count());
        Assert.DoesNotContain(cities, c => c.Slug == ICityReference.OnlineSlug);
        Assert.All(cities, c => Assert.False(string.IsNullOrWhiteSpace(c.LocativeUk)));
        Assert.True(Shipped().TryGetBySlug("lviv", out var lviv));
        Assert.Equal("у Львові", lviv.LocativeUk);
        Assert.False(Shipped().TryGetBySlug("online", out _));
    }

    private static string Doc(string cities) => $$"""{ "version": "v1", "cities": [ {{cities}} ] }""";

    [Fact]
    public void AMalformedDocument_IsRefusedAtLoad()
    {
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc("""{ "slug": "online", "nameUk": "Онлайн", "locativeUk": "онлайн" }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc("""{ "slug": "Київ", "nameUk": "Київ", "locativeUk": "у Києві" }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc("""{ "slug": "kyiv", "nameUk": "Київ", "locativeUk": " " }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc(
            """{ "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві" }, { "slug": "kyiv", "nameUk": "Київ2", "locativeUk": "у Києві" }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc("")));
    }

    [Fact]
    public void TheShippedKyivList_HasPodil_WithItsLocative_AndEveryDistrictKeyIsUniqueAndShaped()
    {
        Assert.True(Shipped().TryGetBySlug("kyiv", out var kyiv));
        Assert.True(kyiv.TryGetDistrict("podil", out var podil));
        Assert.Equal("Поділ", podil.NameUk);
        Assert.Equal("на Подолі", podil.LocativeUk);
        Assert.Equal(kyiv.Districts.Count, kyiv.Districts.Select(d => d.Slug).Distinct().Count());
        Assert.False(kyiv.TryGetDistrict("plоske", out _));
        Assert.False(kyiv.TryGetDistrict(null, out _));
        Assert.True(Shipped().TryGetBySlug("lviv", out var lviv));
        Assert.Empty(lviv.Districts);
    }

    // Owner 2026-12-31 (#13955): the ten of the board plus fifteen. A slug is stored on a space and in a request, so it is written here to be changed on purpose only.
    [Theory]
    [InlineData("vynohradar", "Виноградар", "на Виноградарі")]
    [InlineData("kurenivka", "Куренівка", "на Куренівці")]
    [InlineData("syrets", "Сирець", "на Сирці")]
    [InlineData("nyvky", "Нивки", "на Нивках")]
    [InlineData("shuliavka", "Шулявка", "на Шулявці")]
    [InlineData("vidradnyi", "Відрадний", "на Відрадному")]
    [InlineData("borshchahivka", "Борщагівка", "на Борщагівці")]
    [InlineData("teremky", "Теремки", "на Теремках")]
    [InlineData("demiivka", "Деміївка", "на Деміївці")]
    [InlineData("troieshchyna", "Троєщина", "на Троєщині")]
    [InlineData("darnytsia", "Дарниця", "на Дарниці")]
    [InlineData("osokorky", "Осокорки", "на Осокорках")]
    [InlineData("kharkivskyi-masyv", "Харківський масив", "на Харківському масиві")]
    [InlineData("berezniaky", "Березняки", "на Березняках")]
    [InlineData("rusanivka", "Русанівка", "на Русанівці")]
    public void TheShippedKyivList_HasTheDistrictsTheOwnerAdded(string slug, string nameUk, string locativeUk)
    {
        Assert.True(Shipped().TryGetBySlug("kyiv", out var kyiv));
        Assert.Equal(25, kyiv.Districts.Count);
        Assert.True(kyiv.TryGetDistrict(slug, out var district));
        Assert.Equal(nameUk, district.NameUk);
        Assert.Equal(locativeUk, district.LocativeUk);
        Assert.False(string.IsNullOrWhiteSpace(district.NameEn));
    }

    [Fact]
    public void AMalformedDistrict_IsRefusedAtLoad()
    {
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc(
            """{ "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "districts": [ { "slug": "Поділ", "nameUk": "Поділ", "locativeUk": "на Подолі" } ] }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc(
            """{ "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": " " } ] }""")));
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc(
            """{ "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "districts": [ { "slug": "podil", "nameUk": "Поділ", "locativeUk": "на Подолі" }, { "slug": "podil", "nameUk": "Поділ2", "locativeUk": "на Подолі" } ] }""")));
    }

    [Fact]
    public void ASpellingTwoCitiesClaim_IsRefused_NotSilentlyGivenToTheLast() =>
        Assert.Throws<InvalidOperationException>(() => JsonCityReference.FromJson(Doc(
            """
            { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": ["Capital"] },
            { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": ["capital"] }
            """)));
}
