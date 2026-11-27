// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Components.Shared;

// What FlowTimeField knows about a time of day, apart from how it is drawn (D47-P3, boards TimePhone / DateTimeDesk): the digits a person types,
// the 15-minute marks the chips offer, and the three parts of the day those marks are grouped into. Pure, so the rules are tested without a browser.
internal static class FlowTimeEntry
{
    public const int QuarterMinutes = 15;

    // The part of the day a chip belongs to (owner 26.11, D52-X42). «Ранок» runs to 12:00 and holds the night too, because quiet hours reach 00:00–06:00 and the field has no fourth part to put
    // them in. «Вечір» starts at the host's «Вечір з» (D18-EV, set in the rental terms) and at 17:00 without a host; «День» is what lies between.
    public const int DayStartsAtHour = 12;
    public const int DefaultEveningFromMinutes = 17 * 60;

    // «1900», «19:00», «19.00», «930», «9:30», «19», «9» — digits first, a separator is only a comfort. Not a time: a letter, a third
    // group, an hour above 23, a minute above 59. A time the field's step cannot represent (07:15 under a 30-minute step) is its own problem,
    // because the answer to it is «pick a multiple of the step», not «that is not a time».
    public static bool TryParse(string? text, int minuteStep, out string value, out TimeEntryProblem problem)
    {
        value = string.Empty;
        problem = TimeEntryProblem.NotATime;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var typed = text.Trim();
        string hourPart;
        string minutePart;
        var separator = typed.IndexOfAny([':', '.', ',']);
        if (separator >= 0)
        {
            hourPart = typed[..separator];
            minutePart = typed[(separator + 1)..];
            if (hourPart.Length is < 1 or > 2 || minutePart.Length != 2) return false;
        }
        else
        {
            if (typed.Length is < 1 or > 4) return false;
            (hourPart, minutePart) = typed.Length switch
            {
                1 or 2 => (typed, "00"),
                3 => (typed[..1], typed[1..]),
                _ => (typed[..2], typed[2..]),
            };
        }

        if (!hourPart.All(char.IsAsciiDigit) || !minutePart.All(char.IsAsciiDigit)) return false;
        var hour = int.Parse(hourPart, CultureInfo.InvariantCulture);
        var minute = int.Parse(minutePart, CultureInfo.InvariantCulture);
        if (hour > 23 || minute > 59) return false;

        if (minuteStep > 1 && minute % minuteStep != 0)
        {
            problem = TimeEntryProblem.OffStep;
            return false;
        }

        value = Format(hour, minute);
        problem = TimeEntryProblem.None;
        return true;
    }

    // The marks of the day the chips draw: every quarter hour the field's step can represent, and the stored value when the grid cannot
    // (22:37 under a 5-minute step). Adding it beats rounding — rounding would edit a saved setting by merely showing it.
    public static IReadOnlyList<string> Slots(int minuteStep, string? stored)
    {
        var step = Math.Max(1, minuteStep);
        var marks = new SortedSet<string>(StringComparer.Ordinal);
        for (var minutes = 0; minutes < 24 * 60; minutes += QuarterMinutes)
        {
            if (minutes % 60 % step != 0) continue;
            marks.Add(Format(minutes / 60, minutes % 60));
        }

        if (stored is not null && IsClockTime(stored)) marks.Add(stored);
        return marks.ToList();
    }

    // An evening that starts before the day does (a host who set «Вечір з» to 09:00) would leave «День» empty and swallow the morning; it is held to start no earlier than the day.
    public static DayPeriod PeriodOf(string time, int eveningFromMinutes = DefaultEveningFromMinutes)
    {
        var minutes = MinutesOf(time);
        var eveningFrom = Math.Max(eveningFromMinutes, DayStartsAtHour * 60);
        return minutes >= eveningFrom ? DayPeriod.Evening : minutes >= DayStartsAtHour * 60 ? DayPeriod.Day : DayPeriod.Morning;
    }

    public static IReadOnlyList<string> InPeriod(IEnumerable<string> slots, DayPeriod period, int eveningFromMinutes = DefaultEveningFromMinutes)
        => slots.Where(s => PeriodOf(s, eveningFromMinutes) == period).ToList();

