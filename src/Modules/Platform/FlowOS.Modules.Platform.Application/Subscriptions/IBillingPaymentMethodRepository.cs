// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Persistence for the platform-billing card-on-file aggregate (#3180b/d). A SIBLING of Subscription with an
// independent lifecycle, so its own port. Backed by the SAME scoped PlatformDbContext as
// ISubscriptionRepository, so a single SaveChanges commits a new method, the subscription transition, and
// the dedup row in one transaction — do not call SaveChanges here mid-reconcile.
public interface IBillingPaymentMethodRepository
{
    Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken);

    // Loads the card-on-file a due subscription points at (#3180f) so the scheduler can charge its token.
    Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken);

    // #12068 — every card-on-file saved for one subject, revoked ones included, for the erasure of an account; tracked, committed by the caller.
    Task<IReadOnlyList<BillingPaymentMethod>> GetBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken);
}
