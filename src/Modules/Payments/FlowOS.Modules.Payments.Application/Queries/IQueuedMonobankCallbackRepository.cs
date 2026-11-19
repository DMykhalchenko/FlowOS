// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

public interface IQueuedMonobankCallbackRepository
{
    Task<QueuedMonobankCallback?> FindAsync(
        TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken cancellationToken);
    // #10905 (audit B1) — how many rows (any status) the queue already holds for this (tenant, invoice, kind): the bound on what a caller who merely knows an invoice id can add.
    Task<int> CountAsync(TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, CancellationToken cancellationToken);
    // Whether this exact body (by hash) is already queued for the key, in any status — a verbatim redelivery.
    Task<bool> ExistsAsync(
        TenantId tenantId, MonobankInvoiceId invoiceId, bool isWalletCallback, string bodyHash, CancellationToken cancellationToken);
    // Persists a newly-queued callback, returning false (instead of throwing) if a concurrent
    // delivery already inserted the same body for the same (tenant, invoice, kind) — mirrors
    // StoredPaymentMethodRepository.TryAddAsync against the same class of race.
    Task<bool> TryAddAsync(QueuedMonobankCallback callback, CancellationToken cancellationToken);
    // Oldest-first, bounded batch of still-Pending rows — same OrderBy(ReceivedAt).Take(N) shape as
    // GetStuckMonobankInvoicesAsync, so a row that never resolves stays at the head and is aged out
    // by the replay sweep's own MaxAge rather than starving every younger row behind it (#5073).
    Task<IReadOnlyList<QueuedMonobankCallback>> GetPendingAsync(int batchSize, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
