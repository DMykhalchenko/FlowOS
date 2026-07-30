using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Web.Payments;

// DEC-069 (#3415) — cancelling a paid booking left the money kept with nothing recording it was owed
// back: BookingCancelled had exactly one subscriber (the waitlist promotion) and nothing on the money
// side reacted. This is that missing consumer. No provider-side refund call is made here — that is
// #3419's scope; this only records the obligation and lets it surface on the host money view
// (PaymentsFeedSource, which already reads every status in its window).
//
// BookingPaymentOrderId.For(bookingId) is the only link between the two aggregates — no FK, by design
// (module boundary) — the same convention BookingPage's post-checkout return and EventDetail's resume
// already rely on (#3402).
public sealed class PaymentRefundOwedOnBookingCancellationHandler : IOutboxEventHandler
{
    private readonly IPaymentRepository _payments;

    public PaymentRefundOwedOnBookingCancellationHandler(IPaymentRepository payments) => _payments = payments;

    public string EventType => "FlowOS.Modules.Booking.Domain.Events.BookingCancelled";

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<BookingCancelledPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.booking_cancelled_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var orderId = BookingPaymentOrderId.For(payload.BookingId.Value);

        var payment = await _payments.FindByOrderIdAsync(tenantId, orderId, cancellationToken).ConfigureAwait(false);

        // No payment ever existed for this booking (unpaid, or a trial) — nothing to owe back.
        if (payment is null)
            return;

        // Only a Completed/Accepted payment has money to owe back. This also makes the handler safe
        // under at-least-once delivery: a replay finds the payment already RefundOwed (or since moved
        // on to Refunded/Failed by a later action) and MarkRefundOwed no-ops or the guard below skips it.
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            return;

        payment.MarkRefundOwed("booking.cancelled", DateTimeOffset.UtcNow);
        await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record BookingCancelledPayload(
        GuidValue TenantId,
        GuidValue BookingId,
        GuidValue ClientId,
        GuidValue SlotId,
        DateTimeOffset OccurredAtUtc,
        string ReasonCode);

    private sealed record GuidValue(Guid Value);
}
