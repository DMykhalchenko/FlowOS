namespace FlowOS.Web.Payments;

// #3402 — the only link between a Booking and its Payment: no FK exists (Booking must not reference
// Payments, and Payments is deliberately unaware of bookings too — module boundaries). Every caller
// that needs to find a booking's payment (BookingPage's post-checkout return, EventDetail's «Оплатити»
// resume) must use this exact format, or the convention silently breaks. Named here so it lives in
// code, not in people's heads (flagged by Tesseract during #3402's review).
public static class BookingPaymentOrderId
{
    public static string For(Guid bookingId) => "booking-" + bookingId;
}
