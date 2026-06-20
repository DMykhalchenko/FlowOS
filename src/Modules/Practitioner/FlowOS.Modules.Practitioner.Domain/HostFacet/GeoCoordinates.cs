namespace FlowOS.Modules.Practitioner.Domain.HostFacet;

// Optional geo-metadata captured when the host activates a facet for an outdoor/no-studio event.
// No duration, no path — a single point in space (RES-003).
public readonly record struct GeoCoordinates(double Latitude, double Longitude)
{
    public static GeoCoordinates Create(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude), "Latitude must be in [-90, 90].");
        if (longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude), "Longitude must be in [-180, 180].");
        return new GeoCoordinates(latitude, longitude);
    }
}
