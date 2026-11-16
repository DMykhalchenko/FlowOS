// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Web.SEO;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #9977, baseline §5 — one business is ONE entity on both pages that describe it: the same @id, a picture, the coordinates, the country, the studio's own accounts, a map link without tracking parameters, and a
// subtype only when every discipline is movement-body. A property with no data is omitted, never emitted empty.
public sealed class LocalBusinessJsonLdTests
{
    private const string Origin = "https://flowos.in.ua";

    private static JsonElement Build(StudioBusinessFacts? facts, string? street = "вул. Тестова, 1", string? locality = "Київ", string? map = null, string? image = null) =>
        JsonDocument.Parse(JsonLdSchemas.LocalBusiness(
            "Синтез", $"{Origin}/s/syntez", JsonLdSchemas.BusinessId(Origin, "syntez"), street, locality, "+380501112233", map, facts, image)).RootElement;

    private static StudioBusinessFacts Facts(bool sports = false) =>
        new("cover-ref", 50.4501, 30.5234, ["https://instagram.com/syntez", "https://t.me/syntez"], sports);

    [Fact]
    public void TheBusinessHasOneId_TheSameOnBothPages_BuiltFromTheOriginAndTheSlug()
    {
        var home = Build(Facts());
        var classes = Build(Facts());

        Assert.Equal("https://flowos.in.ua/s/syntez#business", home.GetProperty("@id").GetString());
        Assert.Equal(home.GetProperty("@id").GetString(), classes.GetProperty("@id").GetString());
    }

    [Fact]
    public void ItCarriesTheImage_TheGeo_TheCountry_AndTheStudiosOwnAccounts()
    {
        var business = Build(Facts(), image: $"{Origin}/media/cover-ref");

        Assert.Equal($"{Origin}/media/cover-ref", business.GetProperty("image").GetString());
        Assert.Equal("GeoCoordinates", business.GetProperty("geo").GetProperty("@type").GetString());
        Assert.Equal(50.4501, business.GetProperty("geo").GetProperty("latitude").GetDouble());
        Assert.Equal(30.5234, business.GetProperty("geo").GetProperty("longitude").GetDouble());
        Assert.Equal("UA", business.GetProperty("address").GetProperty("addressCountry").GetString());
        Assert.Equal(["https://instagram.com/syntez", "https://t.me/syntez"], business.GetProperty("sameAs").EnumerateArray().Select(e => e.GetString()));
    }

    // DEC-413 item 7 — the district sits inside its city, both with the other names from the place-name table (DEC-412); no city is named when the page names no district.
    [Fact]
    public void TheDistrict_IsContainedInItsCity_BothWithTheirOtherNames()
    {
        var city = new City("kyiv", "Київ", "у Києві", []) { AlternateNames = ["Киев", "Kyiv"] };
        var podil = new District("podil", "Поділ", "на Подолі") { AlternateNames = ["Подол", "Podil"] };

        var area = Build(Facts() with { District = podil, City = city }).GetProperty("areaServed");

        Assert.Equal(["Подол", "Podil"], area.GetProperty("alternateName").EnumerateArray().Select(n => n.GetString()));
        var inCity = area.GetProperty("containedInPlace");
        Assert.Equal("City", inCity.GetProperty("@type").GetString());
        Assert.Equal("Київ", inCity.GetProperty("name").GetString());
        Assert.Equal(["Киев", "Kyiv"], inCity.GetProperty("alternateName").EnumerateArray().Select(n => n.GetString()));
    }

    [Fact]
    public void ADistrictWithNoCityKnown_StaysAnAreaWithoutContainedInPlace()
        => Assert.False(Build(Facts() with { District = new District("podil", "Поділ", "на Подолі") }).GetProperty("areaServed").TryGetProperty("containedInPlace", out _));

