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

    // #10213 — the neighbourhood the owner picked is the area served; a space with none carries no areaServed at all.
    [Fact]
    public void ADistrict_IsTheAreaServed_AndNoDistrictMeansNoProperty()
    {
        var with = Build(Facts() with { District = new District("podil", "Поділ", "на Подолі") });
        var without = Build(Facts());

        Assert.Equal("Place", with.GetProperty("areaServed").GetProperty("@type").GetString());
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
