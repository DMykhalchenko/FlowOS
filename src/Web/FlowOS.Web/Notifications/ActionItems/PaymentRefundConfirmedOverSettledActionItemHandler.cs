// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #10937 H6 (board ActualHostOverpaid) — the host recorded the difference of an over-settled order as a refund: the order's balance is the thing that closes its item. A refund confirmed
// brings a recorded refund (RecordRefundCommand) and a provider-confirmed one through here alike, and it may be only PART of the excess, so the item closes when the LEDGER of the order
// reads zero or more again — never because a refund happened. An order that was never over-settled has no item, and resolving nothing changes nothing.
internal sealed class PaymentRefundConfirmedOverSettledActionItemHandler : ActionItemOutboxHandler<PaymentRefundConfirmed>
{
    public override string EventType => typeof(PaymentRefundConfirmed).FullName!;

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public PaymentRefundConfirmedOverSettledActionItemHandler(
        IPaymentRepository payments, IOrderRepository orders, ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _payments = payments;
        _orders = orders;
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(PaymentRefundConfirmed domainEvent, CancellationToken cancellationToken)
    {
        var tenantId = domainEvent.TenantId;
        var refund = await _payments.FindAsync(domainEvent.PaymentId, tenantId, cancellationToken).ConfigureAwait(false);
        if (refund is null)
            return;

        var order = await _orders.FindAsync(refund.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return;

        var settlements = await _payments.GetByOrderAsync(order.Id, tenantId, cancellationToken).ConfigureAwait(false);
        if (order.OutstandingKopecks(settlements.Select(SettlementLine.From)) < 0)
            return;

        // #7486 layer 8c — the order of a client merge that held the money twice is closed by the same fact: its balance reads zero again.
        foreach (var type in new[] { ActionItemType.OverSettled, ActionItemType.MergeDoublePaid })
        {
            await _resolve.HandleAsync(
                new ResolveActionItemsCommand(type, ActionItemSubjectKind.Order, order.Id.Value, _time.GetUtcNow()),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
