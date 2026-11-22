// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// #10937 B6 — see QueuedLiqPayCallback. Same shape as IQueuedMonobankCallbackRepository, keyed by the provider order reference.
public interface IQueuedLiqPayCallbackRepository
{
    // How many rows (any status) the queue already holds for this (tenant, order reference): the bound on what a caller who merely knows a reference can add.
    Task<int> CountAsync(TenantId tenantId, string providerOrderRef, CancellationToken cancellationToken);
    // Whether this exact body (by hash) is already queued for the key, in any status — a verbatim redelivery.
    Task<bool> ExistsAsync(TenantId tenantId, string providerOrderRef, string bodyHash, CancellationToken cancellationToken);
    // Returns false (instead of throwing) when a concurrent delivery already inserted the same body for the same key.
    Task<bool> TryAddAsync(QueuedLiqPayCallback callback, CancellationToken cancellationToken);
    // Oldest-first, bounded batch of still-Pending rows, so a row that never resolves is aged out by the sweep's MaxAge instead of starving younger ones (#5073).
    Task<IReadOnlyList<QueuedLiqPayCallback>> GetPendingAsync(int batchSize, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
