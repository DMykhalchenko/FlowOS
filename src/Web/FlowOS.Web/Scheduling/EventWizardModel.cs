// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

public enum EventRepeat
{
    Once = 0,
    Weekly = 1,
    Custom = 2,
}

public enum EventSeriesEnd
{
    Count = 0,
    Until = 1,
}

// What a step refuses to move past (D45): one value per rule, so the screen can put each message under its own field.
public enum WhenError
{
    StartInPast,
    SeriesCountInvalid,
    SeriesUntilInvalid,
}

// #7317 — the state of the event wizard. It grows one step at a time: each step moves the fields it touches here from the flat form, and the rules that
// decide whether a step may be left live here too, so they are tested without a page. Times are the STUDIO's wall clock (StudioTime), never UTC: the
// caller hands in "now" in that frame, and converts to an instant at the one place the class is saved.
public sealed class EventWizardModel
{
    public static readonly IReadOnlyList<int> DurationChoices = [45, 60, 75, 90];

    public const int DefaultDurationMinutes = 60;
    public const int DefaultSeriesCount = 8;
    public const int MaxSeriesCount = CreateSlotSeriesHandler.MaxOccurrences;

    public DateOnly Date { get; set; }
    public TimeOnly Start { get; set; }
    public int DurationMinutes { get; set; } = DefaultDurationMinutes;

    public EventRepeat Repeat { get; set; } = EventRepeat.Once;

    // Only read for EventRepeat.Custom: «Щотижня» is weekly with the default count, «Свій» opens the two choices the series command already has.
    public RecurrenceFrequency Frequency { get; set; } = RecurrenceFrequency.Weekly;
    public EventSeriesEnd SeriesEnd { get; set; } = EventSeriesEnd.Count;
    public int? SeriesCount { get; set; } = DefaultSeriesCount;
    public DateOnly? SeriesUntil { get; set; }

    public DateTime StartLocal => Date.ToDateTime(Start);

    public DateTime EndLocal => StartLocal.AddMinutes(DurationMinutes);

    public TimeOnly EndTime => TimeOnly.FromDateTime(EndLocal);

    public bool EndsNextDay => DateOnly.FromDateTime(EndLocal) != Date;

    public bool IsSeries => Repeat != EventRepeat.Once;

    // The same suggestion the flat form makes: the next full hour in the studio, which is a time that has not passed (#3750).
    public static EventWizardModel CreateDefault(DateTime studioNow)
    {
        var start = studioNow.Date.AddHours(studioNow.Hour + 1);
        return new EventWizardModel { Date = DateOnly.FromDateTime(start), Start = TimeOnly.FromDateTime(start) };
    }

    // Monday to Sunday of the week the day belongs to — the strip of step 2.
    public static IReadOnlyList<DateOnly> WeekOf(DateOnly day)
    {
        var monday = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        return [.. Enumerable.Range(0, 7).Select(monday.AddDays)];
    }

    public bool IsInWeekOf(DateOnly today) => WeekOf(today).Contains(Date);

    // The moment of the date change keeps the time of day and the duration — only the day moves (#7170).
    public void MoveToDate(DateOnly date) => Date = date;

    public IReadOnlyList<WhenError> ValidateWhen(DateTime studioNow)
    {
        var errors = new List<WhenError>();

        // The domain refuses a class that has already started (schedule.slot_start_in_past); the minute is the granularity a person reads.
        var now = new DateTime(studioNow.Year, studioNow.Month, studioNow.Day, studioNow.Hour, studioNow.Minute, 0);
        if (StartLocal < now)
            errors.Add(WhenError.StartInPast);

        if (Repeat != EventRepeat.Custom)
            return errors;

        if (SeriesEnd == EventSeriesEnd.Count)
        {
            if (SeriesCount is not { } count || count < 1 || count > MaxSeriesCount)
                errors.Add(WhenError.SeriesCountInvalid);
        }
        else if (SeriesUntil is not { } until || until < Date)
        {
            errors.Add(WhenError.SeriesUntilInvalid);
        }

        return errors;
    }
}
