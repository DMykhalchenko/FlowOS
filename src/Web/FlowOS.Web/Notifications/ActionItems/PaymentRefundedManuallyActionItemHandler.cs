// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;

namespace FlowOS.Web.Notifications.ActionItems;

// The refund owed was paid back by hand, outside the provider.
internal sealed class PaymentRefundedManuallyActionItemHandler : ActionItemOutboxHandler<PaymentRefundedManually>
{
    public override string EventType => typeof(PaymentRefundedManually).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public PaymentRefundedManuallyActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(PaymentRefundedManually domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, domainEvent.PaymentId.Value, _time.GetUtcNow(), ArisenUpToUtc: domainEvent.OccurredAt),
            cancellationToken).ConfigureAwait(false);
    }
}
