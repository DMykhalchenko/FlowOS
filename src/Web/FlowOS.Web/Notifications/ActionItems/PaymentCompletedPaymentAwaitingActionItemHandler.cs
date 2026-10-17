// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) - a payment completed: the «оплата очікується» item closes when the order is now settled.
internal sealed class PaymentCompletedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<PaymentCompleted>
{
    public override string EventType => typeof(PaymentCompleted).FullName!;

    private readonly PaymentAwaitingResolver _resolver;

    public PaymentCompletedPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver) => _resolver = resolver;

    protected override Task HandleAsync(PaymentCompleted domainEvent, CancellationToken cancellationToken) =>
        _resolver.CloseIfSettledAsync(domainEvent.TenantId, domainEvent.OrderId, cancellationToken);
}
