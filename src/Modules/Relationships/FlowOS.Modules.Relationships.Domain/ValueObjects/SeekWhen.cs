// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// «Коли» of a «Шукаю» request (D52-X63a): days of the week, and EITHER parts of the day OR one time — a wish for a regular
// class, not a date (D52-X29b). Positional, like RequestedWindow, so persistence can rebuild it; Validate is what the
// aggregate holds every value to.
public readonly record struct SeekWhen(SeekDays Days, PartsOfDay Parts, TimeOnly? Time)
{
    private const SeekDays AllDays = SeekDays.Monday | SeekDays.Tuesday | SeekDays.Wednesday | SeekDays.Thursday
        | SeekDays.Friday | SeekDays.Saturday | SeekDays.Sunday;

    private const PartsOfDay AllParts = PartsOfDay.Morning | PartsOfDay.Day | PartsOfDay.Evening;

    // The day and minute a single instant falls on in the zone it is read in — how a request sent as «середа · 19:00»
    // (the addressed sheet, D52-X29b) becomes a «Коли».
    public static SeekWhen At(DateTimeOffset instant, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(instant, zone);
        return new SeekWhen(DayOf(local.DayOfWeek), PartsOfDay.None, new TimeOnly(local.Hour, local.Minute));
    }

    public static SeekDays DayOf(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => SeekDays.Monday,
        DayOfWeek.Tuesday => SeekDays.Tuesday,
        DayOfWeek.Wednesday => SeekDays.Wednesday,
        DayOfWeek.Thursday => SeekDays.Thursday,
        DayOfWeek.Friday => SeekDays.Friday,
        DayOfWeek.Saturday => SeekDays.Saturday,
        _ => SeekDays.Sunday,
    };

    // D52-X63e (2): two wishes overlap when they share a day AND a part of the day; a time stands for the part it falls in.
    public bool Overlaps(SeekWhen other) => (Days & other.Days) != 0 && (PartsCovered & other.PartsCovered) != 0;

    private PartsOfDay PartsCovered => Time is { } time ? PartOfDayBands.Of(time) : Parts;

    public void Validate()
    {
        if (Days == SeekDays.None || (Days & ~AllDays) != 0)
            throw new InvalidOperationException("relationships.seek_when_required");
        if ((Parts & ~AllParts) != 0 || (Parts == PartsOfDay.None) == (Time is null))
            throw new InvalidOperationException("relationships.seek_when_ambiguous");
    }
}
