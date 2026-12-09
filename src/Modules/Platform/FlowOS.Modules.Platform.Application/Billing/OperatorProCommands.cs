// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// DEC-415 (#10646) — the platform operator grants and suspends Pro for a studio or a teacher. «Видати» brings the subject to Active with a full comp
// (a new row when it has none); «Призупинити» takes Pro back and keeps the data. The reason (DEC-306) and the audit entry staged in the same unit of
// work are enforced HERE; which role may call is the caller's, as for every operator action on a subscription (Admin only).
public sealed record GrantProByOperatorCommand(SubscriptionSubject Subject, string Reason, int? ValidForPeriods, OperatorContext Operator);

public sealed record SuspendProByOperatorCommand(SubscriptionSubject Subject, string Reason, OperatorContext Operator);

public sealed record LiftProSuspensionByOperatorCommand(SubscriptionSubject Subject, string Reason, OperatorContext Operator);

public sealed class OperatorProHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _audit;

    public OperatorProHandler(ISubscriptionRepository subscriptions, OperatorAuditTrail audit)
    {
        _subscriptions = subscriptions;
        _audit = audit;
    }

    public Task GrantAsync(GrantProByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => GrantOnceAsync(command, now, cancellationToken));

    private async Task GrantOnceAsync(GrantProByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = SubscriptionOperatorActionRules.RequireReason(command.Reason);
        var existing = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        if (existing is null)
        {
            var created = Subscription.StartGranted(command.Subject, SubscriptionPlan.Pro, BillingPeriod.Month, now, reason, command.ValidForPeriods);
            await _subscriptions.AddAsync(created, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            existing.GrantByOperator(now, reason, command.ValidForPeriods);
        }

        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsProGrant, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task SuspendAsync(SuspendProByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => SuspendOnceAsync(command, now, cancellationToken));

    private async Task SuspendOnceAsync(SuspendProByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = SubscriptionOperatorActionRules.RequireReason(command.Reason);
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.SuspendByOperator(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsProSuspend, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task LiftSuspensionAsync(LiftProSuspensionByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => LiftSuspensionOnceAsync(command, now, cancellationToken));

    private async Task LiftSuspensionOnceAsync(LiftProSuspensionByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = SubscriptionOperatorActionRules.RequireReason(command.Reason);
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        subscription.LiftOperatorSuspension(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsProLift, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
