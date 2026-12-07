// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.HallSeeks;

namespace FlowOS.Web.Leasing;

// «Вікно звільнилося» (D52-X63u, #12320 layer 9): a freed window tells a teacher only when it holds a whole occurrence of the request — in the future, on a day they asked for, and wide enough for the duration
// at one of the starts a host may offer (the asked one, or the half hour after it; for a part of the day, the same hour the host's offer is priced at). A window that merely touches the part of the day is not a match.
internal static class HallSeekWindowFit
{
    public static bool Holds(HallSeekWhen when, HallSeekDuration duration, DateTimeOffset startUtc, DateTimeOffset endUtc, DateTimeOffset now, TimeZoneInfo zone)
    {
        if (startUtc <= now || endUtc <= startUtc)
            return false;

        var start = TimeZoneInfo.ConvertTime(startUtc, zone);
        var end = TimeZoneInfo.ConvertTime(endUtc, zone);
        if (start.Date != end.Date || (when.Days & DayOf(start.DayOfWeek)) == 0)
            return false;

        var minutes = (int)duration;
        return SpaceHallSeekClient.StartOptions(when).Any(option =>
            TimeOnly.FromDateTime(start.DateTime) <= option && option.AddMinutes(minutes) <= TimeOnly.FromDateTime(end.DateTime) && option.AddMinutes(minutes) > option);
    }

    private static HallSeekDays DayOf(DayOfWeek day) => day switch
    {
        DayOfWeek.Monday => HallSeekDays.Monday,
        DayOfWeek.Tuesday => HallSeekDays.Tuesday,
        DayOfWeek.Wednesday => HallSeekDays.Wednesday,
        DayOfWeek.Thursday => HallSeekDays.Thursday,
        DayOfWeek.Friday => HallSeekDays.Friday,
        DayOfWeek.Saturday => HallSeekDays.Saturday,
        _ => HallSeekDays.Sunday,
    };
}
