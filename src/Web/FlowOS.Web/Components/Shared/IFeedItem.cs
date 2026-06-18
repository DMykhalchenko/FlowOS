namespace FlowOS.Web.Components.Shared;

// UI contract for the FlowFeed<TItem> component.
// Placed in the Web layer — contains photo URLs and BookingId which are UI-only concerns.
public interface IFeedItem
{
    Guid Id { get; }
    string Title { get; }
    DateTimeOffset StartUtc { get; }
    DateTimeOffset EndUtc { get; }
    string? DisciplineElement { get; }
    int CapacityTotal { get; }
    int? CapacityBooked { get; }
    string? InstructorPhotoUrl { get; }
    string? StudioPhotoUrl { get; }
    string StudioName { get; }
    string? Location { get; }
    Guid? BookingId { get; }
}
