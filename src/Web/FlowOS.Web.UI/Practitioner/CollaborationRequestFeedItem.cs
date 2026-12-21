// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Practitioner;

// #5655 — one collaboration request this practitioner SENT and nobody has answered yet, as a row in the
// teacher facet's «Запити» cell. The mirror of HostLeaseFeedItem rather than a copy: there a studio
// offers its hall, here a practitioner asks for space, and the only next-move is withdraw.
//
// Same no-time shape as HostLeaseFeedItem/MembershipPlanFeedItem: a request has no start and no end — it
// has the instant it was SENT, which is a fact about it, not the moment it happens. So HasTime is false,
// FlowCard renders no clock, and InvitedAt is written into the detail line and used as the sort key.
// Nothing orders the drum by attention either, unlike «Оренда»: every row in this cell is unanswered, so
// an attention half would be the whole cell.
// StudioTime is carried rather than read per call for the same reason HostLeaseFeedItem carries its
// clock: the rows of one screen must not disagree about which day an instant falls on.
public sealed record CollaborationRequestFeedItem(CollaborationDto Request, StudioTime StudioTime) : IEventFeedItem
{
    // The ordering key — read directly rather than through FeedTime, which is meaningless here by the
    // HasTime rule above.
    public DateTimeOffset SentAtUtc => Request.InvitedAt;

    Guid IFeedItem.Id => Request.Id;

    string IFeedItem.Title => string.IsNullOrWhiteSpace(Request.TenantName)
        ? CollaborationRequestFormatter.StudioFallback()
        : Request.TenantName!;

    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => false;

    // Never rendered and never sorted on (HasTime is false); the interface still demands a value.
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The ctx eyebrow is the request's STATE, not an entity — the title already names the studio, and
    // what the practitioner scans this cell for is which of their requests is still waiting.
    string IEventFeedItem.StudioName => CollaborationRequestFormatter.StateLabel();

    // #4046 / DEC-081 — the eyebrow is a status word, so it must not drive the accent letter (every row
    // in this cell would otherwise wear the same one).
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location => CollaborationRequestFormatter.SentOn(Request.InvitedAt, StudioTime);

    // #4023 — the glyph belongs to the PROJECTION, not to the slot the default was written for: this
    // detail line is a date, and the default location pin would state that it is a place. Caught on the
    // live row, not in review. A CLOCK rather than «pending»: the line states WHEN the request went out,
    // and the row's own eyebrow already says that it is waiting — the three-dot pending glyph read as a
    // second, vaguer copy of that.
    string IEventFeedItem.MetaIcon => "clock";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
