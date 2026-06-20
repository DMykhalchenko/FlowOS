namespace FlowOS.Web.Components.Shared;

// Event-flavoured feed item. FeedTime = StartUtc; AccentElement = DisciplineElement.
public interface IEventFeedItem : IFeedItem
{
    DateTimeOffset StartUtc { get; }
    DateTimeOffset EndUtc { get; }
    string? InstructorName { get; }
    string? InstructorPhotoUrl { get; }
    string? StudioPhotoUrl { get; }
    string StudioName { get; }
    string? Location { get; }
    int CapacityTotal { get; }
    int? CapacityBooked { get; }
    Guid? BookingId { get; }
}
