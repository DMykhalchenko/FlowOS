// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// The refund owed was paid back (the provider reported it, or the charge row was refunded).
internal sealed class PaymentRefundedActionItemHandler : ActionItemOutboxHandler<PaymentRefunded>
{
    public override string EventType => typeof(PaymentRefunded).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public PaymentRefundedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(PaymentRefunded domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, domainEvent.PaymentId.Value, _time.GetUtcNow(), ArisenUpToUtc: domainEvent.OccurredAt),
            cancellationToken).ConfigureAwait(false);
    }
}
