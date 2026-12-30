// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Payments.Application;

internal sealed class InMemoryDiscountCoupons : IDiscountCouponRepository
{
    public List<DiscountCoupon> Store { get; } = [];

    public Task<DiscountCoupon?> FindUsableAsync(TenantId tenantId, Guid clientId, DateTimeOffset now, CancellationToken cancellationToken)
        => Task.FromResult(Store.Where(c => c.TenantId == tenantId && c.ClientId == clientId && c.IsUsable(now)).MinBy(c => c.ExpiresAt));

    public Task<DiscountCoupon?> FindByOrderAsync(TenantId tenantId, OrderId orderId, CancellationToken cancellationToken)
        => Task.FromResult(Store.FirstOrDefault(c => c.TenantId == tenantId && c.OrderId == orderId));

    public Task<bool> ExistsForGrantAsync(TenantId tenantId, Guid sourceGrantId, CancellationToken cancellationToken)
        => Task.FromResult(Store.Any(c => c.TenantId == tenantId && c.SourceGrantId == sourceGrantId));

    public Task<IReadOnlyList<DiscountCoupon>> GetByClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DiscountCoupon>>(Store.Where(c => c.TenantId == tenantId && c.ClientId == clientId).ToList());

    public Task AddAsync(DiscountCoupon coupon, CancellationToken cancellationToken)
    {
        Store.Add(coupon);
        return Task.CompletedTask;
    }

    public void Remove(DiscountCoupon coupon) => Store.Remove(coupon);

    public bool FailsToSave { get; set; }

    public int Abandoned { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        FailsToSave ? Task.FromException(new InvalidOperationException("save failed")) : Task.CompletedTask;

    public Task AbandonUnitOfWorkAsync()
    {
        Abandoned++;
        return Task.CompletedTask;
    }
}
