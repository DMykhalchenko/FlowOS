// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Web.Geo;

// #3537 — Photon's GeoJSON → our suggestion shape. This is a straight port of the parsing that used to
// live in wwwroot/js/photon-autocomplete.js, moved server-side with the request itself.
//
// Both of its traps were confirmed against live responses (#3529) and are the reason this is a named,
// tested type rather than a few lines inside the HTTP call:
//
//   1. `properties.locality` is a NEIGHBOURHOOD, not the city. A live response for a Podil-area address
//      returned locality "Плоське" alongside city "Київ", so reading the obviously-named field files every
//      Kyiv studio under its microdistrict — plausibly, and wrongly.
//   2. GeoJSON orders coordinates [longitude, latitude], the reverse of how they are stored and of how
//      anyone says them aloud. Reading the pair in the natural order puts the studio in another hemisphere.
//
// Neither is visible in a response that "looks fine", which is what makes them worth a test each.
public static class PhotonResponseMapper
{
    public static IReadOnlyList<GeoSuggestion> Map(string json, int limit)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("features", out var features) ||
            features.ValueKind != JsonValueKind.Array)
            return [];

        var results = new List<GeoSuggestion>();
        var index = 0;

        foreach (var feature in features.EnumerateArray())
        {
            if (results.Count >= limit) break;
            if (!feature.TryGetProperty("properties", out var properties)) continue;

            var street = ToStreet(properties);
            if (street.Length == 0) { index++; continue; }

            var locality = ToLocality(properties);
            var (latitude, longitude) = ToCoordinates(feature);

            results.Add(new GeoSuggestion(
                PlaceId: "photon-" + index,
                Main: street,
                Secondary: ToSecondary(properties, locality),
                Street: street,
                Locality: locality,
                Latitude: latitude,
                Longitude: longitude));

            index++;
        }

        return results;
    }

    // A Photon feature carries its parts separately; #3519's canon stores a street line and a city line.
    private static string ToStreet(JsonElement properties)
    {
        var street = Text(properties, "street");
        var houseNumber = Text(properties, "housenumber");

        if (street.Length > 0 && houseNumber.Length > 0) return street + ", " + houseNumber;
        if (street.Length > 0) return street;

        // A named place (a venue, a landmark) has no street of its own — its name IS the address line.
        return Text(properties, "name");
    }

    // NOT "locality" — see trap 1 in the type comment.
    private static string ToLocality(JsonElement properties)
    {
        foreach (var field in (string[])["city", "town", "village", "county", "state"])
        {
            var value = Text(properties, field);
            if (value.Length > 0) return value;
        }

        return "";
    }

    // The secondary line is what tells two identical street names apart, so it carries the wider context
    // rather than repeating the street.
    private static string ToSecondary(JsonElement properties, string locality)
    {
        var parts = new List<string>();
        if (locality.Length > 0) parts.Add(locality);

        var country = Text(properties, "country");
        if (country.Length > 0) parts.Add(country);

        return string.Join(", ", parts);
    }

    // See trap 2 in the type comment: [longitude, latitude].
    private static (double? Latitude, double? Longitude) ToCoordinates(JsonElement feature)
    {
        if (!feature.TryGetProperty("geometry", out var geometry) ||
            !geometry.TryGetProperty("coordinates", out var coordinates) ||
            coordinates.ValueKind != JsonValueKind.Array ||
            coordinates.GetArrayLength() < 2)
            return (null, null);

        var first = coordinates[0];
        var second = coordinates[1];

        if (first.ValueKind != JsonValueKind.Number || second.ValueKind != JsonValueKind.Number)
            return (null, null);

        return (second.GetDouble(), first.GetDouble());
    }

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
