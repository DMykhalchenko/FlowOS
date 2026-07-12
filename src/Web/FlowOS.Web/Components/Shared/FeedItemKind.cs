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
}
