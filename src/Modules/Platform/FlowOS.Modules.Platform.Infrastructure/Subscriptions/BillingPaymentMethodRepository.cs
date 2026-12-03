// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Persistence for the platform-billing card-on-file (#3180b/d) over the shared PlatformDbContext. AddAsync
// only tracks the aggregate — the commit is the reconcile handler's single SaveChanges, so a new method,
// the subscription transition, and the dedup row land in one transaction.
public sealed class BillingPaymentMethodRepository : IBillingPaymentMethodRepository
{
    private readonly PlatformDbContext _db;

    public BillingPaymentMethodRepository(PlatformDbContext db) => _db = db;

    public Task AddAsync(BillingPaymentMethod method, CancellationToken cancellationToken)
    {
        _db.BillingPaymentMethods.Add(method);
        return Task.CompletedTask;
    }

    public Task<BillingPaymentMethod?> FindByIdAsync(BillingPaymentMethodId id, CancellationToken cancellationToken)
        => _db.BillingPaymentMethods.FirstOrDefaultAsync(m => m.Id == id, cancellationToken);

    public async Task<IReadOnlyList<BillingPaymentMethod>> GetBySubjectAsync(SubscriptionSubject subject, CancellationToken cancellationToken)
        => await _db.BillingPaymentMethods
            .Where(m => m.Subject.Kind == subject.Kind && m.Subject.Id == subject.Id)
            .OrderBy(m => m.SavedAt)
            .ThenBy(m => m.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
}
