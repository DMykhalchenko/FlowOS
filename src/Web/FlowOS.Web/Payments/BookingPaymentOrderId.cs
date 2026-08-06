namespace FlowOS.Web.Payments;

// #3402 — the only link between a Booking and its Payment: no FK exists (Booking must not reference
// Payments, and Payments is deliberately unaware of bookings too — module boundaries). Every caller
// that needs to find a booking's payment (BookingPage's post-checkout return, EventDetail's «Оплатити»
// resume) must use this exact format, or the convention silently breaks. Named here so it lives in
// code, not in people's heads (flagged by Tesseract during #3402's review).
public static class BookingPaymentOrderId
{
    private const string Prefix = "booking-";

    public static string For(Guid bookingId) => Prefix + bookingId;

    // #3639 — the reverse of For(), for a consumer that only has the opaque subject ref (a payment's
    // ProviderOrderRef) and needs the booking back. False for any subject ref this convention did not
    // produce — a membership payment, or a future non-booking subject — rather than throwing, since a
    // caller reacting to a payment event has no way to know in advance which kind it is looking at.
    public static bool TryParseBookingId(string orderId, out Guid bookingId)
    {
        if (orderId.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(orderId.AsSpan(Prefix.Length), out var parsed))
        {
            bookingId = parsed;
            return true;
        }

        bookingId = default;
        return false;
    }
}
