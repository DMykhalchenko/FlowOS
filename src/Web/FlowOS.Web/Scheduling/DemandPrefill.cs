// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Scheduling;

// D25-D3, D25-D4 (#7469) — «Створити» on «Попит» opens the event wizard with what the group holds: ?days=wed&from=19:00&format=group from a request, ?discipline=<name> from a discipline.
// The wizard fills what it understands and the person may change any of it; a value it does not understand is left alone, never guessed.
public static class DemandPrefill
{
    // null when the query carries nothing the wizard can use, so the page keeps its own default.
    public static EventWizardModel? TryCreate(string? discipline, string? days, string? from, string? format, IReadOnlyList<PickerOption<string>> disciplines, StudioTime studio, DateTimeOffset nowUtc, string? onDate = null, string? atTime = null)
    {
        var model = EventWizardModel.CreateDefault(studio, nowUtc);
        var used = false;

        // The group's key is the discipline name the student declared; the wizard's own options are the taxonomy by that same name.
        if (!string.IsNullOrWhiteSpace(discipline) && disciplines.FirstOrDefault(d => d.Value.Equals(discipline.Trim(), StringComparison.OrdinalIgnoreCase)) is { } option)
        {
            model.Discipline = option.Value;
            used = true;
        }

        if (string.Equals(format, "individual", StringComparison.OrdinalIgnoreCase))
        {
            model.Type = EventType.Individual;
            used = true;
        }
        else if (string.Equals(format, "group", StringComparison.OrdinalIgnoreCase))
            used = true;

        // #10828 layer 7f-3b — a session request names one moment (?date=yyyy-MM-dd&time=HH:mm on the studio clock); it wins over a weekly pattern.
        if (DateOnly.TryParseExact(onDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
        {
            model.Date = exact;
            if (TimeOnly.TryParseExact(atTime, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
                model.Start = at;
            used = true;
        }
        else if (TryFirstDay(days, out var day))
        {
            var time = TimeOnly.TryParseExact(from, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) ? parsed : model.Start;
            var now = studio.ToDisplay(nowUtc).DateTime;
            var today = DateOnly.FromDateTime(now);
            var date = Enumerable.Range(0, 8).Select(today.AddDays).First(d => d.DayOfWeek == day && d.ToDateTime(time) > now);

            model.Date = date;
            model.Start = time;
            used = true;
        }

        return used ? model : null;
    }

    // The first day of ?days=mon,tue,… the wizard knows; the others wait for a model that holds a weekly pattern.
    private static bool TryFirstDay(string? days, out DayOfWeek day)
    {
        foreach (var code in (days ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            DayOfWeek? parsed = code.ToLowerInvariant() switch
            {
                "mon" => DayOfWeek.Monday,
                "tue" => DayOfWeek.Tuesday,
                "wed" => DayOfWeek.Wednesday,
                "thu" => DayOfWeek.Thursday,
                "fri" => DayOfWeek.Friday,
                "sat" => DayOfWeek.Saturday,
                "sun" => DayOfWeek.Sunday,
                _ => null,
            };
            if (parsed is { } value)
            {
                day = value;
                return true;
            }
        }

        day = default;
        return false;
    }
}
