// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// THE DOOR TO THE TRUST FORM (#2601).
//
// The only surface where a human enters a trust signal had no entry point anywhere in the app: the
// route existed, and nothing linked to it, so the form was reachable only by typing a GUID into the
// address bar. #2595 made it openable; this makes it findable. Trust is the load-bearing idea of the
// product, and its one human input was, in practice, reachable by nobody.
//
// It is a row in «Актуальне» rather than a badge or a notification because Актуальне IS the commitment
// axis (page-canon §6): a sealed act you were present at is a commitment that still asks something of
// you, and its FeedTime is the moment it was sealed — so it lands just below «зараз», exactly where the
// class you have just walked out of belongs. The 24h window means the row is its own urgency; it needs
// no badge. When the window closes or the reflection is given, the act stops being pending and the row
// simply is not there — the feed shows what is true, and nothing has to remember to clear it.
public sealed record TrustReflectionFeedItem(
    Guid OccurrenceId,
    Guid SlotId,
    string ClassTitle,
    string StudioName,
    DateTimeOffset SealedAt,
    string? FaceRef = null,
    // D20-T1 (#12046): the row in «Потребує дії» names the class by the time it STARTED («вчора 19:00»); null when the class could not be read.
    DateTimeOffset? ClassStartsAt = null,
    DateTimeOffset? ClassEndsAt = null) : IEventFeedItem
{
    // The viewer's role in the class whose row this one replaced (DefaultActiveFeedStore.MergeReflections): without it the calendar has no dot for the day (#13889).
    public CalendarEventRole? Role { get; init; }
    CalendarEventRole? IEventFeedItem.CalendarRole => Role;

    Guid IFeedItem.Id => OccurrenceId;
    string IFeedItem.Title => ClassTitle;
    DateTimeOffset IFeedItem.FeedTime => SealedAt;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Trust;

    // #13889 — the row is the class, and the calendar places it by these: its own hours, not the moment it was closed (hours later, or the next day). Only the feed's order is FeedTime.
    DateTimeOffset IEventFeedItem.StartUtc => ClassStartsAt ?? SealedAt;
    DateTimeOffset IEventFeedItem.EndUtc => ClassEndsAt ?? SealedAt;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the trust question this row is a door to is about the person who TAUGHT the class; their
    // face (EventDetailDto.InstructorActorId, resolved by TrustReflectionFeedSource) fills the person slot.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    string IEventFeedItem.StudioName => StudioName;
    string? IEventFeedItem.Location => null;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
