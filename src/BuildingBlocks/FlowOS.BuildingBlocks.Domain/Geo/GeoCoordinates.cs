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
}
