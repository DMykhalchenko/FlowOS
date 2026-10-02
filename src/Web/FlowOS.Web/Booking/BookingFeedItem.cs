// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Booking;

// Adapts a booking to IEventFeedItem for FlowCard rendering in the «Бронювання» cell (#2536).
//
// A booking is a COMMITMENT TO A CLASS, so what matters is when the CLASS is — that is when the operator
// can still act on it. FeedTime is therefore the class start, falling back to the request time when the
// slot cannot be resolved (a deleted class), so the row still sits somewhere honest rather than at the
// epoch.
public sealed record BookingFeedItem(
    TenantBookingView Booking, string ClientName, string ClassTitle, string? FaceRef = null, string? StatusLabel = null) : IEventFeedItem
{
    public bool IsCancelled => Booking.Status == nameof(Modules.Booking.Domain.Entities.BookingStatus.Cancelled);

    Guid IFeedItem.Id => Booking.BookingId;
    // #6845 — a PERSON-FOCUS row: the essence line is WHO booked, the eyebrow is WHICH event. The usual
    // order (eyebrow = who, essence = what) is inverted for this cell only; see me/feed/spec.md «Бронювання».
    string IFeedItem.Title => ClientName;
    DateTimeOffset IFeedItem.FeedTime => Booking.ClassStartUtc ?? Booking.RequestedAtUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => Booking.ClassStartUtc ?? Booking.RequestedAtUtc;
    // #5700 / canon §6c — the boundary is the class END, not the start: a class in progress is still the
    // most present thing in the feed. Falls back to the start (then the request time) only for sort/display
    // when the slot is gone; the past-mark itself is gated separately below, never on this fallback.
    DateTimeOffset IEventFeedItem.EndUtc => Booking.ClassEndUtc ?? Booking.ClassStartUtc ?? Booking.RequestedAtUtc;

    // #5700 — the mark is shown only when we actually KNOW the class ended, i.e. the slot resolved. A
    // deleted slot carries no ClassEndUtc, and inventing one from the request time (always in the past)
    // would render «Відбулося» on a row that cannot answer the question — worse than no mark at all.
    // #5735 — a cancelled booking never took place, so it has no ending to report either: ClassEndUtc
    // being in the past said nothing about the booking, only about the class it was cancelled out of.
    // The row already carries its own tense via its status mark (BookingsFeedSource); the
    // past-mark would contradict it on the same row.
    bool IEventFeedItem.SubjectIsEventInTime => Booking.ClassEndUtc.HasValue && !IsCancelled;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the CLIENT who booked, not the instructor; their face (Booking.ClientActorId,
    // resolved by BookingsFeedSource) fills the slot the row already draws for a person.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // The eyebrow is the EVENT (small, above the name) and is row data, so it never collapses (#6845).
    string IEventFeedItem.StudioName => ClassTitle;
    bool IEventFeedItem.EyebrowIsRowData => true;
    // The accent letter names the CLIENT (the essence line), never the class title in the eyebrow (#4046).
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // #6845 — every status shows its mark, the normal one included, in coloured text (no fill).
    string? IEventFeedItem.StatusSuffix => StatusLabel;
    FeedStatusTone IEventFeedItem.StatusTone => Booking.Status switch
    {
        nameof(Modules.Booking.Domain.Entities.BookingStatus.Confirmed) => FeedStatusTone.Positive,
        nameof(Modules.Booking.Domain.Entities.BookingStatus.Cancelled) => FeedStatusTone.Warning,
        _ => FeedStatusTone.Neutral,
    };
    string? IEventFeedItem.Location => null;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
