// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #7329 (A7) - the online attempt expired: the wait ended without the money, so the item closes as an informational row.
internal sealed class PaymentExpiredPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<PaymentExpired>
{
    public override string EventType => typeof(PaymentExpired).FullName!;

    private readonly PaymentAwaitingResolver _resolver;

    public PaymentExpiredPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver) => _resolver = resolver;

    protected override Task HandleAsync(PaymentExpired domainEvent, CancellationToken cancellationToken) =>
        _resolver.CloseAsExpiredAsync(domainEvent.OrderId, cancellationToken);
}
