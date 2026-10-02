// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Student;

namespace FlowOS.Web.Feed;

// #6833 — «Актуальне» shows a repeated tracked class once. A class that repeats is the same title, taught by
// the same person, at the same studio; the fold keeps its NEAREST occurrence and records how many further
// ones it hid (IEventFeedItem.SeriesMore → «ще N»). It folds tracked (followed) rows only — a row the
// viewer booked is a commitment and is never hidden (page-canon §6), so `keepSlots` exempts those.
internal static class FeedSeriesCollapse
{
    public static IReadOnlyList<IEventFeedItem> Collapse(
        IReadOnlyList<IEventFeedItem> tracked, IReadOnlySet<Guid> keepSlots)
    {
        var folded = new List<IEventFeedItem>(tracked.Count);
        foreach (var series in tracked.Where(t => !keepSlots.Contains(t.Id)).GroupBy(SeriesKey))
        {
            var ordered = series.OrderBy(i => i.StartUtc).ToList();
            folded.Add(ordered.Count == 1 ? ordered[0] : WithMore(ordered[0], ordered.Count - 1));
        }

        folded.AddRange(tracked.Where(t => keepSlots.Contains(t.Id)));
        return folded;
    }

    private static (string Title, string Teacher, string Studio) SeriesKey(IEventFeedItem i) =>
        (i.Title.Trim().ToUpperInvariant(), (i.InstructorName ?? string.Empty).Trim().ToUpperInvariant(), i.StudioName.Trim().ToUpperInvariant());

    private static IEventFeedItem WithMore(IEventFeedItem item, int more) => item switch
    {
        FeedEventItemDto d => d with { SeriesMore = more },
        StudentFeedItemDto d => d with { SeriesMore = more },
        DiscoverySlotFeedItemDto d => d with { SeriesMore = more },
        _ => item,
    };
}
