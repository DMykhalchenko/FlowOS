// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Booking;

// Adapts a booking to IEventFeedItem for FlowCard rendering in the «Бронювання» cell (#2536).
//
// A booking is a COMMITMENT TO A CLASS, so what matters is when the CLASS is — that is when the operator
// can still act on it. FeedTime is therefore the class start, falling back to the request time when the
// slot cannot be resolved (a deleted class), so the row still sits somewhere honest rather than at the
// epoch.
public sealed record BookingFeedItem(TenantBookingView Booking, string ContextLine, string ClassTitle) : IEventFeedItem
{
    public bool IsCancelled => Booking.Status == nameof(Modules.Booking.Domain.Entities.BookingStatus.Cancelled);

    Guid IFeedItem.Id => Booking.BookingId;
    string IFeedItem.Title => ClassTitle;
    DateTimeOffset IFeedItem.FeedTime => Booking.ClassStartUtc ?? Booking.RequestedAtUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => Booking.ClassStartUtc ?? Booking.RequestedAtUtc;
    DateTimeOffset IEventFeedItem.EndUtc => Booking.ClassStartUtc ?? Booking.RequestedAtUtc;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;

    // Context = WHO is booked and where the booking stands.
    string IEventFeedItem.StudioName => ContextLine;
    string? IEventFeedItem.Location => null;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
