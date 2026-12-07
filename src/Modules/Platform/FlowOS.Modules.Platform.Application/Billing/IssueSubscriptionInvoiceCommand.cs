// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Billing;

// #5163 — the no-acquirer settlement path (ADR-0020): an invoice is issued for bank-transfer payment, the
// subscription waits, and only ConfirmSubscriptionInvoiceSettlementCommand activates it. Deliberately NOT
// StartSubscriptionPurchaseCommand: that command's source of truth for "a payment happened" is a signed
// acquirer callback, which an invoice categorically does not have — there is no callback, no signature, no
// synchronous response to source it from.
//
// Branches on whether the subject already has a subscription: mirrors StartSubscriptionPurchaseHandler for
// a first purchase (terms acceptance, trial row creation) but issues an invoice instead of a hosted
// checkout; or simply issues a renewal invoice against an existing subscription, with no re-acceptance —
// exactly like the acquirer's own token-charge renewal never re-records acceptance.
public sealed record IssueSubscriptionInvoiceCommand(
    SubscriptionSubject Subject,
    BillingPeriod Period,
    string Reference,
    IReadOnlyList<AcceptedTermsEdition> AcceptedTermsShown,
    OperatorContext Operator);

public sealed class IssueSubscriptionInvoiceHandler
{
    // Mirrors StartSubscriptionPurchaseHandler's own bridge trial, but longer: a bank transfer realistically
    // takes days to clear, not the minutes a browser checkout assumes. Open question named in #5163's design
    // (not solved here): FindTrialsToExpireAsync is untouched by this change and will still lapse a subject
    // whose invoice is genuinely pending past this window — a named fast-follow, not a silent risk.
    private static readonly TimeSpan InvoiceBridgeTrialLength = TimeSpan.FromDays(14);

    private readonly ISubscriptionRepository _subscriptions;
    private readonly IAcceptedTermsResolver _acceptedTerms;
    private readonly OperatorAuditTrail _audit;

    public IssueSubscriptionInvoiceHandler(
        ISubscriptionRepository subscriptions, IAcceptedTermsResolver acceptedTerms, OperatorAuditTrail audit)
    {
        _subscriptions = subscriptions;
        _acceptedTerms = acceptedTerms;
        _audit = audit;
    }

    public async Task<SubscriptionInvoiceId> HandleAsync(
        IssueSubscriptionInvoiceCommand command, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var amount = SubscriptionPlanPricing.PriceFor(command.Subject.Kind, command.Period);
        var subscription = await _subscriptions.FindBySubjectAsync(command.Subject, cancellationToken).ConfigureAwait(false);

        if (subscription is null)
        {
            // #4890 — resolved and checked BEFORE any row is created, same disclosure-must-match-evidence
            // rule as the acquirer purchase path.
            var accepted = await _acceptedTerms.ResolveInForceAsync(cancellationToken).ConfigureAwait(false);
            if (SubscriptionAcceptedTerms.Required.Any(k => accepted.All(d => d.Kind != k)))
                throw new InvalidOperationException("platform.subscription.terms_not_published");
            if (!ShowsExactly(command.AcceptedTermsShown, accepted))
                throw new InvalidOperationException("platform.subscription.terms_changed");

            subscription = Subscription.StartTrial(
                command.Subject, SubscriptionPlan.Pro, command.Period, now, InvoiceBridgeTrialLength);
            // The invoice's own reference is the evidence "which payment this settles under" — there is no
            // acquirer order_id on this path, and the reference is at least as legible on the subscription's
            // own disclosure ledger.
            subscription.RecordTermsAcceptance(accepted, command.Reference, now);
            await _subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
        }

        var invoiceId = subscription.IssueInvoice(command.Reference, amount.Kopecks, now, command.Period);
        _audit.StageSubscriptionChange(command.Operator, OperatorAuditActions.SubscriptionsInvoiceIssue, command.Subject, command.Reference);
        await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return invoiceId;
    }

    // Set equality on (kind, version) — same rule as StartSubscriptionPurchaseHandler's own check: order is
    // a rendering concern, membership and edition are not.
    private static bool ShowsExactly(
        IReadOnlyList<AcceptedTermsEdition> shown, IReadOnlyList<AcceptedLegalDocument> inForce)
        => shown.Count == inForce.Count
           && inForce.All(d => shown.Any(s => s.Kind == d.Kind && s.Version == d.Version));
}