    // DEC-413 item 4 — only what the space stated: each is a LocationFeatureSpecification with value true; the owner's number rides as the description; none stated, none emitted.
    [Fact]
    public void TheAmenitiesTheSpaceStated_AreLocationFeatures_WithTheOwnersNumbers_AndNoneMeansNoProperty()
    {
        var business = Build(Facts() with { Amenities = [new AmenityFeatureFact("Генератор", "до 6 год"), new AmenityFeatureFact("Душ")] });

        var features = business.GetProperty("amenityFeature").EnumerateArray().ToList();
        Assert.Equal(2, features.Count);
        Assert.All(features, f => Assert.Equal("LocationFeatureSpecification", f.GetProperty("@type").GetString()));
        Assert.All(features, f => Assert.True(f.GetProperty("value").GetBoolean()));
        Assert.Equal("до 6 год", features[0].GetProperty("description").GetString());
        Assert.False(features[1].TryGetProperty("description", out _));
        Assert.False(Build(Facts()).TryGetProperty("amenityFeature", out _));
        Assert.False(Build(Facts() with { Amenities = [] }).TryGetProperty("amenityFeature", out _));
    }

    [Fact]
    public void OnlyTheKindsTheMarkupNames_AreTakenFromWhatTheSpaceStated_AndNeverAnOwnEntry()
    {
        var conditions = new FlowOS.Modules.Platform.Application.Places.PlaceConditionsDto(
        [
            new("safety", "Безпека",
            [
                new("power.generator", "Генератор", false, Hours: 6),
                new("safety.shelter", "Укриття", false, ShelterMinutes: 3),
                new("safety.first_aid", "Аптечка", false),
                new("own", "Мій камін", true),
            ], []),
            new("props", "Реквізит", [new("props.mats", "Килимки", false), new("comfort.towels", "Рушники", false)], []),
            new("access", "Доступність", [new("access.step_free", "Без сходів", false)], []),
        ], [], 7);

        var features = AmenityFeatureFact.From(conditions);

        Assert.Equal(["Генератор", "Укриття", "Килимки", "Без сходів"], features.Select(f => f.Name));
        Assert.Contains("6", features[0].Detail);
        Assert.Contains("3", features[1].Detail);
        Assert.Equal(2, features.Count(f => f.Detail is not null));
    }

    // DEC-413 item 5 — the space lists the teachers it shows publicly by the @id their own page gives them, and names nobody when it shows none.
    [Fact]
    public void TheSpace_ListsItsPublicTeachersByTheirPersonId()
    {
        var ids = new[] { JsonLdSchemas.PersonId(Origin, "olha"), JsonLdSchemas.PersonId(Origin, "iryna") };
        var json = JsonDocument.Parse(JsonLdSchemas.LocalBusiness(
            "Синтез", $"{Origin}/s/syntez", JsonLdSchemas.BusinessId(Origin, "syntez"), null, null, null, null, Facts(), null, employeeIds: ids)).RootElement;

        Assert.Equal([$"{Origin}/p/olha#person", $"{Origin}/p/iryna#person"], json.GetProperty("employee").EnumerateArray().Select(e => e.GetProperty("@id").GetString()));
        Assert.False(Build(Facts()).TryGetProperty("employee", out _));
    }

    // #10213 — the neighbourhood the owner picked is the area served; a space with none carries no areaServed at all.
    [Fact]
    public void ADistrict_IsTheAreaServed_AndNoDistrictMeansNoProperty()
    {
        var with = Build(Facts() with { District = new District("podil", "Поділ", "на Подолі") });
        var without = Build(Facts());

        Assert.Equal("AdministrativeArea", with.GetProperty("areaServed").GetProperty("@type").GetString());
        Assert.Equal("Поділ", with.GetProperty("areaServed").GetProperty("name").GetString());
        Assert.False(without.TryGetProperty("areaServed", out _));
    }

    [Fact]
    public void APropertyWithNoData_IsOmitted_NeverEmitted()
    {
        var business = Build(new StudioBusinessFacts(null, null, null, [], false), street: null, locality: null);

        foreach (var absent in new[] { "image", "geo", "sameAs", "address", "hasMap" })
            Assert.False(business.TryGetProperty(absent, out _), $"{absent} must be omitted when there is no data");
        Assert.Equal("Синтез", business.GetProperty("name").GetString());
    }

