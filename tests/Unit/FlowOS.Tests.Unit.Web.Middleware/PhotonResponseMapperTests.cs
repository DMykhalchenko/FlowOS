using FlowOS.Web.Geo;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3537 — the Photon response parsing moved from wwwroot/js/photon-autocomplete.js into C# when the call
// moved server-side. It is tested here rather than trusted because both of its rules are invisible in a
// response that looks perfectly fine: each was found against a LIVE response during #3529, not by reading
// the schema, and each produces a plausible wrong answer rather than an error.
public sealed class PhotonResponseMapperTests
{
    // #4871 — the shape of a real Photon answer, with the identifying street/house/coordinates of the
    // building it was captured against replaced by synthetic ones. `locality: "Плоське"` sitting next to
    // `city: "Київ"` is the real trap this fixture exists to catch — that pairing is a genuine Photon
    // quirk for the Podil area, not this address's own fact, so it stays as observed.
    private const string KyivResponse = """
    {
      "features": [
        {
          "geometry": { "type": "Point", "coordinates": [30.5, 50.45] },
          "properties": {
            "street": "Тестова вулиця",
            "housenumber": "1",
            "locality": "Плоське",
            "city": "Київ",
            "country": "Україна"
          }
        }
      ]
    }
    """;

    [Fact]
    public void Locality_TakesTheCity_NotThePhotonLocalityField()
    {
        var result = PhotonResponseMapper.Map(KyivResponse, limit: 5);

        var suggestion = Assert.Single(result);
        Assert.Equal("Київ", suggestion.Locality);
        // The whole point: the field literally named "locality" is a neighbourhood. Reading it would file
        // this studio under «Плоське» — a real place, so nothing would look broken.
        Assert.NotEqual("Плоське", suggestion.Locality);
        Assert.Contains("Київ", suggestion.Secondary);
    }

    [Fact]
    public void Coordinates_AreReadAsLongitudeThenLatitude_NotTheOtherWayRound()
    {
        var result = PhotonResponseMapper.Map(KyivResponse, limit: 5);

        var suggestion = Assert.Single(result);
        // GeoJSON is [lon, lat]. Read naturally, this studio lands at 30.5°N 50.4°E — in Somalia rather
        // than Kyiv, and still a valid coordinate, which is why only an assertion catches it.
        Assert.Equal(50.45, suggestion.Latitude);
        Assert.Equal(30.5, suggestion.Longitude);
    }

    [Fact]
    public void StreetAndHouseNumber_ComposeTheMainLine()
    {
        var result = PhotonResponseMapper.Map(KyivResponse, limit: 5);

        Assert.Equal("Тестова вулиця, 1", Assert.Single(result).Main);
    }

    // A named place (a venue, a landmark) carries no street of its own — its name IS the address line.
    [Fact]
    public void NamedPlaceWithNoStreet_UsesItsName()
    {
        const string json = """
        {"features":[{"geometry":{"type":"Point","coordinates":[24.03,49.84]},
          "properties":{"name":"Палац Потоцьких","city":"Львів","country":"Україна"}}]}
        """;

        var suggestion = Assert.Single(PhotonResponseMapper.Map(json, limit: 5));
        Assert.Equal("Палац Потоцьких", suggestion.Main);
    }

    // A feature with nothing usable as an address line is DROPPED rather than offered as a blank row —
    // an empty menu entry is worse than a shorter menu.
    [Fact]
    public void FeatureWithNoUsableAddressLine_IsDropped()
    {
        const string json = """
        {"features":[
          {"properties":{"city":"Київ"}},
          {"geometry":{"type":"Point","coordinates":[30.5,50.4]},"properties":{"street":"Хрещатик","city":"Київ"}}
        ]}
        """;

        var suggestion = Assert.Single(PhotonResponseMapper.Map(json, limit: 5));
        Assert.Equal("Хрещатик", suggestion.Main);
    }

    // Coordinates are optional in the shape, and a suggestion without them must still be offerable —
    // the caller's contract is "keep what was typed, capture no coordinates", not an error.
    [Fact]
    public void MissingGeometry_YieldsNullCoordinates_NotZeroZero()
    {
        const string json = """
        {"features":[{"properties":{"street":"Хрещатик","housenumber":"1","city":"Київ"}}]}
        """;

        var suggestion = Assert.Single(PhotonResponseMapper.Map(json, limit: 5));
        Assert.Null(suggestion.Latitude);
        Assert.Null(suggestion.Longitude);
        // 0,0 is a valid coordinate, so a mapper that defaulted instead of nulling would put every
        // coordinate-less suggestion on the null meridian and nothing would throw — the same hazard
        // #3536 pinned one layer down, at the database.
        Assert.Equal("Хрещатик, 1", suggestion.Main);
    }

    [Fact]
    public void LimitIsRespected()
    {
        const string json = """
        {"features":[
          {"properties":{"street":"A"}},{"properties":{"street":"B"}},{"properties":{"street":"C"}}
        ]}
        """;

        Assert.Equal(2, PhotonResponseMapper.Map(json, limit: 2).Count);
    }

    [Theory]
    [InlineData("""{"features":[]}""")]
    [InlineData("""{}""")]
    [InlineData("""{"features":{}}""")]
    public void ResponsesWithNoFeatures_MapToAnEmptyList(string json)
    {
        Assert.Empty(PhotonResponseMapper.Map(json, limit: 5));
    }
}
