using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.ContentHub;

// Adapts ContentPageListItemDto to IEventFeedItem for FlowCard rendering in the admin content hub list.
// StudioName carries the page status; FeedTime = PublishedAt when available, otherwise UpdatedAt.
public sealed record ContentPageFeedItem(ContentPageListItemDto Page) : IEventFeedItem
{
    Guid IFeedItem.Id                        => Page.Id;
    string IFeedItem.Title                   => Page.Title;
    DateTimeOffset IFeedItem.FeedTime        => Page.PublishedAt ?? Page.UpdatedAt;
    string? IFeedItem.AccentElement          => null;
    DateTimeOffset IEventFeedItem.StartUtc   => Page.PublishedAt ?? Page.UpdatedAt;
    DateTimeOffset IEventFeedItem.EndUtc     => Page.UpdatedAt;
    string? IEventFeedItem.InstructorName    => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl    => null;
    string IEventFeedItem.StudioName         => Page.Status;
    string? IEventFeedItem.Location          => null;
    int IEventFeedItem.CapacityTotal         => 0;
    int? IEventFeedItem.CapacityBooked       => null;
    Guid? IEventFeedItem.BookingId           => null;
}
