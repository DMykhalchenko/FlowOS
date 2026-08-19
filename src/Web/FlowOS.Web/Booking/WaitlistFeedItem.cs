// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Booking;

// Adapts a waitlist entry to IEventFeedItem for FlowCard rendering in the «Черга» cell (#2517).
//
// The row's subject is the CLASS the client waits for; the context line names the client and their place
// in the queue. FeedTime is the class start when it is known — what the operator cares about is when the
// thing they are queueing for happens — and falls back to the join time when the slot cannot be resolved,
// so the row still sits somewhere honest on the axis rather than at the epoch.
public sealed record WaitlistFeedItem(WaitlistRowView Entry, string ContextLine, string ClassTitle) : IEventFeedItem
{
    public bool IsQueued => Entry.Status == nameof(Modules.Booking.Domain.Entities.WaitlistStatus.Queued);

    Guid IFeedItem.Id => Entry.EntryId;
    string IFeedItem.Title => ClassTitle;
    DateTimeOffset IFeedItem.FeedTime => Entry.ClassStartUtc ?? Entry.JoinedAtUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => Entry.ClassStartUtc ?? Entry.JoinedAtUtc;
    DateTimeOffset IEventFeedItem.EndUtc => Entry.ClassStartUtc ?? Entry.JoinedAtUtc;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    string? IEventFeedItem.StudioPhotoUrl => null;

    // Context slot = WHO is waiting and WHERE in the queue — the two things the row exists to say.
    string IEventFeedItem.StudioName => ContextLine;
    string? IEventFeedItem.Location => null;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
