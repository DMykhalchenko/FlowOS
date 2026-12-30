// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A tier whose value is identical on every loaded row is not row data (#5948). §6a already collapses a
// tier that carries NOTHING (the detail line of a row with no named instructor); this fires the same
// collapse on a tier that says the SAME thing everywhere — 63 «Клієнти» rows all reading «Активний»
// convey exactly as much as 63 rows reading nothing.
//
// Constancy is decided over the LOADED set, never the viewport or the search-filtered view: deciding it
// over what is on screen would make the eyebrow appear and vanish as the reader scrolls or types.
// Fewer than two rows is not a set with a constant — a lone row's eyebrow is its only context.
internal static class FeedEyebrowPolicy
{
    // #6845 — a projection whose eyebrow is its own subject (the bookings row's event title) opts out: a
    // constant value there is information nothing else on screen supplies. One such row keeps the tier.
    public static bool IsConstant(IReadOnlyList<IEventFeedItem> items)
        => !items.Any(i => i.EyebrowIsRowData) && IsConstant(items.Select(Key));

    public static bool IsConstant(IEnumerable<string> eyebrows)
    {
        string? first = null;
        var count = 0;
        foreach (var eyebrow in eyebrows)
        {
            first ??= eyebrow;
            if (eyebrow != first)
            {
                return false;
            }

            count++;
        }

        return count >= 2 && !string.IsNullOrEmpty(first);
    }

    // #8166 — the class row's question is not «is the eyebrow constant» (that needs two rows, so a lone row's studio is always named) but «do these rows come from more
    // than one studio»: DEC-370 item 3 / the spec name the studio only in a set that MIXES studios. A class with no studio (a teacher's own) is not a studio.
    public static bool MixesStudios(IEnumerable<IEventFeedItem> items)
        => items.Select(i => i.StudioName).Where(name => !string.IsNullOrWhiteSpace(name)).Distinct().Count() > 1;

    // The guest marker is part of the rendered eyebrow, so a set that differs only in it is not constant.
    private static string Key(IEventFeedItem item)
        => item.IsGuestInstructor ? $"{item.StudioName} · guest" : item.StudioName;
}
