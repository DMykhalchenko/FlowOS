// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Geo;

// A single point on Earth — no path, no accuracy, no duration. Shared kernel rather than a per-module
// type because Platform (a studio's address) and Practitioner (an outdoor facet, RES-003) model the
// same concept, and a second copy is where the range rules drift apart.
public readonly record struct GeoCoordinates(double Latitude, double Longitude)
{
    public static GeoCoordinates Create(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90)
            throw new InvalidOperationException("geo.latitude_out_of_range");

        if (longitude is < -180 or > 180)
            throw new InvalidOperationException("geo.longitude_out_of_range");

        return new GeoCoordinates(latitude, longitude);
    }

    // For boundaries that receive the two halves separately (an interop payload, an EF row, a form) and
    // must not be able to pass on one of them. Every writer converts here, so "a pair or nothing" is
    // enforced once by construction instead of being re-derived — correctly — by each new caller.
    public static GeoCoordinates? CreateOptional(double? latitude, double? longitude)
    {
        if (latitude.HasValue != longitude.HasValue)
            throw new InvalidOperationException("geo.incomplete_pair");

        return latitude.HasValue ? Create(latitude.Value, longitude!.Value) : null;
    }

    // Mean Earth radius (km) — the same constant every Haversine implementation uses; no need for the
    // WGS-84 ellipsoid at this precision (studio search, not navigation).
    private const double EarthRadiusKm = 6371.0088;

    // #3521 — lives here, not on a caller, because a second point-to-point distance concept is exactly
    // the kind of drift this shared kernel exists to prevent (see the type comment): Platform's near-me
    // query needs it today, Practitioner's outdoor facet (RES-003) plausibly needs the same computation
    // later, and a caller-local copy is how the two would silently diverge.
    public double DistanceKm(GeoCoordinates other)
    {
        var dLat = ToRadians(other.Latitude - Latitude);
        var dLon = ToRadians(other.Longitude - Longitude);
        var lat1 = ToRadians(Latitude);
        var lat2 = ToRadians(other.Latitude);

        var h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(lat1) * Math.Cos(lat2) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);

        return EarthRadiusKm * 2 * Math.Atan2(Math.Sqrt(h), Math.Sqrt(1 - h));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180.0;
}
