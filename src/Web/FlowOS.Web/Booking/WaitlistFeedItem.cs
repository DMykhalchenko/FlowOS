// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Booking;

// Adapts a waitlist entry to IEventFeedItem for FlowCard rendering in the «Черга» cell (#2517).
//
// The row's subject is the CLASS the client waits for; the context line names the client and their place
// in the queue. FeedTime is the class start when it is known — what the operator cares about is when the
// thing they are queueing for happens — and falls back to the join time when the slot cannot be resolved,
// so the row still sits somewhere honest on the axis rather than at the epoch.
public sealed record WaitlistFeedItem(WaitlistRowView Entry, string ContextLine, string ClassTitle, string? FaceRef = null) : IEventFeedItem
{
    public bool IsQueued => Entry.Status == nameof(Modules.Booking.Domain.Entities.WaitlistStatus.Queued);

    Guid IFeedItem.Id => Entry.EntryId;
    string IFeedItem.Title => ClassTitle;
    DateTimeOffset IFeedItem.FeedTime => Entry.ClassStartUtc ?? Entry.JoinedAtUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => Entry.ClassStartUtc ?? Entry.JoinedAtUtc;
    // #5700 / canon §6c — the boundary is the class END, not the start, mirroring BookingFeedItem. Falls
    // back to the start (then the join time) only for sort/display when the slot is gone; the past-mark
    // itself is gated separately below, never on this fallback.
    DateTimeOffset IEventFeedItem.EndUtc => Entry.ClassEndUtc ?? Entry.ClassStartUtc ?? Entry.JoinedAtUtc;

    // #5700 — shown only when the slot resolved and we actually KNOW the class ended. A deleted slot
    // carries no ClassEndUtc, and inventing one from the join time (always in the past) would render
    // «Відбулося» on a row that cannot answer the question.
    // #5735 — mirrors the same fix on BookingFeedItem: an entry that is Removed or already Promoted is
    // no longer waiting for anything, so a class end time in the past is not this row's ending either.
    // WaitlistFeedSource's ContextLine already carries the status word for every non-Queued entry; the
    // past-mark would contradict it on the same row exactly as it did for a cancelled booking.
    bool IEventFeedItem.SubjectIsEventInTime => Entry.ClassEndUtc.HasValue && IsQueued;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the CLIENT waiting, not the instructor; their face (Entry.ClientActorId,
    // resolved by WaitlistFeedSource) fills the slot the row already draws for a person.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // Context slot = WHO is waiting and WHERE in the queue — the two things the row exists to say.
    string IEventFeedItem.StudioName => ContextLine;
    string? IEventFeedItem.Location => null;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
