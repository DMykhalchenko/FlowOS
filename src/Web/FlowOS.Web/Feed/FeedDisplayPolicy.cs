// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// What a feed cell paints while it loads — the decision FeedPage's top render branch makes, extracted
// so it is provable in isolation (#3192). The bug it fixes: the pre-skeleton window of an initial load
// used to fall through to the cell's empty-state, so a feed that was merely still loading flashed its
// «порожньо»/assist barrel before its rows arrived — it read as an empty feed, not a loading one. The
// invariant: a still-loading cell with no prior rows to hold is in the loading placeholder, NEVER the
// empty-state; that «порожньо» is reserved for a cell that has finished loading and genuinely has none.
internal static class FeedDisplayPolicy
{
    // The cell is mid-load AND has nothing already on screen to keep — an initial load, or an empty
    // cell reloading. It shows a loading placeholder (the skeleton once armed, otherwise nothing) and
    // must not fall through to the empty-state below it. A switch that still holds its previous rows
    // (itemCount > 0) is deliberately NOT here: it keeps showing them until the new rows land, so the
    // swap is seamless with no blank flash (#2711).
    public static bool ShowsLoadingPlaceholder(FeedState state, bool skeletonArmed, int itemCount)
        => state == FeedState.Loading && (skeletonArmed || itemCount == 0);

    // Within the placeholder, the pulsing skeleton is painted only once the show-delay has armed
    // (#2711); before that the cell is deliberately blank, so a load that finishes under the delay
    // never flashes a skeleton on and off.
    public static bool ShowsSkeleton(FeedState state, bool skeletonArmed, int itemCount)
        => ShowsLoadingPlaceholder(state, skeletonArmed, itemCount) && skeletonArmed;

    // #6388 — the period-narrowed line (page spec → *period-narrowed*) sits at the list's «зараз» end, where
    // the feed lands: whichever end holds the row nearest now. Not a fixed side — a later-first cell under a
    // forward period has it at the bottom, one under a backward period (rows behind «зараз») at the top — so
    // comparing the two ends needs neither the cell's order nor its period's direction. `rows` is non-empty.
    public static bool PeriodLineAtEnd(IReadOnlyList<IEventFeedItem> rows, DateTimeOffset now)
        => (rows[^1].FeedTime - now).Duration() < (rows[0].FeedTime - now).Duration();
}
