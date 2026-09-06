// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #5163 — the human-attested settlement fact for the no-acquirer invoice path (ADR-0020: no signature, no
// callback, no cryptographic proof — someone confirms a bank transfer actually landed). ConfirmedBy must be
// sourced from the confirming operator's own authenticated identity at the caller boundary (the Web
// endpoint/admin surface), never accepted as a client-supplied field — the authorization boundary lives at
// the caller, same as GrantSubscriptionDiscountCommand.
public sealed record ConfirmSubscriptionInvoiceSettlementCommand(
    SubscriptionSubject Subject, SubscriptionInvoiceId InvoiceId, string ConfirmedBy);

public sealed class ConfirmSubscriptionInvoiceSettlementHandler
{
    private readonly ISubscriptionRepository _subscriptions;

    public ConfirmSubscriptionInvoiceSettlementHandler(ISubscriptionRepository subscriptions)
    {
        _subscriptions = subscriptions;
    }

    public async Task HandleAsync(
        ConfirmSubscriptionInvoiceSettlementCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("platform.subscription.not_found");

        // Marks the invoice itself confirmed FIRST — its own guard (refuses a repeat confirmation) fires
        // before any period is advanced, so a double-submit can never activate or renew twice.
        subscription.ConfirmInvoiceSettlement(command.InvoiceId, command.ConfirmedBy, now);

        // The SAME door ReconcileBillingWebhookHandler.ApplyAsync uses for the acquirer path (its Capture
        // and Renewal success branches) — no second way to grant Pro exists on this path.
        var periodEnd = now.AddMonths(subscription.Period.Months());
        if (subscription.Status != SubscriptionStatus.Active)
            subscription.Activate(now, periodEnd);
        else
            subscription.Renew(now, periodEnd, periodEnd);

        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
