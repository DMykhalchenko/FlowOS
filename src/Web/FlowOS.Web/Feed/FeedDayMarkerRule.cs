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
//   · «Нові учні» / «Discover» are RELATIONSHIP feeds — "new" is a sort order, not an instant. A day marker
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
         // #3183 — the Unlock-Pro affordance carries no rows at all (its assist card is its whole content),
         // so it has no clock to divide by.
         FeedRole.ProUpgrade];

    // Актуальне is a NAMED EXCEPTION, and naming it is more honest than dressing it up as derived. Its
    // window is a week EITHER WAY — fourteen days — so any "longer than a week" arithmetic would sweep it
    // in, which is exactly the noise the rule exists to avoid: its rows already read (yesterday/today/
    // tomorrow as words, a weekday for the days after), and a divider every few rows there is furniture.
    // The first version of this rule got that wrong, and the test caught it before the feed did.
    private static readonly HashSet<FeedRole> NoMarkers = [.. Timeless, FeedRole.Student];

    private const int AWeek = 7;

    public static bool ShouldMarkDays(FeedRole role, DateTimeOffset from, DateTimeOffset to)
        => !NoMarkers.Contains(role) && (to - from).TotalDays > AWeek;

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
