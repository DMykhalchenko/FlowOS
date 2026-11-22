// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class QueuedLiqPayCallbackRepository : IQueuedLiqPayCallbackRepository
{
    private readonly PaymentsDbContext _db;
    public QueuedLiqPayCallbackRepository(PaymentsDbContext db) => _db = db;

    public Task<int> CountAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken)
        => _db.QueuedLiqPayCallbacks.CountAsync(q => q.TenantId == tenantId && q.ProviderOrderRef == providerOrderRef, cancellationToken);

    public Task<bool> ExistsAsync(TenantId tenantId, string providerOrderRef, string bodyHash, CancellationToken cancellationToken)
        => _db.QueuedLiqPayCallbacks.AnyAsync(
            q => q.TenantId == tenantId && q.ProviderOrderRef == providerOrderRef && q.BodyHash == bodyHash, cancellationToken);

    public async Task<bool> TryAddAsync(QueuedLiqPayCallback callback, CancellationToken cancellationToken)
    {
        _db.QueuedLiqPayCallbacks.Add(callback);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.Entry(callback).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<QueuedLiqPayCallback>> GetPendingAsync(int batchSize, CancellationToken cancellationToken)
        => await _db.QueuedLiqPayCallbacks
            .Where(q => q.Status == QueuedCallbackStatus.Pending)
            .OrderBy(q => q.ReceivedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
