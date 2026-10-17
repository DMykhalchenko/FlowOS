// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) - a payment was accepted (cash, a terminal, a comp): the item closes when the order is now settled.
internal sealed class PaymentAcceptedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<PaymentAccepted>
{
    public override string EventType => typeof(PaymentAccepted).FullName!;

    private readonly PaymentAwaitingResolver _resolver;

    public PaymentAcceptedPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver) => _resolver = resolver;

    protected override Task HandleAsync(PaymentAccepted domainEvent, CancellationToken cancellationToken) =>
        _resolver.CloseIfSettledAsync(domainEvent.TenantId, domainEvent.OrderId, cancellationToken);
}
