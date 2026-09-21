// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #4537 — grants (or replaces) a percentage discount on a subject's subscription. A 100% discount is a
// comp: the subject is entitled and the billing scheduler will never charge it (InitiateSubscriptionCharge
// Handler short-circuits to RecordCompedRenewal instead of contacting the acquirer). Admin-only — the
// authorization boundary lives at the caller (Web endpoint / admin surface), the same as
// ResolveStuckChargeCommand.
public sealed record GrantSubscriptionDiscountCommand(
    SubscriptionSubject Subject, int PercentOff, string Reason, int? ValidForPeriods, OperatorContext Operator);

public sealed class GrantSubscriptionDiscountHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _audit;

    public GrantSubscriptionDiscountHandler(ISubscriptionRepository subscriptions, OperatorAuditTrail audit)
    {
        _subscriptions = subscriptions;
        _audit = audit;
    }

    public async Task HandleAsync(GrantSubscriptionDiscountCommand command, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.GrantDiscount(command.PercentOff, command.Reason, command.ValidForPeriods, DateTimeOffset.UtcNow);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsDiscountGrant, command.Subject, command.Reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