    [Fact]
    public void ACountryAloneIsNotAnAddress_AndHalfTheCoordinatesAreNoGeo()
    {
        var business = Build(new StudioBusinessFacts(null, 50.45, null, [], false), street: null, locality: null);

        Assert.False(business.TryGetProperty("address", out _));
        Assert.False(business.TryGetProperty("geo", out _));
    }

    [Theory]
    [InlineData(true, "SportsActivityLocation")]
    [InlineData(false, "LocalBusiness")]
    public void TheSubtypeIsClaimedOnlyForAMovementBodySpace(bool sports, string expected) =>
        Assert.Equal(expected, Build(Facts(sports)).GetProperty("@type").GetString());

    [Fact]
    public void WithNoFactsAtAll_ItIsAPlainLocalBusiness() =>
        Assert.Equal("LocalBusiness", Build(null).GetProperty("@type").GetString());

    [Theory]
    [InlineData("https://maps.google.com/?cid=123&utm_source=ig&utm_medium=bio", "https://maps.google.com/?cid=123")]
    [InlineData("https://maps.google.com/?cid=123&fbclid=abc&gclid=def", "https://maps.google.com/?cid=123")]
    [InlineData("https://maps.google.com/?q=Київ,+вул.+Тестова&UTM_CAMPAIGN=x", "https://maps.google.com/?q=Київ,+вул.+Тестова")]
    [InlineData("https://maps.google.com/?cid=123&hl=uk", "https://maps.google.com/?cid=123&hl=uk")]
    [InlineData("https://maps.google.com/place/Studio", "https://maps.google.com/place/Studio")]
    [InlineData("https://maps.google.com/?utm_source=only", "https://maps.google.com/")]
    public void TheMapLinkLosesItsTrackingParameters_AndNothingElse(string given, string expected)
    {
        var business = Build(Facts(), map: given);

        Assert.Equal(Uri.UnescapeDataString(expected), Uri.UnescapeDataString(business.GetProperty("hasMap").GetString()!));
    }

    [Fact]
    public void ANonAbsoluteMapValue_IsLeftAsItCame() =>
        Assert.Equal("not a url", JsonLdSchemas.WithoutTrackingParameters("not a url"));

    // ── The rule that decides the subtype ───────────────────────────────

    private static ICatalogueReader Catalogue(params (string Key, string? Group)[] entries)
    {
        var reader = Substitute.For<ICatalogueReader>();
        reader.TryGet(CatalogueKind.Discipline, Arg.Any<string>(), out Arg.Any<CatalogueEntry>()!).Returns(call =>
        {
            var key = (string)call[1];
            var hit = entries.FirstOrDefault(e => e.Key == key);
            call[2] = hit.Key is null ? null! : new CatalogueEntry(hit.Key, CatalogueKind.Discipline, hit.Key, hit.Key, hit.Group);
            return hit.Key is not null;
        });
        return reader;
    }

    [Fact]
    public void EveryDisciplineMovementBody_IsASportsActivityLocation() =>
        Assert.True(StudioBusinessFacts.IsMovementBodyOnly(["Yoga", "Pilates"], Catalogue(("Yoga", "movement-body"), ("Pilates", "movement-body"))));

    [Fact]
    public void OneDisciplineOutsideMovementBody_KeepsThePlainType() =>
        Assert.False(StudioBusinessFacts.IsMovementBodyOnly(["Yoga", "Piano"], Catalogue(("Yoga", "movement-body"), ("Piano", "music"))));

    [Fact]
    public void ADisciplineTheCatalogueDoesNotKnow_OrNoDisciplineAtAll_KeepsThePlainType()
    {
        Assert.False(StudioBusinessFacts.IsMovementBodyOnly(["Yoga", "Unlisted"], Catalogue(("Yoga", "movement-body"))));
        Assert.False(StudioBusinessFacts.IsMovementBodyOnly([], Catalogue(("Yoga", "movement-body"))));
    }
}
