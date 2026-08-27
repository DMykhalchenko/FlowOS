// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4537 — grants (or replaces) a percentage discount on a subject's subscription. A 100% discount is a
// comp: the subject is entitled and the billing scheduler will never charge it (InitiateSubscriptionCharge
// Handler short-circuits to RecordCompedRenewal instead of contacting the acquirer). Admin-only — the
// authorization boundary lives at the caller (Web endpoint / admin surface), the same as
// ResolveStuckChargeCommand.
public sealed record GrantSubscriptionDiscountCommand(
    SubscriptionSubject Subject, int PercentOff, string Reason, int? ValidForPeriods);

public sealed class GrantSubscriptionDiscountHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public GrantSubscriptionDiscountHandler(ISubscriptionRepository subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public async Task HandleAsync(GrantSubscriptionDiscountCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.GrantDiscount(command.PercentOff, command.Reason, command.ValidForPeriods, DateTimeOffset.UtcNow);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
