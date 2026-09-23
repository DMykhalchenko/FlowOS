// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #6093, DEC-137 §4/§6 — this module's step of the orchestrated, re-runnable account merge (#5975, the
// ADR-0015 outbox pattern every sibling module's own step follows). Only ever constructs a
// PaymentClientId.ForPlatformActor: platform billing (DEC-095) is untouched by construction — a
// Subscription/BillingPaymentMethod is keyed by SubscriptionSubject, a type this command never
// references — so studio client payments are the only surface this reaches.
public sealed record RepointPaymentRecordsOnMergeCommand(Guid SurvivorAccountId, Guid RetiredAccountId);

public sealed class RepointPaymentRecordsOnMergeHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;

    public RepointPaymentRecordsOnMergeHandler(IOrderRepository orders, IPaymentRepository payments)
    {
        _orders = orders;
        _payments = payments;
    }

    public async Task HandleAsync(RepointPaymentRecordsOnMergeCommand command, CancellationToken cancellationToken)
    {
        var retiredClientId = PaymentClientId.ForPlatformActor(PlatformActorId.From(command.RetiredAccountId));
        var survivorClientId = PaymentClientId.ForPlatformActor(PlatformActorId.From(command.SurvivorAccountId));
        var now = DateTimeOffset.UtcNow;

        // Re-read fresh on every call, same shape as the sibling merge steps (#6090/#6113): a redelivery
        // of PlatformAccountsMerged finds nothing left under the retired actor's ClientId and no-ops.
        var orders = await _orders.GetByClientAsync(retiredClientId, cancellationToken).ConfigureAwait(false);
        if (orders.Count > 0)
        {
            foreach (var order in orders)
                order.RepointClientOnMerge(survivorClientId, now);
            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        var payments = await _payments.GetByClientAsync(retiredClientId, cancellationToken).ConfigureAwait(false);
        if (payments.Count > 0)
        {
            foreach (var payment in payments)
                payment.RepointClientOnMerge(survivorClientId, now);
            await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
