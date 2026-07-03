namespace FlowOS.Web.Components.Shared;

// Base UI contract for a feed item rendered by the Стрічка drum (FeedPage). Event-specific
// properties live in IEventFeedItem.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset FeedTime { get; }
    string? AccentElement { get; }
}
