// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Places;

// One system amenity of a place: the catalogue key plus the detail the entry takes (ADR-0027, D48-A3).
// Which detail applies is decided by the catalogue entry, and the Application handler validates the
// match; the numeric bounds below are sanity limits, not product rules, and the domain enforces them so
// a stored amenity can never carry an absurd value. The shelter's minutes are walking minutes: 0 means
// the shelter is inside the building (owner 2026-10-15, DEC-359).
public sealed record PlaceAmenity
{
    public const string ShelterKey = "safety.shelter";
    public const int MaxKeyLength = 64;
    public const int MaxTextLength = 120;
    public const int MaxNoteLength = 300;
    public const int MaxShelterMinutes = 30;
    public const int DefaultTransferAfterMinutes = 45;
    public const int MaxTransferAfterMinutes = 240;

    public string Key { get; }
    public int? Hours { get; }
    public int? Floor { get; }
    public string? Choice { get; }
    public string? ShelterWhere { get; }
    public int? ShelterMinutes { get; }
    public ShelterAlarmOutcome? ShelterOutcome { get; }
    public string? ShelterNote { get; }
    public int? ShelterTransferAfterMinutes { get; }

    private PlaceAmenity(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, ShelterAlarmOutcome? shelterOutcome, string? shelterNote,
        int? shelterTransferAfterMinutes)
    {
        Key = key;
        Hours = hours;
        Floor = floor;
        Choice = choice;
        ShelterWhere = shelterWhere;
        ShelterMinutes = shelterMinutes;
        ShelterOutcome = shelterOutcome;
        ShelterNote = shelterNote;
        ShelterTransferAfterMinutes = shelterTransferAfterMinutes;
    }

    public static PlaceAmenity Plain(string key) => Build(key, null, null, null, null, null, null, null, null);

    public static PlaceAmenity WithHours(string key, int hours) => Build(key, hours, null, null, null, null, null, null, null);

    public static PlaceAmenity WithFloor(string key, int floor) => Build(key, null, floor, null, null, null, null, null, null);

    public static PlaceAmenity WithChoice(string key, string choice) => Build(key, null, null, choice, null, null, null, null, null);

    public static PlaceAmenity Shelter(
        string key, string where, int minutes, ShelterAlarmOutcome? outcome = null, string? note = null,
        int? transferAfterMinutes = null) =>
        Build(key, null, null, null, where, minutes, outcome, note, transferAfterMinutes);

    // Storage only. Reading a row must never throw: the bounds above are sanity limits that a later change
    // may move, and a read that re-validated would turn every existing row — and with it the studio's
    // welcomed disciplines, which share the row — unreadable. Writes go through Build.
    public static PlaceAmenity Rehydrate(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, ShelterAlarmOutcome? shelterOutcome, string? shelterNote,
        int? shelterTransferAfterMinutes) =>
        new(key, hours, floor, choice, shelterWhere, shelterMinutes, shelterOutcome, shelterNote,
            shelterTransferAfterMinutes);

    public static PlaceAmenity Build(string key, int? hours, int? floor, string? choice,
        string? shelterWhere, int? shelterMinutes, ShelterAlarmOutcome? shelterOutcome, string? shelterNote,
        int? shelterTransferAfterMinutes)
    {
        if (string.IsNullOrWhiteSpace(key) || key.Trim().Length > MaxKeyLength)
            throw new InvalidOperationException("place.amenity_key_invalid");
        if (hours is < 1 or > 24)
            throw new InvalidOperationException("place.amenity_hours_invalid");
        if (floor is < -3 or > 50)
            throw new InvalidOperationException("place.amenity_floor_invalid");
        if (shelterMinutes is < 0 or > MaxShelterMinutes)
            throw new InvalidOperationException("place.amenity_shelter_minutes_invalid");

        var detailCount = new[] { hours is not null, floor is not null, choice is not null, shelterWhere is not null }
            .Count(present => present);
        if (detailCount > 1)
            throw new InvalidOperationException("place.amenity_detail_ambiguous");
        if ((shelterWhere is null) != (shelterMinutes is null))
            throw new InvalidOperationException("place.amenity_shelter_incomplete");
        if ((shelterOutcome is not null || shelterNote is not null || shelterTransferAfterMinutes is not null)
            && shelterWhere is null)
            throw new InvalidOperationException("place.amenity_shelter_incomplete");

        if (shelterOutcome is { } outcome && !Enum.IsDefined(outcome))
            throw new InvalidOperationException("place.amenity_shelter_outcome_invalid");

        // A declared shelter always carries a rule (D16-S4: «Пауза й укриття» by default), and the
        // transfer threshold exists only for the rule that pauses the class.
        ShelterAlarmOutcome? rule = shelterWhere is null ? null : shelterOutcome ?? ShelterAlarmOutcome.PauseAndShelter;
        int? transfer = null;
        if (rule == ShelterAlarmOutcome.PauseAndShelter)
        {
            transfer = shelterTransferAfterMinutes ?? DefaultTransferAfterMinutes;
            if (transfer is < 1 or > MaxTransferAfterMinutes)
                throw new InvalidOperationException("place.amenity_shelter_transfer_invalid");
        }
        else if (shelterTransferAfterMinutes is not null)
        {
            throw new InvalidOperationException("place.amenity_shelter_transfer_invalid");
        }

        return new PlaceAmenity(
            key.Trim(), hours, floor, Text(choice, MaxTextLength), Text(shelterWhere, MaxTextLength),
            shelterMinutes, rule, Text(shelterNote, MaxNoteLength), transfer);
    }

    private static string? Text(string? value, int maxLength)
    {
        if (value is null)
            return null;
        var trimmed = value.Trim();
        if (trimmed.Length == 0 || trimmed.Length > maxLength)
            throw new InvalidOperationException("place.amenity_text_invalid");
        return trimmed;
    }
}
