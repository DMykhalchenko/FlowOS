namespace FlowOS.Web.Components.Shared;

// Base UI contract for a feed item rendered by the Стрічка drum (FeedPage). Event-specific
// properties live in IEventFeedItem.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset FeedTime { get; }
    string? AccentElement { get; }

    // Feed-TYPE discriminator (schedule / payment / student / …). Drives per-feed-type colour on
    // surfaces the discipline AccentElement can't express (e.g. the calendar month-grid lines, §5).
    FeedItemKind Kind { get; }
}
