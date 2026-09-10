// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Orders;

namespace FlowOS.Web.Payments;

// #3402 — the only link between a Booking and its Payment: no FK exists (Booking must not reference
// Payments, and Payments is deliberately unaware of bookings too — module boundaries). Every caller
// that needs to find a booking's payment (BookingPage's post-checkout return, EventDetail's «Оплатити»
// resume) must use this exact format, or the convention silently breaks. Named here so it lives in
// code, not in people's heads (flagged by Tesseract during #3402's review).
public static class BookingPaymentOrderId
{
    // #5566 — public because the composition root now hands this prefix to the unattempted-order sweep
    // (UnattemptedOrderSweepOptions): Payments may not know what a subject ref MEANS, so the set of kinds
    // anyone listens for arrives from Program.cs as opaque strings. MembershipPurchaseOrderId.Prefix is
    // public for the same reason, and UnattemptedSweepScopeCoversEverySubscriberTests asserts the shape.
    public const string Prefix = "booking-";

    public static string For(Guid bookingId) => Prefix + bookingId;

    // #3639 — the reverse of For(), for a consumer that only has the opaque subject ref (a payment's
    // ProviderOrderRef) and needs the booking back. False for any subject ref this convention did not
    // produce — a membership payment, or a future non-booking subject — rather than throwing, since a
    // caller reacting to a payment event has no way to know in advance which kind it is looking at.
    //
    // #3819 — the argument is a payment's PROVIDER ORDER REF, which equals the subject ref only for the
    // FIRST attempt under it. A retry (minted after the previous attempt expired or failed) carries a
    // ":retry:<hex>" suffix, so the raw tail is not a bare Guid and this returned false for it —
    // ReleaseSeatOnPaymentExpiryHandler then returned silently and the seat stayed held against class
    // capacity with no payment behind it. A first checkout expiring is ordinary traffic (PaymentExpiryWorker
    // flips Pending → Expired on a timer), so retries are a common path. The suffix is stripped through
    // LiqPayAttemptReference rather than re-derived here, because that class owns the convention and says
    // so: every reader of a ProviderOrderRef must go through it. Same fix as MembershipPurchaseOrderId (#3737).
    public static bool TryParseBookingId(string orderId, out Guid bookingId)
    {
        var subjectRef = LiqPayAttemptReference.SubjectRefOf(orderId);

        if (subjectRef.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(subjectRef.AsSpan(Prefix.Length), out var parsed))
        {
            bookingId = parsed;
            return true;
        }

        bookingId = default;
        return false;
    }
}
