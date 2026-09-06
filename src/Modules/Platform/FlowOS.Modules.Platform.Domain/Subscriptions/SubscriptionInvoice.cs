// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// #5163 — the record of ONE invoice ("счёт-фактура") issued against a Subscription for the no-acquirer
// settlement-by-bank-transfer path (ADR-0020: this is deliberately NOT a PlatformBilling:Provider — there
// is no signature, no callback, no synchronous response, only a human-attested fact of settlement).
// Reference is the operator's own accounting-document number; the money itself moves outside any API this
// platform touches. Owned by Subscription, the same shape as AcceptedLegalDocument — but with identity and
// a short lifecycle of its own, because a caller must be able to name WHICH invoice a later confirmation
// resolves.
public sealed class SubscriptionInvoice
{
    public SubscriptionInvoiceId Id { get; }

    // `= null!` for the EF materialization constructor below, which assigns nothing: without it the
    // compiler is right that this non-nullable property can leave a constructor null (CS8618), and
    // that is an ERROR in Release and only a warning in Debug (Directory.Build.props escalates
    // warnings when Configuration == Release). The whole solution therefore built green in Debug
    // while the container's `dotnet publish -c Release` failed, which is #5215. The invariant the
    // annotation gives up is enforced where it can be: `Issue` refuses a blank reference, and every
    // other way to obtain an instance goes through it. Matches StudentProfile.DisplayName /
    // PractitionerProfile.DisplayName, the repo's existing shape for this exact situation.
    public string Reference { get; } = null!;
    public long AmountKopecks { get; }
    public BillingPeriod Period { get; }
    public DateTimeOffset IssuedAt { get; }
    public SubscriptionInvoiceStatus Status { get; private set; }

    // Who attested the settlement, and when — the evidence DoD requires ("кто подтвердил и когда,
    // восстановимо постфактум"). Free-text identity, matching PrivacyRequest.ResolvedBy: the authorization
    // boundary (who is ALLOWED to confirm) lives at the caller, this only records who DID.
    public string? ConfirmedBy { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }

    private SubscriptionInvoice() { }

    private SubscriptionInvoice(
        SubscriptionInvoiceId id, string reference, long amountKopecks, BillingPeriod period, DateTimeOffset issuedAt)
    {
        Id = id;
        Reference = reference;
        AmountKopecks = amountKopecks;
        Period = period;
        IssuedAt = issuedAt;
        Status = SubscriptionInvoiceStatus.Issued;
    }

    public static SubscriptionInvoice Issue(string reference, long amountKopecks, BillingPeriod period, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reference))
            throw new InvalidOperationException("platform.subscription.invoice_reference_required");
        if (amountKopecks <= 0)
            throw new InvalidOperationException("platform.subscription.invoice_amount_invalid");

        return new SubscriptionInvoice(SubscriptionInvoiceId.New(), reference, amountKopecks, period, now);
    }

    // Idempotency backstop (DoD: "a repeat confirmation does not extend the period twice") — refuses rather
    // than no-ops, so a caller that confirms the same invoice twice learns it, instead of silently granting
    // a second period. The owning Subscription is what actually applies the settlement (Activate/Renew); this
    // only marks the invoice itself settled, once.
    internal void Confirm(string confirmedBy, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(confirmedBy))
            throw new InvalidOperationException("platform.subscription.invoice_confirmer_required");
        if (Status != SubscriptionInvoiceStatus.Issued)
            throw new InvalidOperationException("platform.subscription.invoice_already_confirmed");

        Status = SubscriptionInvoiceStatus.Confirmed;
        ConfirmedBy = confirmedBy;
        ConfirmedAt = now;
    }
}
