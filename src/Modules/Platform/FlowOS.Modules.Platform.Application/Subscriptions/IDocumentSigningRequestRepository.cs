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
}
