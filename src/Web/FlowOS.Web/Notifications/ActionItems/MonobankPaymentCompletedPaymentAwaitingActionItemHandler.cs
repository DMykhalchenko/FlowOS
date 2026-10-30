// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Events;

namespace FlowOS.Web.Notifications.ActionItems;

// #9159 - a Monobank payment completed. Payment.MarkCompletedByMonobank raises MonobankPaymentCompleted and never PaymentCompleted, so the
// handler of the latter was never reached by an online booking payment and the studio's «оплата очікується» item stayed open after the
// student had paid.
internal sealed class MonobankPaymentCompletedPaymentAwaitingActionItemHandler : ActionItemOutboxHandler<MonobankPaymentCompleted>
{
    public override string EventType => typeof(MonobankPaymentCompleted).FullName!;

    private readonly PaymentAwaitingResolver _resolver;

    public MonobankPaymentCompletedPaymentAwaitingActionItemHandler(PaymentAwaitingResolver resolver) => _resolver = resolver;

    protected override Task HandleAsync(MonobankPaymentCompleted domainEvent, CancellationToken cancellationToken) =>
        _resolver.CloseIfSettledAsync(domainEvent.TenantId, domainEvent.OrderId, cancellationToken);
}
