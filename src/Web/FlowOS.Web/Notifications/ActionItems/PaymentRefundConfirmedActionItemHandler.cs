// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// A refund attempt was confirmed: the item is about the CHARGE it reverses, which the confirmed row points back to.
internal sealed class PaymentRefundConfirmedActionItemHandler : ActionItemOutboxHandler<PaymentRefundConfirmed>
{
    public override string EventType => typeof(PaymentRefundConfirmed).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public PaymentRefundConfirmedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(PaymentRefundConfirmed domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, domainEvent.RefundOfPaymentId.Value, _time.GetUtcNow()),
            cancellationToken).ConfigureAwait(false);
    }
}
