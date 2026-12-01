// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// A refund is owed: somebody at the studio has to pay it back. The item is addressed to the SPACE, not to a person
// (D24-Q9a) — who sees it is decided on read through the people-of-a-space contract, so an administrator added later sees
// it and one removed stops. The payer gets no item; telling them «повернення очікується» is a notification, not an action.
internal sealed class PaymentRefundOwedActionItemHandler : ActionItemOutboxHandler<PaymentRefundOwed>
{
    public override string EventType => typeof(PaymentRefundOwed).FullName!;

    private readonly CreateActionItemHandler _create;
    private readonly TimeProvider _time;
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;

    public PaymentRefundOwedActionItemHandler(CreateActionItemHandler create, TimeProvider time, IPaymentRepository payments, IOrderRepository orders)
    {
        _create = create;
        _time = time;
        _payments = payments;
        _orders = orders;
    }

    protected override async Task HandleAsync(PaymentRefundOwed domainEvent, CancellationToken cancellationToken)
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
