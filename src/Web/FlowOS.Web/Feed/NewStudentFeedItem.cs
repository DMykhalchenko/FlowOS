// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A recently-established teacher→student edge projected as a feed item for the «Нові учні» ring.
// Adapts the relationship shape to IEventFeedItem so the Loader type contract stays uniform.
// StartUtc == EndUtc == EstablishedAt (no event duration); FeedPage renders it through the standard
// FlowCard/.fd drum like every other group (#2417).
public sealed record NewStudentFeedItem(
    Guid StudentId,
    string DisplayName,
    string? PrimaryDiscipline,
    string? PrimaryElement,
    string? AvatarRef,
    DateTimeOffset EstablishedAt) : IEventFeedItem
{
    Guid IFeedItem.Id => StudentId;
    // Deliberately empty, not DisplayName (#2417) — the essence line already reads InstructorName
    // (DisplayName, below) as the person's name; a non-empty Title here would additionally satisfy
    // FlowCard.razor's _hasPractice check (InstructorName set AND Title set) and render the name a
    // second time as a "practice name" line. Search-by-name (FeedPage.Visible) still matches via
    // InstructorName, so this carries no functional loss.
    string IFeedItem.Title => string.Empty;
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
