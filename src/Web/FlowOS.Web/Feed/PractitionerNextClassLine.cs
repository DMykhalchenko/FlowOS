// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// #8239 (board ActualPractitioners, owner 2026-10-28) — the one line a person's card carries for their nearest class: «сьогодні, 19:00 · Вечірня віньяса».
// The day is read in the STUDIO's frame, not the server's (FeedDayMarkerRule, #3058): the same instant is two different days on either side of midnight.
internal static class PractitionerNextClassLine
{
    public static string Format(PractitionerClassDto next, StudioTime studioTime, string todayWord, string tomorrowWord)
    {
        var culture = CultureInfo.CurrentUICulture;
        var start = studioTime.ToDisplay(next.StartUtc);
        var day = start.Date;
        var today = studioTime.Today.Date;

        var when = day == today
            ? todayWord.ToLower(culture)
            : day == today.AddDays(1)
                ? tomorrowWord.ToLower(culture)
                : day.ToString(day.Year == today.Year ? "ddd, d MMMM" : "ddd, d MMMM yyyy", culture);

        return $"{when}, {start.ToString("HH:mm", culture)} · {next.Title}";
    }
}
