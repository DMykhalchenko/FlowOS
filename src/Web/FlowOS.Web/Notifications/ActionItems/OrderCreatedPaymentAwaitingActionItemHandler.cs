// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) — a booking's order was created and it owes money: the payee has something to chase. A studio's item is addressed to the SPACE,
// not to a person (D24-Q9a), the way PaymentRefundOwed is: who sees it is decided on read, so an administrator added later sees it.
// A practitioner's order (a class of their own in a rented hall) gives the item to them alone (#11704, D52-X47).
// The student gets no item; reminding them is a notification (RemindToPay), not an action.
//
// Only an order for a BOOKING that owes something: Payments names no booking, so the subject reference is read here ("booking-<guid>"),
// and a membership purchase, a shop order or a free class (an order that owes nothing) raises nothing. The deadline is the one
// OrderCreated carries (#7323, INV-PAY-025) - null under Off/Optional, where an unpaid booking is a legal state and is still worth
// chasing, just not by a date.
internal sealed class OrderCreatedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<OrderCreated>
{
    public override string EventType => typeof(OrderCreated).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;
    private readonly IOrderRepository _orders;

    public OrderCreatedPaymentAwaitingActionItemHandler(CreateActionItemHandler create, TimeProvider time, IOrderRepository orders)
    {
        _create = create;
        _time = time;
        _orders = orders;
    }

    protected override async Task HandleAsync(OrderCreated domainEvent, CancellationToken cancellationToken)
    {
        if (domainEvent.AmountDueKopecks <= 0 || !BookingPaymentOrderId.TryParseBookingId(domainEvent.SubjectRef, out var bookingId))
            return;

        // #12371 — a retried delivery can run after the order was voided and its «voided» row handled: there is nothing to chase.
        var order = await _orders.FindAsync(domainEvent.OrderId, domainEvent.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is { IsVoided: true })
            return;

        var practitioner = PractitionerMoney.PayeeOf(order);

        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                PractitionerMoney.RecipientOf(domainEvent.TenantId, practitioner),
                ActionItemType.PaymentAwaiting,
                ActionItemSubjectKind.Booking,
                bookingId,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: domainEvent.PayByUtc,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
