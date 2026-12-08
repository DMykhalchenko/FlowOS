// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class QueuedMonobankCallbackRepository : IQueuedMonobankCallbackRepository
{
    private readonly PaymentsDbContext _db;
    public QueuedMonobankCallbackRepository(PaymentsDbContext db) => _db = db;

    public Task<QueuedMonobankCallback?> FindAsync(
        TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken cancellationToken)
        => _db.QueuedMonobankCallbacks.FirstOrDefaultAsync(
            q => q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback,
            cancellationToken);

    public Task<int> CountAsync(TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken cancellationToken)
        => _db.QueuedMonobankCallbacks.CountAsync(
            // #12396 — the cap bounds deliveries from outside; a recheck is FlowOS's own row and must not take one of their places.
            q => q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback
                 && !q.BodyHash.StartsWith(QueuedMonobankCallback.StatusRecheckPrefix),
            cancellationToken);

    public Task<bool> ExistsAsync(
        TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, string bodyHash, CancellationToken cancellationToken)
        => _db.QueuedMonobankCallbacks.AnyAsync(
            q => q.TenantId == tenantId && q.MonobankInvoiceId == invoiceId && q.IsWalletCallback == isWalletCallback && q.BodyHash == bodyHash,
            cancellationToken);

    public async Task<bool> TryAddAsync(QueuedMonobankCallback callback, CancellationToken cancellationToken)
    {
        _db.QueuedMonobankCallbacks.Add(callback);

        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // uq_queued_monobank_callbacks_tenant_invoice_kind_body tripped — a concurrent unresolvable
            // delivery of the same body for the same (tenant, invoice, kind) committed first. Detach so the DbContext
            // isn't left tracking a half-added entity.
            _db.Entry(callback).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<QueuedMonobankCallback>> GetPendingAsync(int batchSize, CancellationToken cancellationToken)
        => await _db.QueuedMonobankCallbacks
            .Where(q => q.Status == QueuedCallbackStatus.Pending)
            .OrderBy(q => q.ReceivedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
