// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// The two predicates a feed cell's rows pass through before they render — text and period. Both live
// here, not in FeedPage, because the header search (#6172) must match rows exactly as the cell it then
// opens will: a hit the cell filters out again is a result that lies about where it leads.
public static class FeedFilter
{
    public static bool MatchesText(IEventFeedItem item, string query) =>
        item.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        item.StudioName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        (item.InstructorName ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase) ||
        // #13873 — the name the row is drawn with: on «Оплати» it is the payer, who is in none of the three above.
        (item.ListRow?.Name ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase);

    // FlowFilter's «Дисципліна» (#8115): a row matches when its discipline slug is one of the chosen ones. A row that
    // carries no discipline matches none — narrowing by a discipline never keeps a class that has no practice. A class of two disciplines (D49-D8, #7669) matches either of them.
    public static bool MatchesDisciplines(IEventFeedItem item, IReadOnlySet<string> disciplines) =>
        (item.DisciplineKey is { } key && disciplines.Contains(key))
        || (item.SecondDisciplineKey is { } second && disciplines.Contains(second));

    // «Джерело» (D13-N5 as amended 03.11, #9446): the three sources a calendar or «Актуальне» row can come from. Nothing picked is all three on.
    public const string SourceMine = "mine";
    public const string SourceTeachers = "teachers";
    public const string SourceSpaces = "spaces";

    // A row of the viewer's own (booked, led, held by their space) is «Мої події»; one that arrived only through a follow is the followed teacher's or the followed space's.
    public static bool MatchesSources(IEventFeedItem item, IReadOnlySet<string> sources) =>
        sources.Count == 0 || item.CalendarSource switch
        {
            CalendarEventSource.FollowedTeacher => sources.Contains(SourceTeachers),
            CalendarEventSource.FollowedStudio => sources.Contains(SourceSpaces),
            CalendarEventSource.Nearby => true,
            _ => sources.Contains(SourceMine),
        };

    // #6239 — which cells' rows are FUTURE occurrences (a slot, a booking) vs PAST creation/relationship
    // timestamps (a payment, a client, an order, …). Named by EXCLUSION, the same shape as
    // FeedDayMarkerRule's own Timeless set: everything defaults forward (the shape #6172 shipped with,
    // and the correct one for the timeline/Discover/Favorites/Membership cells), and only the roles whose
    // FeedTime is a creation/relationship stamp are named backward. Deliberately NOT keyed off
    // the «Відбулося» past-mark, which ClassRowPolicy carries for timed classes only: a direction read from it
    // would be wrong for a Schedule row (PractitionerFeedItemDto) that declines the mark for an unrelated reason.
    private static readonly HashSet<FeedRole> BackwardRoles =
    [
        FeedRole.Payments, FeedRole.Clients, FeedRole.Orders, FeedRole.Enrollments,
        FeedRole.HostLeases,
    ];

    public static bool LooksForward(FeedRole role) => !BackwardRoles.Contains(role);

    // A row whose cell looks forward hasn't happened yet when it's still worth showing, so Today/Week look
    // FORWARD from «зараз»: Today ends at the studio's midnight (StudioTime — one configured zone, the
    // #3058 ruling), Week seven days on. A backward cell's rows carry a creation/relationship timestamp
    // that is always in the past (component-canon §6c / docs/ui/pages/me/feed/spec.md →
    // «Клієнти»/«Сторінки»), so a forward-only window drops virtually every row: Today/Week there look
    // BACKWARD from «зараз» instead — the last calendar day, the last seven days. All keeps every row,
    // either direction.
    public static bool InPeriod(
        IEventFeedItem item, FeedPeriod period, DateTimeOffset now, DateTimeOffset startOfToday, DateTimeOffset endOfToday, bool forward) =>
        period switch
        {
            FeedPeriod.Today => forward
                ? item.FeedTime > now && item.FeedTime < endOfToday
                : item.FeedTime <= now && item.FeedTime >= startOfToday,
            FeedPeriod.Week => forward
                ? item.FeedTime > now && item.FeedTime <= now.AddDays(7)
                : item.FeedTime <= now && item.FeedTime >= now.AddDays(-7),
            _ => true,
        };
}
