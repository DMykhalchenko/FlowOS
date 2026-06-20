namespace FlowOS.Web.Components.Shared;

// Base UI contract for FlowFeed<TItem>. Event-specific properties live in IEventFeedItem.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset FeedTime { get; }
    string? AccentElement { get; }
}
