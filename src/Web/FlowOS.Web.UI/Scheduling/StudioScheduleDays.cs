// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Scheduling;

// The strip of seven studio days a public page's schedule is read by — the phone's «Розклад» sheet (SpaceSched) and the
// desktop's «Розклад» tab (DeskSpacePublic) draw the same days from the same rule, so a day chosen on one reads the same
// on the other.
public static class StudioScheduleDays
{
    public const int DaysInStrip = 7;

    public static IReadOnlyList<DateTime> Strip(StudioTime studioTime) =>
        Enumerable.Range(0, DaysInStrip).Select(offset => studioTime.Today.AddDays(offset)).ToList();

    // The requested day when it is one of the seven; otherwise the first day that has classes; otherwise today.
    public static DateTime Selected(StudioPublicHome home, StudioTime studioTime, string? requested)
    {
        var days = Strip(studioTime);
        return DateTime.TryParseExact(requested, IsoFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) && days.Contains(parsed.Date)
            ? parsed.Date
            : days.FirstOrDefault(day => HasClasses(home, studioTime, day), studioTime.Today);
    }

    public static IReadOnlyList<AvailableSlotDto> RowsOn(StudioPublicHome home, StudioTime studioTime, DateTime day) => home.UpcomingSlots
        .Where(slot => studioTime.ToDisplay(slot.StartUtc).Date == day)
        .OrderBy(slot => slot.StartUtc)
        .ThenBy(slot => slot.Id) // #11449
        .ToList();

    public static bool HasClasses(StudioPublicHome home, StudioTime studioTime, DateTime day) =>
        home.UpcomingSlots.Any(slot => studioTime.ToDisplay(slot.StartUtc).Date == day);

    public static string Iso(DateTime day) => day.ToString(IsoFormat, CultureInfo.InvariantCulture);

    public static bool IsWeekend(DateTime day) => day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;

    public static string DayName(DateTime day) => CultureInfo.CurrentCulture.DateTimeFormat.GetAbbreviatedDayName(day.DayOfWeek);

    private const string IsoFormat = "yyyy-MM-dd";
}
