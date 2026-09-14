// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Event-flavoured feed item. FeedTime = StartUtc; AccentElement = DisciplineElement.
public interface IEventFeedItem : IFeedItem
{
    DateTimeOffset StartUtc { get; }
    DateTimeOffset EndUtc { get; }
    string? InstructorName { get; }
    string? InstructorPhotoUrl { get; }
    string? StudioPhotoUrl { get; }
    string StudioName { get; }
    string? Location { get; }
    int CapacityTotal { get; }
    int? CapacityBooked { get; }
    Guid? BookingId { get; }

    // #3110 / canon §6c — the completed mark a PAST row carries, scoped to what the row is to the viewer.
    // Both default to "nothing to say" so the ~13 non-event implementers and every future/present row keep
    // the plain «Відбулося» with no change; only the two commitment projections that actually hold a sealed
    // occurrence override them, and they populate exactly one:
    //   • ViewerPastMark — the viewer's OWN participation on a class THEY booked (Attended/Missed), from the
    //     occurrence part keyed by their actor. Unknown → «Відбулося».
    //   • RunAttendedCount — the present-count on a class the viewer RUNS (host/instructor of their own
    //     tenant), the one case where the roster is the viewer's business. null → no count.
    // A viewer who neither booked nor runs the class reaches neither branch (their feed never carries the
    // occurrence), so "no attendance data unless you have standing" holds by construction, not by hiding.
    ViewerAttendanceMark ViewerPastMark => ViewerAttendanceMark.Unknown;
    int? RunAttendedCount => null;

    // #4023 / canon §6 — the glyph the DETAIL line («Подробиці», Location above) is drawn with. The slot was
    // written for the hall, so FlowCard hardcoded a location pin: true of every event row, false of every row
    // whose detail is not a place. An active MembershipPlan's «8 · 60д · 2400 ₴» — visits, validity, price —
    // rendered under a pin, which names none of the three and asserts a place the row does not have.
    // The default keeps every event projection byte-identical; a projection whose detail is not a place says so.
    string MetaIcon => "location-pin";

    // #4046 / DEC-081 — whether StudioName (the context eyebrow) NAMES the row's entity, or merely marks
    // its STATE. FlowCard's accent letter may draw from an entity name; it must never draw from a status
    // word, so a projection whose eyebrow carries a state — not a name — says so here and the letter falls
    // through to the essence instead, the same rung #4023 already uses for a blank eyebrow. Defaults true:
    // most projections that populate StudioName populate it with an actual name (a studio, a client), so
    // the default keeps every existing projection byte-identical; the status-eyebrow ones override it.
    bool StudioNameIsEntityName => true;

    // #5626 — whether a past row gets the completed mark («Відбулося» et al.) at all. Defaults true so
    // every existing schedule-shaped row keeps it unchanged; the payment family (Payment/Debt/Credit
    // feed items) overrides it false. Their EndUtc is a real past timestamp too (CompletedAt/FailedAt/
    // CreatedAt — a financial record IS always "in the past" once it exists), so without this override
    // every payments-cell row got «Відбулося» stacked under its own status word (StudioName already
    // carries "Оплачено"/"Не оплачено"/etc, via PaymentStatusFormatter and siblings) — a mark that
    // answers "did this happen", a question a payment record does not ask.
    bool ShowPastMark => true;

    // #5622 — whether a BOOKED row's seat is paid for. Defaults to None so every existing projection
    // (including the ~13 non-event implementers, via IFeedItem) keeps its byte-identical card; only
    // StudentCommitmentFeedSource — the student's own «Актуальне», the surface the owner actually asked
    // about — populates anything else today. A free class (no money and no membership drawn) is also
    // None: absence of a mark is more honest than «Оплачено» for something that cost nothing.
    BookingPaymentMark PaymentMark => BookingPaymentMark.None;

    // #4936 / DEC-105 — whether the row's instructor is a GUEST at StudioName rather than a resident:
    // a StudioInstructor whose LinkedActorId holds an Active StudioCollaboration at that tenant. The
    // studio's own audience (FollowedStudiosFeedSource) and Discover both read the same eyebrow, so a
    // guest teacher's class reads identically to a resident's unless the row says otherwise — DEC-105
    // left that legibility question open. Defaults false: only the two sources that resolve a
    // per-tenant collaboration join (DiscoveryFeedSource, shared by FollowedStudiosFeedSource) can
    // populate it; every other projection keeps its byte-identical eyebrow.
    bool IsGuestInstructor => false;
}
