// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Base UI contract for a feed item rendered by the Стрічка drum (FeedPage). Event-specific
// properties live in IEventFeedItem.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset FeedTime { get; }
    // The row's own accent (component-canon §6): the discipline of the CLASS being shown, never the
    // teacher's. FlowCard draws the row's `fc-card--<element>` accent and its ambient nebula field from
    // this alone.
    string? AccentElement { get; }

    // #6139 — the teacher's own accumulated-discipline light (avatar-nebula-ring.md: "the person's
    // accumulated light ... NOT the discipline of the current event/card"), separate from AccentElement.
    // Defaults to null, which tells FlowCard no per-instructor aura is available for this row yet and it
    // should fall back to the row's own AccentElement (today's behaviour, unchanged) rather than render a
    // neutral avatar. A source that resolves the teacher's real discipline distribution overrides this.
    string? InstructorElement => null;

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
