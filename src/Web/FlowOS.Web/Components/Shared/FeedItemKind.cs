// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// Feed-type discriminator on the item contract. Distinct from AccentElement (the discipline
// element): Kind names WHAT the item is (schedule slot, payment, …), so surfaces like the
// FlowCalendar month grid can colour by feed-type per component-canon §5 (розклад→take,
// оплата→ouchre, учні→ai) instead of by discipline element.
public enum FeedItemKind
{
    // Unclassified / not one of the typed feeds below.
    Other,

    // A schedule slot / class occurrence (розклад).
    Schedule,

    // A payment record (оплата).
    Payment,

    // A student relationship item (учні / нові учні).
    Student,

    // A content-hub page.
    Content,

    // A membership record.
    Membership,

    // A client achievement unlock (досягнення) — a fact already in the past, never a commitment.
    Achievement,

    // A sealed act that still awaits your trust reflection (довіра) — the 24h window after a class you
    // were present at. Not a commitment you took on, but one the act asks back from you (#2601).
    Trust,

    // A studio-authored curriculum (шлях) — «Шляхи» (#5241/#5243). A document with a Draft/Published/
    // Archived lifecycle, not an event.
    LearningPath,

    // A student's own enrollment in a curriculum (запис) — «Навчання» (#5241/#5246). The commitment, not
    // the curriculum itself: distinct from LearningPath above the same way a booking is distinct from the
    // slot it books.
    Enrollment,
}
