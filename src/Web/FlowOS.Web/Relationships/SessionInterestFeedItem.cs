// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Relationships;

// #6236 — one session-interest request addressed to this practitioner, as a row in «Інтерес» (the third
// sub-view of «Бронювання»). A request has no date (D52-X63l, boards FeedInterest / DeskFeedInterest): the practitioner's
// row carries days and part of day, no clock and no day header, newest sent first. The student's card is older and shows
// the moment of a dated request.
//
// FOCUS is the person asking; the eyebrow is the request's STATE (every row here is unanswered, so the word
// says what the practitioner owes), which is why the eyebrow must not drive the accent letter.
// StudioTime is carried rather than read per call so the rows of one screen never disagree about which day
// an instant falls on.
public sealed record SessionInterestFeedItem(
    SessionInterestInboxRow Row, StudioTime StudioTime, SessionInterestSide Side = SessionInterestSide.Practitioner) : IEventFeedItem
{
    public FlowOS.Modules.Relationships.Application.Queries.SessionInterestRequestDto Request => Row.Request;

    // Both lists order on when the request was SENT, newest first.
    public DateTimeOffset SentAtUtc => Request.RequestedAtUtc;

    Guid IFeedItem.Id => Request.Id;

    // The OTHER party: the student for the practitioner's inbox, the practitioner for the student's own list.
    string IFeedItem.Title => Side == SessionInterestSide.Student
        ? (string.IsNullOrWhiteSpace(Row.PractitionerName) ? SessionInterestFormatter.PractitionerFallback() : Row.PractitionerName!)
        : (string.IsNullOrWhiteSpace(Row.StudentName) ? SessionInterestFormatter.StudentFallback() : Row.StudentName!);

    string? IFeedItem.AccentElement => null;

    // #11665, boards FeedInterest / DeskFeedInterest: the practitioner's row is the shared list row — student over «days · part · format · space» · «очікує». The student's
    // own list has no board of this shape and stays on the card. The note is not on the row: the sheet states it.
    ListRowFacts? IEventFeedItem.ListRow => Side == SessionInterestSide.Student
        ? null
        : new ListRowFacts(
            ((IFeedItem)this).Title,
            ListRowFacts.JoinDetail(SessionInterestFormatter.When(Request.When), SessionInterestFormatter.FormatLabel(Request.Format), Row.StudioName),
            Amount: null,
            Word: SessionInterestFormatter.RowWaiting(),
            Stacked: true);

    // A person asking for time, not a discipline: the row must not glow a derived element colour (#6598).
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => Side == SessionInterestSide.Student && Request.WindowStartsAt is not null;
    DateTimeOffset IFeedItem.FeedTime => Request.WindowStartsAt ?? Request.RequestedAtUtc;
    DateTimeOffset IEventFeedItem.StartUtc => Request.WindowStartsAt ?? Request.RequestedAtUtc;

    // A request names one instant and no end; the row shows the start alone.
    DateTimeOffset IEventFeedItem.EndUtc => Request.WindowStartsAt ?? Request.RequestedAtUtc;

    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // Practitioner: every row is unanswered, so one word says what is owed. Student: every status is possible, so
    // the word is the status itself.
    string IEventFeedItem.StudioName => Side == SessionInterestSide.Student
        ? SessionInterestFormatter.StatusLabel(Request.Status)
        : SessionInterestFormatter.StateLabel();
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // The detail line is the student's own words when they left any — the only thing on the row the
    // aggregate holds beyond who and when.
    string? IEventFeedItem.Location => string.IsNullOrWhiteSpace(Request.Note) ? null : Request.Note;
    string IEventFeedItem.MetaIcon => "info";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
