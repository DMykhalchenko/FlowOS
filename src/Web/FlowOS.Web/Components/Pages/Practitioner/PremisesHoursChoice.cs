// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Leasing.Application.Queries;

namespace FlowOS.Web.Components.Pages.Practitioner;

// #7359 (#8146, slice 5b-3) — «Години для оренди» as the premises wizard holds them until «Створити»: one of the owner's three presets, or seven rows of one's own. A day is
// open or closed; an open day has a span «HH:mm»–«HH:mm» on the half-hour grid of the rental, on the same local day (a window does not cross midnight, B-2). The Leasing
// domain asks again at the save; this only refuses what it can see.
public enum PremisesHoursPreset
{
    Daily = 0,
    Weekdays = 1,
    Custom = 2,
}

public sealed record PremisesDayHours(DayOfWeek Day, bool Open, string From, string To)
{
    // On the rental's half-hour grid: the domain refuses an evening that is off it, and the pickers only offer :00 and :30, so a pasted «09:10» is the one thing to catch here.
    public bool Valid => !Open || (TryMinutes(From, out var from) && TryMinutes(To, out var to) && from < to && from % 30 == 0 && to % 30 == 0);

    public static bool TryMinutes(string value, out int minutes)
    {
        minutes = 0;
        if (!TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            return false;

        minutes = time.Hour * 60 + time.Minute;
        return true;
    }
}

public sealed record PremisesHoursChoice(PremisesHoursPreset Preset, IReadOnlyList<PremisesDayHours> Days)
{
    // The week in the order a person reads it: Monday first.
    public static readonly DayOfWeek[] WeekOrder =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    public static PremisesHoursChoice Daily { get; } =
        new(PremisesHoursPreset.Daily, [.. WeekOrder.Select(d => new PremisesDayHours(d, true, "08:00", "22:00"))]);

    public static PremisesHoursChoice Weekdays { get; } =
        new(PremisesHoursPreset.Weekdays, [.. WeekOrder.Select(d => new PremisesDayHours(d, d is not (DayOfWeek.Saturday or DayOfWeek.Sunday), "09:00", "21:00"))]);

    // «Свої» starts from the rows of whatever preset was selected: looking at them must not lose anything.
    public PremisesHoursChoice AsCustom() => this with { Preset = PremisesHoursPreset.Custom };

    public PremisesHoursChoice WithDay(DayOfWeek day, Func<PremisesDayHours, PremisesDayHours> change) =>
        this with { Preset = PremisesHoursPreset.Custom, Days = [.. Days.Select(d => d.Day == day ? change(d) : d)] };

    // Valid: at least one open day, and every open day ends after it starts.
    public bool IsValid => Days.Any(d => d.Open) && Days.All(d => d.Valid);

    public IReadOnlyList<RentalDaySpanDto> ToSpans() =>
        [.. Days.Where(d => d.Open && d.Valid).Select(d =>
        {
            PremisesDayHours.TryMinutes(d.From, out var from);
            PremisesDayHours.TryMinutes(d.To, out var to);
            return new RentalDaySpanDto(d.Day, from, to);
        })];
}
