// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #9159 - a card-terminal charge completed. Payment.MarkPosChargeCompleted raises PosChargeCompleted and never PaymentCompleted, so a debt
// the host collected at the terminal left the studio's «оплата очікується» item open, as an online payment did.
internal sealed class PosChargeCompletedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<PosChargeCompleted>
{
    public override string EventType => typeof(PosChargeCompleted).FullName!;

    private readonly PaymentAwaitingResolver _resolver;

    public PosChargeCompletedPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver) => _resolver = resolver;

    protected override Task HandleAsync(PosChargeCompleted domainEvent, CancellationToken cancellationToken) =>
        _resolver.CloseIfSettledAsync(domainEvent.TenantId, domainEvent.OrderId, cancellationToken);
}
