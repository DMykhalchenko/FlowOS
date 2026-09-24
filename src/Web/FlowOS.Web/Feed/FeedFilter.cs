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
        (item.InstructorName ?? string.Empty).Contains(query, StringComparison.OrdinalIgnoreCase);

    // Forward from «зараз»: Today ends at the studio's midnight (StudioTime — one configured zone, the
    // #3058 ruling), Week seven days on. All keeps every row, past included.
    public static bool InPeriod(IEventFeedItem item, FeedPeriod period, DateTimeOffset now, DateTimeOffset endOfToday) =>
        period switch
        {
            FeedPeriod.Today => item.FeedTime > now && item.FeedTime < endOfToday,
            FeedPeriod.Week => item.FeedTime > now && item.FeedTime <= now.AddDays(7),
            _ => true,
        };
}
