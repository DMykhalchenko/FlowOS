// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// D52-X17 / #11261 — the host kept a payment that arrived after a refusal («Зарахувати»): the «Потрібно повернути» item it opened is done. Same close as a refund, a different reason.
internal sealed class LateSettlementCreditedActionItemHandler : ActionItemOutboxHandler<LateSettlementCredited>
{
    public override string EventType => typeof(LateSettlementCredited).FullName!;

    private readonly ResolveActionItemsHandler _resolve;
    private readonly TimeProvider _time;

    public LateSettlementCreditedActionItemHandler(ResolveActionItemsHandler resolve, TimeProvider time)
    {
        _resolve = resolve;
        _time = time;
    }

    protected override async Task HandleAsync(LateSettlementCredited domainEvent, CancellationToken cancellationToken)
    {
        await _resolve.HandleAsync(
            new ResolveActionItemsCommand(ActionItemType.RefundOwed, ActionItemSubjectKind.Payment, domainEvent.PaymentId.Value, _time.GetUtcNow(), ArisenUpToUtc: domainEvent.OccurredAt),
            cancellationToken).ConfigureAwait(false);
    }
}
