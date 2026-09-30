// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Relationships;

// #6236 — one session-interest request addressed to this practitioner, as a row in «Інтерес» (the third
// sub-view of «Бронювання»). Unlike the lease/collaboration rows this one HAS a moment: RequestedWindow is
// the instant the student asks to meet, so HasTime is true and the row sits on the «зараз» axis like a class
// or a booking, soonest first (canon docs/ui/pages/me/feed/spec.md → «Інтерес»).
//
// FOCUS is the person asking; the eyebrow is the request's STATE (every row here is unanswered, so the word
// says what the practitioner owes), which is why the eyebrow must not drive the accent letter.
// StudioTime is carried rather than read per call so the rows of one screen never disagree about which day
// an instant falls on.
public sealed record SessionInterestFeedItem(SessionInterestInboxRow Row, StudioTime StudioTime) : IEventFeedItem
{
    public FlowOS.Modules.Relationships.Application.Queries.SessionInterestRequestDto Request => Row.Request;

    Guid IFeedItem.Id => Request.Id;

    string IFeedItem.Title => string.IsNullOrWhiteSpace(Row.StudentName)
        ? SessionInterestFormatter.StudentFallback()
        : Row.StudentName!;

    string? IFeedItem.AccentElement => null;

    // A person asking for time, not a discipline: the row must not glow a derived element colour (#6598).
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => true;
    DateTimeOffset IFeedItem.FeedTime => Request.WindowStartsAt;
    DateTimeOffset IEventFeedItem.StartUtc => Request.WindowStartsAt;

    // A request names one instant and no end; the row shows the start alone.
    DateTimeOffset IEventFeedItem.EndUtc => Request.WindowStartsAt;

    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    string IEventFeedItem.StudioName => SessionInterestFormatter.StateLabel();
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // The detail line is the student's own words when they left any — the only thing on the row the
    // aggregate holds beyond who and when.
    string? IEventFeedItem.Location => string.IsNullOrWhiteSpace(Request.Note) ? null : Request.Note;
    string IEventFeedItem.MetaIcon => "info";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
