// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Base UI contract for a feed item rendered by the Стрічка drum (FeedPage). Event-specific
// properties live in IEventFeedItem.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset FeedTime { get; }
    string? AccentElement { get; }

    // Whether this item HAS a time at all (#2512). Every projection until the shop catalogue stood on a
    // real instant — a payment's creation, an achievement's unlock, a page's last edit — so FlowCard
    // computed the row's clock unconditionally. A product has no timestamp anywhere in it, and rendering
    // one anyway would print "03:39" on a T-shirt. An item that does not know when may not pretend: say
    // so here, and the row shows no time and no day.
    bool HasTime => true;

    // Feed-TYPE discriminator (schedule / payment / student / …). Drives per-feed-type colour on
    // surfaces the discipline AccentElement can't express (e.g. the calendar month-grid lines, §5).
    FeedItemKind Kind { get; }
}
