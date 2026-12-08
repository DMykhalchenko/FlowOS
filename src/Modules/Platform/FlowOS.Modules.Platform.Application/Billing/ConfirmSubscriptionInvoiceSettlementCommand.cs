// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #5163 — the human-attested settlement fact for the no-acquirer invoice path (ADR-0020: no signature, no
// callback, no cryptographic proof — someone confirms a bank transfer actually landed). ConfirmedBy must be
// sourced from the confirming operator's own authenticated identity at the caller boundary (the Web
// endpoint/admin surface), never accepted as a client-supplied field — the authorization boundary lives at
// the caller, same as GrantSubscriptionDiscountCommand.
//
// #5985/DEC-140 gives this action notify=yes, satisfied by a new SubscriptionSubjectNotificationHandler
// consumer on SubscriptionInvoiceSettlementConfirmed (FlowOS.Web.Billing) — the outbox event this method
// already raised drains to it, the same as every other subscription notice; no change needed here.
public sealed record ConfirmSubscriptionInvoiceSettlementCommand(
    SubscriptionSubject Subject, SubscriptionInvoiceId InvoiceId, string ConfirmedBy, OperatorContext Operator, string Reason);

public sealed class ConfirmSubscriptionInvoiceSettlementHandler
{
    private readonly ISubscriptionRepository _subscriptions;
    private readonly OperatorAuditTrail _audit;

    public ConfirmSubscriptionInvoiceSettlementHandler(ISubscriptionRepository subscriptions, OperatorAuditTrail audit)
    {
        _subscriptions = subscriptions;
        _audit = audit;
    }

    public Task HandleAsync(ConfirmSubscriptionInvoiceSettlementCommand command, DateTimeOffset now, CancellationToken cancellationToken)
        => SubscriptionConflict.RunAsync(() => HandleOnceAsync(command, now, cancellationToken));

    private async Task HandleOnceAsync(ConfirmSubscriptionInvoiceSettlementCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var reason = SubscriptionOperatorActionRules.RequireReason(command.Reason);
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        // A Cancelled subject resubscribes through the ordinary path, not by settling an invoice issued
        // before (or surviving) the cancellation — matching ReconcileBillingWebhookHandler's Capture branch,
        // which excludes Cancelled from the same grant for the same reason. Refused here rather than
        // silently acknowledged: unlike an unauthenticated acquirer webhook (which must never throw, or the
        // provider retries the doomed callback forever — #3210), this is a synchronous admin action with
        // nobody retrying it, so a clear typed refusal is the correct answer, not a silent no-op.
        if (subscription.Status == SubscriptionStatus.Cancelled)
            throw new InvalidOperationException("platform.subscription.cancelled_subscription_requires_resubscription");

        // #12386 — settling an invoice is a payment, and a payment does not lift the operator's suspension. Refused before the
        // invoice is marked, so no act and no «payment received» notice describe a period that was not granted.
        if (subscription.SuspendedByOperator)
            throw new InvalidOperationException("platform.subscription.suspended_by_operator");

        // Marks the invoice itself confirmed FIRST — its own guard (refuses a repeat confirmation) fires
        // before any period is advanced, so a double-submit can never activate or renew twice.
        var paidPeriod = subscription.ConfirmInvoiceSettlement(command.InvoiceId, command.ConfirmedBy, now);

        // The SAME door ReconcileBillingWebhookHandler.ApplyAsync uses for the acquirer path (its Capture
        // and Renewal success branches), guarded by the same Cancelled exclusion above — no second way to
        // grant Pro exists on this path.
        // #11972 (owner ruling 4, 02.12) — the paid period follows the time already held, not today: a trial or a paid period that
        // is still running ends first.
        // That includes the one-day bridge trial of a first hosted purchase, which the capture path does not keep: on this path an
        // operator confirms money that arrived by invoice, and the at most one day it adds is the subject's, deliberately.
        var periodEnd = subscription.NextPeriodStart(now).AddMonths(paidPeriod.Months());
        if (subscription.Status != SubscriptionStatus.Active)
            subscription.Activate(now, periodEnd, paidPeriod);
        else
            subscription.Renew(now, periodEnd, periodEnd, paidPeriod);

        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsInvoiceConfirm, command.Subject, reason);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
