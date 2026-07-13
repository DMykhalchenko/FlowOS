using System.Globalization;
using FlowOS.Web.Components.Shared;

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
        [FeedRole.NewStudents, FeedRole.Discover, FeedRole.Practitioners, FeedRole.Products, FeedRole.Favorites];

    // Актуальне is a NAMED EXCEPTION, and naming it is more honest than dressing it up as derived. Its
    // window is a week EITHER WAY — fourteen days — so any "longer than a week" arithmetic would sweep it
    // in, which is exactly the noise the rule exists to avoid: its rows already read (yesterday/today/
    // tomorrow as words, a weekday for the days after), and a divider every few rows there is furniture.
    // The first version of this rule got that wrong, and the test caught it before the feed did.
    private static readonly HashSet<FeedRole> NoMarkers = [.. Timeless, FeedRole.Student];

    private const int AWeek = 7;

    public static bool ShouldMarkDays(FeedRole role, DateTimeOffset from, DateTimeOffset to)
        => !NoMarkers.Contains(role) && (to - from).TotalDays > AWeek;

    // The label for row i, or null when it shares its day with the row above it. Local time: a day boundary
    // is a boundary where the person is, not in UTC.
    public static string? DayLabel(IReadOnlyList<IFeedItem> rows, int i)
    {
        if (!rows[i].HasTime)
            return null;

        var day = rows[i].FeedTime.ToLocalTime().Date;
        if (i > 0 && rows[i - 1].HasTime && rows[i - 1].FeedTime.ToLocalTime().Date == day)
            return null;

        return day.ToString("d MMMM", CultureInfo.CurrentUICulture);
    }
}
