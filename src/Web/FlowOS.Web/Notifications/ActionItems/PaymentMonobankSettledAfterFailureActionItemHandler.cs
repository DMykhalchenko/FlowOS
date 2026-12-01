// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #10901 — a Monobank success that arrived after the payment was already Failed. The row lands in RefundOwed by
// Payment.MarkCompletedByMonobankAfterFailure, which raises only this event, never PaymentRefundOwed, so
// PaymentRefundOwedActionItemHandler never saw it: the studio owed a customer money and had no item to act on (prod 19.11,
// flowos-ops#2855). Same item as a refund owed for any other reason; the refund handlers close it by the payment.
internal sealed class PaymentMonobankSettledAfterFailureActionItemHandler : ActionItemOutboxHandler<MonobankPaymentSettledAfterFailure>
{
    public override string EventType => typeof(MonobankPaymentSettledAfterFailure).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public PaymentMonobankSettledAfterFailureActionItemHandler(CreateActionItemHandler create, TimeProvider time, IPaymentRepository payments, IOrderRepository orders)
    {
        _create = create;
        _time = time;
        _payments = payments;
        _orders = orders;
    }

    protected override async Task HandleAsync(MonobankPaymentSettledAfterFailure domainEvent, CancellationToken cancellationToken)
    {
        // #11704 — money owed back is the payee's to return: a practitioner's row is their own, not the space's.
        var practitioner = await PractitionerMoney.PayeeOfPaymentAsync(_payments, _orders, domainEvent.TenantId, domainEvent.PaymentId, cancellationToken).ConfigureAwait(false);
        await _create.HandleAsync(
            new CreateActionItemCommand(
                domainEvent.TenantId,
                PractitionerMoney.RecipientOf(domainEvent.TenantId, practitioner),
                ActionItemType.RefundOwed,
                ActionItemSubjectKind.Payment,
                domainEvent.PaymentId.Value,
                VisibleFromUtc: domainEvent.OccurredAt,
                DeadlineUtc: null,
                ClassStartsAtUtc: null,
                Now: _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
