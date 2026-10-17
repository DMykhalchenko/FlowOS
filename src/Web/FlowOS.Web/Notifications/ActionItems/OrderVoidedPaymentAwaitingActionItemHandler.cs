// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) - the obligation was voided (its booking was cancelled before anything was collected): there is nothing left to chase, so
// the item closes as an informational row. OrderVoided names the order by id, not by subject, so the booking is read from the order.
internal sealed class OrderVoidedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<OrderVoided>
{
    public override string EventType => typeof(OrderVoided).FullName!;

    private readonly PaymentAwaitingResolver _resolver;
    private readonly IOrderRepository _orders;

    public OrderVoidedPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver, IOrderRepository orders)
    {
        _resolver = resolver;
        _orders = orders;
    }

    protected override async Task HandleAsync(OrderVoided domainEvent, CancellationToken cancellationToken)
    {
        var order = await _orders.FindAsync(domainEvent.OrderId, domainEvent.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is null || !BookingPaymentOrderId.TryParseBookingId(order.CurrentSubjectRef, out var bookingId))
            return;

        await _resolver.CloseBookingAsExpiredAsync(bookingId, cancellationToken).ConfigureAwait(false);
    }
}
