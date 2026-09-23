// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Persistence for the qualified-signature workflow aggregate (#5356, #4507). Keyed by its own id, like
// BillingPaymentMethod — unlike Subscription, several signing requests exist per subject over time (one
// licence contract, N period Acts), so there is no "find the one for this subject" lookup here.
public interface IDocumentSigningRequestRepository
{
    Task<DocumentSigningRequest?> FindByIdAsync(DocumentSigningRequestId id, CancellationToken cancellationToken);

    Task AddAsync(DocumentSigningRequest request, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // #5983 — the operator detail's «Підписання документів» section: every signing request this
    // subscription has ever had (a licence contract, N period Acts), newest first. Capped by the caller,
    // same reasoning as ISubscriptionRepository.ListAllAsync's own bound (DEC-093).
    Task<IReadOnlyList<DocumentSigningRequest>> ListBySubscriptionIdAsync(
        SubscriptionId subscriptionId, int limit, CancellationToken cancellationToken);

    // #6036 — the PeriodAct outbox handler's idempotency guard: at most one request exists per confirmed
    // invoice, since a redelivered SubscriptionInvoiceSettlementConfirmed must not open a second one.
    Task<DocumentSigningRequest?> FindByInvoiceIdAsync(
        SubscriptionInvoiceId invoiceId, CancellationToken cancellationToken);

    // #6036 — the LicenceContract-on-activation handler's idempotency guard: an OPEN (non-terminal)
    // LicenceContract request already covers this activation, so a redelivered/resubscription-adjacent
    // SubscriptionActivated must not open a second one while one is still pending or awaiting a signature.
    // A prior request that reached Signed/Expired/Cancelled does not count — a lapsed subject who
    // resubscribes concludes a NEW contract (the same reasoning SubscriptionTermsAccepted's own re-raise
    // on resubscription already applies to acceptance evidence).
    Task<DocumentSigningRequest?> FindOpenLicenceContractRequestAsync(
        SubscriptionId subscriptionId, CancellationToken cancellationToken);
}
