// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

// #2481 — THE DAY DIVIDER'S RULE, and the rule is the whole of the change.
//
// A row already says WHEN IT IS: `FlowCard` renders yesterday/today/tomorrow as words, the next few days as
// a weekday, and **everything older than yesterday as a date**. The scroll-back was never ambiguous per
// row. What it lacked was STRUCTURE — in a cell that spans 90 days («Оплати») or a year («Клієнти»), dozens
// of rows carry the same date and the eye cannot see where one day ends and the next begins.
//
// So a divider says WHERE THE DAY ENDS, and it is DERIVED, never declared: there is no list of "cells that
// get dates" anywhere. It appears exactly where two consecutive rows fall on different days, in a cell that
// is a window longer than a week. Everything else follows from that and needs no maintenance:
//
//   · Актуальне is a week either way → no dividers. Its rows already read; one every few rows is furniture.
//   · «Учні» / «Discover» are RELATIONSHIP feeds — "new" is a sort order, not an instant. A day marker
//     there would impose an axis the cell does not have, the same lie as `03:39` on a T-shirt (#2512).
//   · A row that does not know when it is (`HasTime: false`) is never given a day.
//
// Pure and static so the rule can be tested as a rule, rather than inferred from markup.
internal static class FeedDayMarkerRule
{
    // Feeds whose order is a relationship or a catalogue, not a clock.
    private static readonly HashSet<FeedRole> Timeless =
        [FeedRole.NewStudents, FeedRole.Discover, FeedRole.Practitioners, FeedRole.Products, FeedRole.Favorites,
         // #3731 — same shape as Products: a MembershipPlan carries no timestamp anywhere.
         FeedRole.MembershipPlans,
         // #6237 — a student's own requests, every status, ordered by when they were SENT: a mix of past and
         // future windows with no «зараз» to place them against, so no day dividers and no period picker.
         FeedRole.StudentInterest];

    // #6190 — FlowFeedToolbar's period scope («Сьогодні · Тиждень · Усе») used a separate, narrower
    // 3-role allowlist (`HasTimelineAxis`) for the same question this class already answers: does the
    // cell's order come from a clock? A cell not in Timeless already gets day dividers precisely because
    // its rows carry real occurrence timestamps — that IS a «зараз» axis. Exposing the same split here
    // means FeedPage's period gate cannot drift from the day-divider gate again, because it is the same
    // set rather than a second, hand-kept one.
    internal static bool HasTimelineAxis(FeedRole role) => !Timeless.Contains(role);

    // Актуальне is a NAMED EXCEPTION, and naming it is more honest than dressing it up as derived. Its
    // window is a week EITHER WAY — fourteen days — so any "longer than a week" arithmetic would sweep it
    // in, which is exactly the noise the rule exists to avoid: its rows already read (yesterday/today/
    // tomorrow as words, a weekday for the days after), and a divider every few rows there is furniture.
    // The first version of this rule got that wrong, and the test caught it before the feed did.
    private static readonly HashSet<FeedRole> NoMarkers = [.. Timeless, FeedRole.Student];

    private const int AWeek = 7;

    // #5944 — the DENSITY term, and the rule was blind to it until now. The window said a cell qualifies
    // for dividers by being longer than a week, which is a statement about the RANGE and none at all about
    // whether the days in it group anything. Measured on a live host feed: «Клієнти» rendered 60 dividers
    // for 63 rows — a ratio of .95, one divider per row, each a date plus a hairline at full strength while
    // the rows around it had receded to .68. The furniture outshouted the content it separated. That is not
    // an edge case, it is the ordinary shape of a small studio: one client a day, one payment a day. The
    // rule's own comment above says dividers exist because "dozens of rows carry the same date" — the common
    // case is the opposite one, and nothing here noticed.
    //
    // A divider that groups fewer than two rows groups nothing. That is the definition of grouping, not a
    // threshold chosen by eye, which is why it can be stated as a rule.
    private const int RowsThatMakeADay = 2;

    // The gate is per CELL, not per day, and that is the load-bearing choice. Suppressing the divider on
    // each lone day individually would leave a cell where day A (three rows) is marked and day B (one row)
    // is not — and B's row then reads as a continuation of A, because the only thing that ever said "the day
    // changed" has gone silent exactly where the change happened. A boundary that appears only sometimes is
    // worse than one that is always furniture: it is furniture that also lies. So dividers are all-or-nothing
    // for the cell, and they are ON as soon as ANY day in it genuinely groups — at that point the boundaries
    // carry real structure and omitting them would be the error.
    public static bool ShouldMarkDays(
        FeedRole role, DateTimeOffset from, DateTimeOffset to, IReadOnlyList<IFeedItem> rows, StudioTime studioTime)
        => !NoMarkers.Contains(role)
           && (to - from).TotalDays > AWeek
           && SomeDayGroupsMoreThanOneRow(rows, studioTime);

    private static bool SomeDayGroupsMoreThanOneRow(IReadOnlyList<IFeedItem> rows, StudioTime studioTime)
    {
        var perDay = new Dictionary<DateTime, int>();
        foreach (var row in rows)
        {
            // A row that does not know when it is belongs to no day, so it can neither be grouped nor make
            // a day dense — the same guard DayLabel applies, for the same reason.
            if (!row.HasTime)
                continue;

            var day = studioTime.ToDisplay(row.FeedTime).Date;
            var count = perDay.GetValueOrDefault(day) + 1;
            if (count >= RowsThatMakeADay)
                return true;

            perDay[day] = count;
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
        if (i > 0 && rows[i - 1].HasTime && studioTime.ToDisplay(rows[i - 1].FeedTime).Date == day)
            return null;

        return day.ToString("d MMMM", CultureInfo.CurrentUICulture);
    }
}
