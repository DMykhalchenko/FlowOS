// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

// #3699 — closes the race PaymentRefundOwedOnBookingCancellationHandler and ProcessLiqPayCallbackHandler
// cannot close between themselves: a callback can read the Order BEFORE a concurrent cancellation's Void
// commits (IsVoided still false), so the callback's own voided-order check misses it, and nothing else
// re-reads the payment afterwards. This handler fires AFTER the void's own commit and re-reads the
// order's settlements fresh, so it is independent of which of the two writers won the race — and it
// catches every future call site of Order.Void, not only the one known today.
public sealed class PaymentRefundOwedOnOrderVoidedHandler : IOutboxEventHandler
{
    private readonly IPaymentRepository _payments;
    private readonly ILogger<PaymentRefundOwedOnOrderVoidedHandler> _logger;

    public PaymentRefundOwedOnOrderVoidedHandler(IPaymentRepository payments, ILogger<PaymentRefundOwedOnOrderVoidedHandler> logger)
    {
        _payments = payments;
        _logger = logger;
    }

    public string EventType => typeof(FlowOS.Modules.Payments.Domain.Events.OrderVoided).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<OrderVoidedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.order_voided_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var orderId = new OrderId(payload.OrderId.Value);
        var now = DateTimeOffset.UtcNow;

        var settlements = await _payments.GetByOrderAsync(orderId, tenantId, cancellationToken).ConfigureAwait(false);

        // Only a Charge/Cash row moved actual money (same reasoning as the booking-cancellation
        // handler); a Comp/WriteOff row settles with no money changing hands. Idempotent under
        // at-least-once delivery: a replay finds each row already RefundOwed (or moved on) and the
        // guard on MarkRefundOwed skips it.
        var owed = settlements
            .Where(p => p.Status is PaymentStatus.Completed or PaymentStatus.Accepted
                     && p.Kind is SettlementKind.Charge or SettlementKind.Cash)
            .Where(p => !RefundLedger.IsFullyRefunded(p, settlements))
            .ToList();

        if (owed.Count == 0)
            return;

        // #5064 — COMMITTED PER ROW, not once for the whole loop: Payment now carries an xmin
        // concurrency token, so a row this handler also touches racing a webhook or a sweep must not roll
        // back every OTHER row this same OrderVoided event legitimately marked RefundOwed. A lost race is
        // reloaded and judged by RefundOwedWriter (#10905): it neither drops the obligation nor leaves it to a
        // redelivery that never comes.
        foreach (var payment in owed)
        {
            await RefundOwedWriter.MarkAsync(_payments, payment, RefundOwedReason.SettledAfterOrderVoided, now, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    // The event's own shape, as JSON. Value objects serialise as { "Value": "<guid>" }.
    private sealed record OrderVoidedPayload(GuidValue TenantId, GuidValue OrderId, string Reason, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
