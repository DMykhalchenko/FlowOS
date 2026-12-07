// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #5985/DEC-140 — the operator lifecycle actions: extend trial, retry a charge, stop/restart dunning,
// cancel on the subject's own request. Same shape as AccountControlHandler (#5976/DEC-141): the reason and
// the audit entry staged in the same unit of work as the change are enforced HERE; authorization (which
// role may call which method) is the caller's, same as every other Web client on this page.
//
// Notification (DEC-140 item 10) is deliberately NOT called from here — each domain method below already
// raises its own event (SubscriptionTrialExtended, SubscriptionCancellationScheduled, ...), and the
// universal domain-event outbox (#2544) drains it atomically with SaveChangesAsync. A
// SubscriptionSubjectNotificationHandler (FlowOS.Web.Billing, #4631's own pattern — ChargeFailed/Suspended/
// TrialExpired/DiscountExpired already work this way) is the consumer that tells the subject; wiring a
// second, synchronous notify call here would be a second door onto the same fact.
public sealed class SubscriptionOperatorActionHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _audit;

    public SubscriptionOperatorActionHandler(ISubscriptionRepository subscriptions, OperatorAuditTrail audit)
    {
        _subscriptions = subscriptions;
        _audit = audit;
    }

    public Task ExtendTrialAsync(ExtendSubscriptionTrialCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => ExtendTrialOnceAsync(command, now, cancellationToken));

    private async Task ExtendTrialOnceAsync(ExtendSubscriptionTrialCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.ExtendTrial(command.Days, now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsTrialExtend, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task GrantGraceAsync(GrantSubscriptionGraceCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => GrantGraceOnceAsync(command, now, cancellationToken));

    private async Task GrantGraceOnceAsync(GrantSubscriptionGraceCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.GrantGrace(command.Days, now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsGraceGrant, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task RetryChargeAsync(RetrySubscriptionChargeCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => RetryChargeOnceAsync(command, now, cancellationToken));

    private async Task RetryChargeOnceAsync(RetrySubscriptionChargeCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.RequestImmediateChargeRetry(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsChargeRetry, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task StopDunningAsync(StopSubscriptionDunningCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => StopDunningOnceAsync(command, now, cancellationToken));

    private async Task StopDunningOnceAsync(StopSubscriptionDunningCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.StopDunning(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsDunningStop, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task RestartDunningAsync(RestartSubscriptionDunningCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => RestartDunningOnceAsync(command, now, cancellationToken));

    private async Task RestartDunningOnceAsync(RestartSubscriptionDunningCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.RestartDunning(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsDunningRestart, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task CancelAsync(CancelSubscriptionByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => CancelOnceAsync(command, now, cancellationToken));

    private async Task CancelOnceAsync(CancelSubscriptionByOperatorCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var subscription = await FindAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        subscription.ScheduleCancellation(now);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsCancel, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string RequireReason(string? reason) => SubscriptionOperatorActionRules.RequireReason(reason);

    private async Task<Subscription> FindAsync(SubscriptionSubject subject, CancellationToken cancellationToken) =>
        await _subscriptions.FindBySubjectAsync(subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");
}
