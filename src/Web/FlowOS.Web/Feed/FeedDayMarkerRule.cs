// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// #2481 — THE DAY DIVIDER'S RULE; widened by #6862, which removed the relative-day word from every row.
//
// A row says its TIME and nothing else: the day word under it (yesterday/today/weekday/date) is gone, so the
// divider is the ONLY place a date appears. It is DERIVED, never declared — there is no list of "cells that
// get dates" anywhere. A cell with a clock gets a divider at the first row of each day exactly when its
// rows span two or more distinct days. Everything else follows from that and needs no maintenance:
//
//   · «Учні» / «Discover» are RELATIONSHIP feeds — "new" is a sort order, not an instant. A day marker
//     there would impose an axis the cell does not have, the same lie as `03:39` on a T-shirt (#2512).
//   · A row that does not know when it is (`HasTime: false`) is never given a day.
//   · The window-longer-than-a-week gate, the Актуальне/Student exceptions and #5944's density gate are
//     RETIRED: each assumed the row already carried its own date. #5944's "a divider that groups fewer
//     than two rows is furniture" is restated in the spec, not silently dropped — without the day word, a
//     lone-row day's divider is the only carrier of that row's date.
//
// Pure and static so the rule can be tested as a rule, rather than inferred from markup.
internal static class FeedDayMarkerRule
{
    // Feeds whose order is a relationship or a catalogue, not a clock.
    private static readonly HashSet<FeedRole> Timeless =
        [FeedRole.NewStudents, FeedRole.Practitioners, FeedRole.Products, FeedRole.Favorites,
         // #6237 — a student's own requests, every status, ordered by when they were SENT: a mix of past and
         // future windows with no «зараз» to place them against, so no day dividers and no period picker.
         FeedRole.StudentInterest,
         // #6948 — «Довіра» → «Підсумок»: a direction per role, not events on a clock. «Історія актів» (the
         // acts themselves, each with an instant) is deliberately NOT here and keeps both.
         FeedRole.Trust,
         // #7354 — «Оплати → Оренда» groups its history by week itself and its window is the month, not the period scope.
         FeedRole.RentLedger];

    // #6190 — FlowFeedToolbar's period scope («Сьогодні · Тиждень · Усе») used a separate, narrower
    // 3-role allowlist (`HasTimelineAxis`) for the same question this class already answers: does the
    // cell's order come from a clock? A cell not in Timeless already gets day dividers precisely because
    // its rows carry real occurrence timestamps — that IS a «зараз» axis. Exposing the same split here
    // means FeedPage's period gate cannot drift from the day-divider gate again, because it is the same
    // set rather than a second, hand-kept one.
    internal static bool HasTimelineAxis(FeedRole role) => !Timeless.Contains(role);

    // The gate is per CELL, not per day: once a cell qualifies, EVERY day in it is marked, because a boundary
    // that appears only sometimes is worse than one that is always there — a row after the silent one would
    // read as a continuation of the day above it.
    public static bool ShouldMarkDays(FeedRole role, IReadOnlyList<IFeedItem> rows, StudioTime studioTime)
        => HasTimelineAxis(role) && (DatesASingleDay(role) ? rows.Any(r => r.HasTime) : SpansTwoDistinctDays(rows, studioTime));

    // #11665, owner 28.11 — the teacher's «Запити» is dated even when every request falls on one day: no period line names that day, and an unanswered request must
    // say which day it asks for. The one named cell; every other keeps the two-day gate.
    private static bool DatesASingleDay(FeedRole role) => role == FeedRole.SessionInterest;

    private static bool SpansTwoDistinctDays(IReadOnlyList<IFeedItem> rows, StudioTime studioTime)
    {
        DateTime? first = null;
        foreach (var row in rows)
        {
            // A row that does not know when it is belongs to no day — the same guard DayLabel applies.
            if (!row.HasTime)
                continue;

            var day = studioTime.ToDisplay(row.FeedTime).Date;
            if (first is null)
                first = day;
            else if (day != first)
                return true;
        }

        return false;
    }

    // The label for row i, or null when it shares its day with the row above it.
    //
    // The frame is the STUDIO's, via StudioTime — not the server's (#3058). `ToLocalTime()` here answered in
    // the container's zone (UTC), and this is the one place where the wrong frame does not merely print a
    // wrong hour: it decides WHICH DAY a row belongs to, so a 00:30 Kyiv row folds into the previous date
    // and the divider lands between the wrong two rows. The class is static, so the zone arrives as an
    // argument rather than a hidden ambient — that also keeps the rule testable as a rule.
    public static string? DayLabel(IReadOnlyList<IFeedItem> rows, int i, StudioTime studioTime)
    {
        if (!rows[i].HasTime)
            return null;

        var day = studioTime.ToDisplay(rows[i].FeedTime).Date;

        // Compare against the nearest TIMED row above, not just the one directly above: a row with no time
        // belongs to no day, so skipping over it must not restart the day it sits inside.
        for (var j = i - 1; j >= 0; j--)
        {
            if (!rows[j].HasTime)
                continue;

            if (studioTime.ToDisplay(rows[j].FeedTime).Date == day)
                return null;

            break;
        }

        // The divider is the only date a row carries now, and «Клієнти» looks a year back — so a date outside
        // the studio's current year names its year, or "5 липня" would mean two different days.
        var format = day.Year == studioTime.Today.Year ? "d MMMM" : "d MMMM yyyy";
        return day.ToString(format, CultureInfo.CurrentUICulture);
    }

    // The divider's two halves, as the boards draw them: the day word on the left («Сьогодні», «Завтра», else the
    // weekday), the date on the right. Today and tomorrow carry the weekday in the date («пн, 12 жовтня») because
    // the word does not; a weekday word is not repeated. Called only for a row DayLabel marked.
    public static (string Word, string Date) DayParts(
        IReadOnlyList<IFeedItem> rows, int i, StudioTime studioTime, string todayWord, string tomorrowWord)
    {
        var day = studioTime.ToDisplay(rows[i].FeedTime).Date;
        var today = studioTime.Today.Date;
        var culture = CultureInfo.CurrentUICulture;
        var date = day.Year == today.Year ? "d MMMM" : "d MMMM yyyy";

        if (day == today)
            return (todayWord, day.ToString("ddd, " + date, culture));

        if (day == today.AddDays(1))
            return (tomorrowWord, day.ToString("ddd, " + date, culture));

        return (culture.TextInfo.ToTitleCase(day.ToString("dddd", culture)), day.ToString(date, culture));
    }
}
