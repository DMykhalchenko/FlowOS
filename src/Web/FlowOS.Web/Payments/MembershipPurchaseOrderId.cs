// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// #3736 — the membership-purchase twin of BookingPaymentOrderId, and for the same reason: no FK exists
// between Memberships and Payments (neither module may reference the other), so the ONLY link between a
// purchase and the money owed for it is the opaque subject ref on the order. Every consumer that starts
// from a payment and needs the purchase back — #3737's PaymentCompleted handler, #3738's cancellation —
// must use this exact format, or the convention breaks silently and a paid-for membership is never
// granted.
//
// It keys on the PURCHASE id, not the membership id. #3735's acceptance criterion says
// "keyed by MembershipPurchaseOrderId.For(membershipId)" — that wording predates the #3642 owner ruling
// that made MembershipPurchase a separate aggregate. At MembershipPurchaseRequested there IS no
// membership: it is created only on completion, by #3737, out of this purchase's frozen snapshot. Keying
// on a membership id here would mean keying on a value that does not exist yet.
public static class MembershipPurchaseOrderId
{
    // Public since #3991: the composition root hands this prefix to the unattempted-order sweep so the
    // sweep announces only subjects something is listening for. It is passed as an opaque string —
    // Payments still cannot say what it means.
    public const string Prefix = "membership-purchase-";

    public static string For(Guid purchaseId) => Prefix + purchaseId;

    // False — never a throw — for any subject ref this convention did not produce. A consumer reacting to
    // a payment event has no way to know in advance which kind of subject it is looking at, so "not mine"
    // is an ordinary answer, not an error. Same contract as BookingPaymentOrderId.TryParseBookingId.
    //
    // The prefix cannot collide with "booking-": neither is a prefix of the other.
    //
    // #3737 — the argument is a payment's PROVIDER ORDER REF, which is the subject ref only for the FIRST
    // attempt under it. A retry (minted after the previous attempt expired or failed) carries a
    // ":retry:<hex>" suffix, so the raw tail is not a bare Guid and this returned false for it — reading a
    // SUCCESSFUL retry as "not mine" and silently granting nothing for money already taken. A first
    // checkout expiring is ordinary traffic, not an edge case, so that path is common. The suffix is
    // stripped through LiqPayAttemptReference rather than re-derived here, because that class owns the
    // convention and says so: every reader of a ProviderOrderRef must go through it.
    public static bool TryParsePurchaseId(string orderId, out Guid purchaseId)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);

        if (subjectRef.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(subjectRef.AsSpan(Prefix.Length), out var parsed))
        {
            purchaseId = parsed;
            return true;
        }

        purchaseId = default;
        return false;
    }
}
