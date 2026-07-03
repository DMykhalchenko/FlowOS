using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Shared event-feed item for the role feeds (teacher own-schedule, host studio-schedule).
// The student feed keeps its own DTO; this one adapts the shared FeedSlotDto projection.
public sealed record FeedEventItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string InstructorDisplayName,
    int CapacityTotal = 0,
    int? CapacityBooked = null,
    string? InstructorPhotoUrl = null,
    string? StudioPhotoUrl = null,
    string? Location = null,
    Guid? BookingId = null,
    string? DisciplineElement = null) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => DisciplineElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
}
