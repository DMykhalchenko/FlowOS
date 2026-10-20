// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// One thing near a place: a kind and EITHER a distance in whole metres OR a place word, never both and never neither (D16-S3,
// «Метро · 400 м», «Укриття · у дворі»). The bounds are sanity limits the domain enforces so a stored row can never carry an
// absurd value; they are not product rules. A place word («у будівлі», «у дворі») answers only for the shelter — a metro station is a distance (D16-S3, DEC-371).
public sealed record PlaceNearby
{
    public const int MinMetres = 1;
    public const int MaxMetres = 20_000;

    public PlaceNearbyKind Kind { get; }
    public int? Metres { get; }
    public PlaceNearbyPlace? Place { get; }

    private PlaceNearby(PlaceNearbyKind kind, int? metres, PlaceNearbyPlace? place)
    {
        Kind = kind;
        Metres = metres;
        Place = place;
    }

    public static PlaceNearby AtDistance(PlaceNearbyKind kind, int metres) => Build(kind, metres, null);

    public static PlaceNearby At(PlaceNearbyKind kind, PlaceNearbyPlace place) => Build(kind, null, place);

    // Storage only — see PlaceAmenity.Rehydrate: a read never throws, because a bound that a later change moves must not make the row
    // (and with it the studio's amenities and welcomed disciplines, which share it) unreadable.
    public static PlaceNearby Rehydrate(PlaceNearbyKind kind, int? metres, PlaceNearbyPlace? place) => new(kind, metres, place);

    public static PlaceNearby Build(PlaceNearbyKind kind, int? metres, PlaceNearbyPlace? place)
    {
        if (!Enum.IsDefined(kind))
            throw new InvalidOperationException("place.nearby_kind_invalid");
        if (metres is not null && place is not null)
            throw new InvalidOperationException("place.nearby_distance_ambiguous");
        if (metres is null && place is null)
            throw new InvalidOperationException("place.nearby_distance_required");
        if (metres is < MinMetres or > MaxMetres)
            throw new InvalidOperationException("place.nearby_metres_invalid");
        if (place is { } word && (!Enum.IsDefined(word) || kind != PlaceNearbyKind.Shelter))
            throw new InvalidOperationException("place.nearby_place_invalid");

        return new PlaceNearby(kind, metres, place);
    }
}
