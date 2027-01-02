// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipPurchaseRepository : IMembershipPurchaseRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipPurchaseRepository(MembershipsDbContext db) => _db = db;

    public Task<MembershipPurchase?> FindAsync(MembershipPurchaseId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.MembershipPurchases.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, cancellationToken);

    public Task<MembershipPurchase?> FindLatestForPlanAsync(
        TenantId tenantId, MembershipClientId clientId, MembershipPlanId planId, bool gift, CancellationToken cancellationToken)
        => _db.MembershipPurchases
            .Where(p => p.TenantId == tenantId && p.ClientId == clientId && p.PlanId == planId && (p.GiftBuyer != null) == gift)
            .OrderByDescending(p => p.RequestedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MembershipPurchase>> FindAllByClientAsync(TenantId tenantId, MembershipClientId clientId, CancellationToken cancellationToken)
        => await _db.MembershipPurchases
            .Where(p => p.TenantId == tenantId && p.ClientId == clientId)
            .OrderBy(p => p.RequestedAt)
            .ToListAsync(cancellationToken);

    public async Task<long?> FindSalePriceKopecksAsync(TenantId tenantId, MembershipId membershipId, CancellationToken cancellationToken)
        => await _db.MembershipPurchases
            .Where(p => p.TenantId == tenantId && p.MembershipId == membershipId && p.Status == MembershipPurchaseStatus.Completed)
            .OrderByDescending(p => p.RequestedAt)
            .Select(p => (long?)p.PriceKopecks)
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MembershipPurchase>> GetGiftsOfBuyerAsync(PlatformActorId buyer, IReadOnlyCollection<MembershipPurchaseId> purchaseIds, CancellationToken cancellationToken)
    {
        var ids = purchaseIds.Distinct().ToList();
        return await _db.MembershipPurchases
            .Where(p => ids.Contains(p.Id) && p.GiftBuyer == buyer) // order-free: matched to payment rows by id
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MembershipPurchase>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<MembershipPurchaseId> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Distinct().ToList();
        return await _db.MembershipPurchases
            .Where(p => p.TenantId == tenantId && wanted.Contains(p.Id)) // order-free: matched to gift rows by id
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<MembershipPurchase>> GetByGiftBuyerAsync(PlatformActorId buyer, CancellationToken cancellationToken)
        => await _db.MembershipPurchases
            .Where(p => p.GiftBuyer == buyer)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddAsync(MembershipPurchase purchase, CancellationToken cancellationToken)
    {
        _db.MembershipPurchases.Add(purchase);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
