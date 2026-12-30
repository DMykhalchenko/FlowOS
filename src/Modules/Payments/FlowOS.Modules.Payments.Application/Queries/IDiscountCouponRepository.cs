// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// Shares the unit of work of IOrderRepository: a coupon is spent in the save that writes the order.
public interface IDiscountCouponRepository
{
    // The one that expires first of those still usable.
    Task<DiscountCoupon?> FindUsableAsync(TenantId tenantId, Guid clientId, DateTimeOffset now, CancellationToken cancellationToken);

    // The coupon an order took, released or not.
    Task<DiscountCoupon?> FindByOrderAsync(TenantId tenantId, OrderId orderId, CancellationToken cancellationToken);

    Task<bool> ExistsForGrantAsync(TenantId tenantId, Guid sourceGrantId, CancellationToken cancellationToken);

    Task<IReadOnlyList<DiscountCoupon>> GetByClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    Task AddAsync(DiscountCoupon coupon, CancellationToken cancellationToken);

    void Remove(DiscountCoupon coupon);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // After a failed save: a drain batch shares one unit of work, so what is left tracked would fail the next message's save too.
    Task AbandonUnitOfWorkAsync() => Task.CompletedTask;
}