    // The rows a typed prefix keeps: «19» → 19:00…19:45, «193» → 19:30, «9» → 09:00…09:45. A time is
    // matched by its digits with and without the leading zero, so a person who types «9» finds the morning, not the nineties.
    public static IReadOnlyList<string> Matching(IEnumerable<string> slots, string? typed)
    {
        var digits = new string((typed ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.Length == 0) return slots.ToList();

        return slots.Where(s =>
        {
            var full = s.Replace(":", string.Empty, StringComparison.Ordinal);
            var withoutLeadingZero = full[0] == '0' ? full[1..] : full;
            return full.StartsWith(digits, StringComparison.Ordinal) || digits[0] != '0' && withoutLeadingZero.StartsWith(digits, StringComparison.Ordinal);
        }).ToList();
    }

    // The chip of a time of day against what is taken that day. Busy: the moment itself lies in a stretch (the start inclusive, the end not — a class may begin when the last one ends).
    // Crossing: the moment is free but a class of durationMinutes would run into a stretch that starts after it. Without a duration the length is one minute, so only the
    // moment itself counts.
    public static TimeChipState StateOf(string time, int durationMinutes, IReadOnlyList<TimeBusySpan>? busy)
        => busy is null or { Count: 0 } ? TimeChipState.Free
            : SpanAt(time, busy) is not null ? TimeChipState.Busy
            : SpanCrossed(time, durationMinutes, busy) is not null ? TimeChipState.Crossing
            : TimeChipState.Free;

    public static TimeBusySpan? SpanAt(string time, IReadOnlyList<TimeBusySpan>? busy)
    {
        var minutes = MinutesOf(time);
        return busy?.FirstOrDefault(s => s.FromMinutes <= minutes && minutes < s.ToMinutes);
    }

    // The first stretch that begins after the moment and before a class of this length would end.
    public static TimeBusySpan? SpanCrossed(string time, int durationMinutes, IReadOnlyList<TimeBusySpan>? busy)
    {
        var minutes = MinutesOf(time);
        var end = minutes + Math.Max(1, durationMinutes);
        return busy?.Where(s => s.FromMinutes > minutes && s.FromMinutes < end).OrderBy(s => s.FromMinutes).FirstOrDefault();
    }

    // Over several days (D52-X42): the chip is struck when it is taken on ANY of them, and toned when it is free on all of them but a class of the chosen length would run into a stretch on one.
    public static TimeChipState StateOverDays(string time, int durationMinutes, IReadOnlyList<TimeBusyDay>? days)
    {
        if (days is null or { Count: 0 })
            return TimeChipState.Free;

        var states = days.Select(d => StateOf(time, durationMinutes, d.Spans)).ToList();
        return states.Contains(TimeChipState.Busy) ? TimeChipState.Busy : states.Contains(TimeChipState.Crossing) ? TimeChipState.Crossing : TimeChipState.Free;
    }

    // The days on which the time itself is taken, each with the stretch that holds it, in the order the days were given.
    public static IReadOnlyList<(TimeBusyDay Day, TimeBusySpan Span)> TakenOn(string time, IReadOnlyList<TimeBusyDay>? days)
        => days is null ? [] : [.. days.Select(d => (Day: d, Span: SpanAt(time, d.Spans))).Where(x => x.Span is not null).Select(x => (x.Day, x.Span!))];

    // The first stretch that a class starting at the time would run into, on any day.
    public static TimeBusySpan? CrossedOn(string time, int durationMinutes, IReadOnlyList<TimeBusyDay>? days)
        => days?.Select(d => SpanCrossed(time, durationMinutes, d.Spans)).Where(s => s is not null).OrderBy(s => s!.FromMinutes).FirstOrDefault();

    public static int MinutesOf(string time)
        => int.Parse(time.AsSpan(0, 2), CultureInfo.InvariantCulture) * 60 + int.Parse(time.AsSpan(3, 2), CultureInfo.InvariantCulture);

    public static string Format(int hour, int minute)
        => string.Create(CultureInfo.InvariantCulture, $"{hour:00}:{minute:00}");

    private static bool IsClockTime(string value)
        => value.Length == 5 && value[2] == ':' && TryParse(value, 1, out _, out _);
}
