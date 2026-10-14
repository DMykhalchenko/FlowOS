// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// One system amenity of a place: the catalogue key plus the detail the entry takes (ADR-0027, D48-A3).
// Which detail applies is decided by the catalogue entry, and the Application handler validates the
// match; the numeric bounds below are sanity limits, not product rules, and the domain enforces them so
// a stored amenity can never carry an absurd value.
public sealed record PlaceAmenity
{
    public const int MaxKeyLength = 64;
    public const int MaxTextLength = 120;

    public string Key { get; }
    public int? Hours { get; }
    public int? Floor { get; }
    public string? Choice { get; }
    public string? ShelterWhere { get; }
    public int? ShelterMinutes { get; }
    public string? ShelterOnAlarm { get; }

    private PlaceAmenity(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, string? shelterOnAlarm)
    {
        Key = key;
        Hours = hours;
        Floor = floor;
        Choice = choice;
        ShelterWhere = shelterWhere;
        ShelterMinutes = shelterMinutes;
        ShelterOnAlarm = shelterOnAlarm;
    }

    public static PlaceAmenity Plain(string key) => Build(key, null, null, null, null, null, null);

    public static PlaceAmenity WithHours(string key, int hours) => Build(key, hours, null, null, null, null, null);

    public static PlaceAmenity WithFloor(string key, int floor) => Build(key, null, floor, null, null, null, null);

    public static PlaceAmenity WithChoice(string key, string choice) => Build(key, null, null, choice, null, null, null);

    public static PlaceAmenity Shelter(string key, string where, int minutes, string? onAlarm) =>
        Build(key, null, null, null, where, minutes, onAlarm);

    // Storage only. Reading a row must never throw: the bounds above are sanity limits that a later change
    // may move, and a read that re-validated would turn every existing row — and with it the studio's
    // welcomed disciplines, which share the row — unreadable. Writes go through Build.
    public static PlaceAmenity Rehydrate(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, string? shelterOnAlarm) =>
        new(key, hours, floor, choice, shelterWhere, shelterMinutes, shelterOnAlarm);

    public static PlaceAmenity Build(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, string? shelterOnAlarm)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > MaxKeyLength)
            throw new InvalidOperationException("place.amenity_key_invalid");
        if (hours is < 1 or > 24)
            throw new InvalidOperationException("place.amenity_hours_invalid");
        if (floor is < -3 or > 50)
            throw new InvalidOperationException("place.amenity_floor_invalid");
        if (shelterMinutes is < 1 or > 120)
            throw new InvalidOperationException("place.amenity_shelter_minutes_invalid");

        var detailCount = new[] { hours is not null, floor is not null, choice is not null, shelterWhere is not null }
            .Count(present => present);
        if (detailCount > 1)
            throw new InvalidOperationException("place.amenity_detail_ambiguous");
        if ((shelterWhere is null) != (shelterMinutes is null))
            throw new InvalidOperationException("place.amenity_shelter_incomplete");
        if (shelterOnAlarm is not null && shelterWhere is null)
            throw new InvalidOperationException("place.amenity_shelter_incomplete");

        return new PlaceAmenity(
            key.Trim(), hours, floor, Text(choice), Text(shelterWhere), shelterMinutes, Text(shelterOnAlarm));
    }

    private static string? Text(string? value)
    {
        if (value is null)
            return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.Length > MaxTextLength)
            throw new InvalidOperationException("place.amenity_text_invalid");
        return trimmed;
    }
}
