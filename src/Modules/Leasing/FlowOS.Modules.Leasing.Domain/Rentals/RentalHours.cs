// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.Rentals;

// «Години для оренди» (DEC-362 B-2): per weekday, the span of the day in which a studio lets its hall. It is the CONDITION of
// renting, not the hall's physical opening hours (D16 does not model those). A day with no span is closed for rent.
//
// A span is whole minutes from midnight of the hall's LOCAL day, [From, To), To at most 24:00. A window is covered when it lies
// wholly inside one span: starting and ending on the same local day, or ending exactly at the midnight that closes it. A window
// across midnight is not covered, whatever the next day allows — the studio sets a span for each day, and a window that needs two
// is a longer rental than either one offered.
public readonly record struct RentalHours
{
    public const int MinutesInDay = 24 * 60;

    private readonly string? _encoded;

    private RentalHours(string encoded) => _encoded = encoded;

    // Nothing is offered. What a studio has before it states its hours, and what a day the host leaves unticked is.
    public static RentalHours Closed => default;

    // Every day around the clock. Explicit so a caller that wants it says so; no domain path chooses it.
    public static RentalHours AllDay => Of(Enumerable.Range(0, 7).Select(d => ((DayOfWeek)d, 0, MinutesInDay)));

    public bool IsClosed => _encoded is null || _encoded.Split(';').All(part => part.Length == 0);

    public static RentalHours Of(IEnumerable<(DayOfWeek Day, int FromMinutes, int ToMinutes)> spans)
    {
        var slots = new string[7];
        foreach (var (day, from, to) in spans)
        {
            if (!Enum.IsDefined(day))
                throw new InvalidOperationException("rental_terms.hours_day_invalid");
            if (from < 0 || to > MinutesInDay || from >= to)
                throw new InvalidOperationException("rental_terms.hours_span_invalid");
            if (slots[(int)day] is not null)
                throw new InvalidOperationException("rental_terms.hours_day_repeated");

            slots[(int)day] = $"{from}-{to}";
        }

        // One shape for «nothing offered», so two closed values are equal whichever way they were built.
        return slots.All(slot => slot is null) ? Closed : new RentalHours(string.Join(';', slots.Select(s => s ?? string.Empty)));
    }

    // The stored form: seven segments, Sunday first (DayOfWeek's own order), each «from-to» in minutes or empty for a closed day.
    public string Encode() => _encoded ?? string.Join(';', new string[7]);

    public static RentalHours Decode(string? encoded)
    {
        if (string.IsNullOrEmpty(encoded))
            return Closed;

        var parts = encoded.Split(';');
        if (parts.Length != 7)
            throw new InvalidOperationException("rental_terms.hours_unreadable");

        var spans = new List<(DayOfWeek, int, int)>();
        for (var d = 0; d < 7; d++)
        {
            if (parts[d].Length == 0)
                continue;

            var bounds = parts[d].Split('-');
            if (bounds.Length != 2 || !int.TryParse(bounds[0], out var from) || !int.TryParse(bounds[1], out var to))
                throw new InvalidOperationException("rental_terms.hours_unreadable");

            spans.Add(((DayOfWeek)d, from, to));
        }

        return Of(spans);
    }

    public (int FromMinutes, int ToMinutes)? SpanOf(DayOfWeek day)
    {
        if (_encoded is null)
            return null;

        var part = _encoded.Split(';')[(int)day];
        if (part.Length == 0)
            return null;

        var bounds = part.Split('-');
        return (int.Parse(bounds[0]), int.Parse(bounds[1]));
    }

    // True when [startUtc, endUtc) lies wholly inside the span of its local day, on the hall's own clock — the one pricing already uses.
    public bool Covers(DateTimeOffset startUtc, DateTimeOffset endUtc, TimeZoneInfo hallTimeZone)
    {
        var start = TimeZoneInfo.ConvertTime(startUtc, hallTimeZone).DateTime;
        var end = TimeZoneInfo.ConvertTime(endUtc, hallTimeZone).DateTime;

        if (SpanOf(start.DayOfWeek) is not { } span)
            return false;

        var startMinute = start.Hour * 60 + start.Minute;

        int endMinute;
        if (end.Date == start.Date)
            endMinute = end.Hour * 60 + end.Minute;
        else if (end == start.Date.AddDays(1))
            endMinute = MinutesInDay;
        else
            return false;

        return startMinute >= span.FromMinutes && endMinute <= span.ToMinutes;
    }
}
