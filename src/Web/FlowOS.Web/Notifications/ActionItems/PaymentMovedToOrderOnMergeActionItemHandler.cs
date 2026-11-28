// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #7486 layer 8c — a client merge moved the payment of a duplicate booking onto the order of the booking that stays, and that order now holds the money twice: the host has to decide
// «Повернути одну» or «Залишити як переплату». Raised from THIS event on purpose and not from the merge step: the event is committed with the move, so a redelivery after a partial failure
// of the step still opens the item, and the step that finds the money already moved has nothing left to report. Addressed to the SPACE (D24-Q9a), like a refund owed; the subject is the kept
// booking's ORDER. Idempotent by CreateActionItemHandler: the same order never gets a second item, so a second payment moved onto it, or a redelivered message, changes nothing.
internal sealed class PaymentMovedToOrderOnMergeActionItemHandler : ActionItemOutboxHandler<PaymentMovedToOrderOnMerge>
{
    public override string EventType => typeof(PaymentMovedToOrderOnMerge).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;
    private readonly IOrderRepository _orders;

    public PaymentMovedToOrderOnMergeActionItemHandler(CreateActionItemHandler create, TimeProvider time, IOrderRepository orders)
    {
        _create = create;
        _time = time;
        _orders = orders;
    }

    protected override async Task HandleAsync(PaymentMovedToOrderOnMerge domainEvent, CancellationToken cancellationToken)
    {
        // #11704 — only the payee may return or keep it: a practitioner's row is their own, not the space's.
        var practitioner = await PractitionerMoney.PayeeOfOrderAsync(_orders, domainEvent.TenantId, domainEvent.NewOrderId, cancellationToken).ConfigureAwait(false);
        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                PractitionerMoney.RecipientOf(domainEvent.TenantId, practitioner),
                ActionItemType.MergeDoublePaid,
                ActionItemSubjectKind.Order,
                domainEvent.NewOrderId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
