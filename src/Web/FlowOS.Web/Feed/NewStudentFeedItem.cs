using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A recently-established teacher→student edge projected as a feed item for the «Нові учні» ring.
// Adapts the relationship shape to IEventFeedItem so the Loader type contract stays uniform.
// StartUtc == EndUtc == EstablishedAt (no event duration); FeedPage detects FeedRole.NewStudents
// and renders a person card instead of FlowCard.
public sealed record NewStudentFeedItem(
    Guid StudentId,
    string DisplayName,
    string? PrimaryDiscipline,
    string? PrimaryElement,
    string? AvatarRef,
    DateTimeOffset EstablishedAt) : IEventFeedItem
{
    Guid IFeedItem.Id => StudentId;
    string IFeedItem.Title => DisplayName;
    DateTimeOffset IFeedItem.FeedTime => EstablishedAt;
    string? IFeedItem.AccentElement => PrimaryElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Student;
    DateTimeOffset IEventFeedItem.StartUtc => EstablishedAt;
    DateTimeOffset IEventFeedItem.EndUtc => EstablishedAt;
    string? IEventFeedItem.InstructorName => DisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => AvatarRef;
    string? IEventFeedItem.StudioPhotoUrl => null;
    string IEventFeedItem.StudioName => PrimaryDiscipline ?? string.Empty;
    string? IEventFeedItem.Location => null;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
