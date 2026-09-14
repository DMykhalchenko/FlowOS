// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #5622 — whether a BOOKED event card's seat is paid for, distinct from the booked-label above it
// (booked answers "do I have a seat"; this answers "did I pay for it"). `None` covers both "not booked"
// and "booked for a free class" — #5622's owner ruling: a free class carries no mark at all, because
// «Оплачено» for something that cost nothing is not honest and «Очікує оплату» invites a payment that
// was never due. Only a source that actually knows the booking's money state sets anything else; every
// other IEventFeedItem implementer keeps the default and renders nothing.
public enum BookingPaymentMark
{
    None = 0,
    Paid = 1,
    AwaitingPayment = 2,
    // Paid by drawing down a MembershipPlan rather than money — StudioCollaboration's own note on
    // Withdraw applies here too, in spirit: two different facts (paid in money vs. paid in visits) must
    // not collapse into one mark, or a member reads their own membership as an unpaid debt.
    Membership = 3,
    Refunded = 4,
}
