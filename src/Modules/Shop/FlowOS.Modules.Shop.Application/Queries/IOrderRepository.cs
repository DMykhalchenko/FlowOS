// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Shop.Domain.Aggregates;
using FlowOS.Modules.Shop.Domain.ValueObjects;

namespace FlowOS.Modules.Shop.Application.Queries;

public interface IOrderRepository
{
    Task<Order?> FindAsync(OrderId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Order>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);

    // The «Замовлення» cell's window (#2520): every order PLACED in [from, to], any status, newest first.
    // Status must not be filtered — it is what places the row on the axis (pending above «зараз», confirmed
    // and cancelled below).
    Task<IReadOnlyList<Order>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // #7486 — every order of one client in this tenant, any status: the merge step reads the retired client's rows fresh.
    Task<IReadOnlyList<Order>> GetByClientAsync(TenantId tenantId, ShopClientId clientId, CancellationToken cancellationToken);
    // #9392 — the orders of every studio still waiting for money that were placed before the cutoff, oldest first: the lapse sweep's batch.
    Task<IReadOnlyList<Order>> GetPendingPlacedBeforeAsync(DateTimeOffset cutoff, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task AddAsync(Order order, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
