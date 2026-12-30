// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class DiscountCouponRepository : IDiscountCouponRepository
{
    private readonly PaymentsDbContext _db;

    public DiscountCouponRepository(PaymentsDbContext db) => _db = db;

    public Task<DiscountCoupon?> FindUsableAsync(TenantId tenantId, Guid clientId, DateTimeOffset now, CancellationToken cancellationToken)
        => _db.DiscountCoupons
            .Where(c => c.TenantId == tenantId && c.ClientId == clientId && c.ExpiresAt > now && (c.OrderId == null || c.ReleasedAt != null))
            .OrderBy(c => c.ExpiresAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<DiscountCoupon?> FindByOrderAsync(TenantId tenantId, OrderId orderId, CancellationToken cancellationToken)
        => _db.DiscountCoupons.FirstOrDefaultAsync(c => c.TenantId == tenantId && c.OrderId == orderId, cancellationToken);

    public Task<bool> ExistsForGrantAsync(TenantId tenantId, Guid sourceGrantId, CancellationToken cancellationToken)
        => _db.DiscountCoupons.AnyAsync(c => c.TenantId == tenantId && c.SourceGrantId == sourceGrantId, cancellationToken);

    public async Task<IReadOnlyList<DiscountCoupon>> GetByClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
        => await _db.DiscountCoupons.Where(c => c.TenantId == tenantId && c.ClientId == clientId).OrderBy(c => c.ExpiresAt).ThenBy(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(DiscountCoupon coupon, CancellationToken cancellationToken)
    {
        _db.DiscountCoupons.Add(coupon);
        return Task.CompletedTask;
    }

    public void Remove(DiscountCoupon coupon) => _db.DiscountCoupons.Remove(coupon);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public Task AbandonUnitOfWorkAsync() => _db.AbandonUnitOfWorkAsync();
}
