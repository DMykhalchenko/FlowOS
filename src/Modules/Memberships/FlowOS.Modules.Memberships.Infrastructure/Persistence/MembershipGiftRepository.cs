// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class MembershipGiftRepository : IMembershipGiftRepository
{
    private readonly MembershipsDbContext _db;
    public MembershipGiftRepository(MembershipsDbContext db) => _db = db;

    public Task AddAsync(MembershipGift gift, CancellationToken cancellationToken)
    {
        _db.MembershipGifts.Add(gift);
        return Task.CompletedTask;
    }

    public Task<MembershipGift?> FindByCodeAsync(GiftCode code, CancellationToken cancellationToken)
        => _db.MembershipGifts.FirstOrDefaultAsync(g => g.Code == code, cancellationToken);

    public Task<MembershipGift?> FindAsync(TenantId tenantId, MembershipGiftId giftId, CancellationToken cancellationToken)
        => _db.MembershipGifts.FirstOrDefaultAsync(g => g.TenantId == tenantId && g.Id == giftId, cancellationToken);

    public Task<MembershipGift?> FindByPurchaseAsync(TenantId tenantId, Guid purchaseId, CancellationToken cancellationToken)
        => _db.MembershipGifts.FirstOrDefaultAsync(g => g.TenantId == tenantId && g.PurchaseId == purchaseId, cancellationToken);

    public async Task<IReadOnlyList<MembershipGift>> GetByPurchasesAsync(IReadOnlyCollection<Guid> purchaseIds, CancellationToken cancellationToken)
        => await _db.MembershipGifts
            .Where(g => purchaseIds.Contains(g.PurchaseId)) // order-free: matched to payment rows by purchase id
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MembershipGift>> GetInvolvingActorAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => await _db.MembershipGifts
            .Where(g => g.Buyer == actor || g.ActivatedBy == actor)
            .OrderBy(g => g.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MembershipGift>> GetUnactivatedAsync(TenantId tenantId, DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.MembershipGifts
            .Where(g => g.TenantId == tenantId && g.State == GiftState.Issued && g.ValidUntil >= now)
            .OrderBy(g => g.ValidUntil)
            .ThenBy(g => g.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MembershipGift>> GetReturnedSinceAsync(TenantId tenantId, DateTimeOffset since, CancellationToken cancellationToken)
        => await _db.MembershipGifts
            .Where(g => g.TenantId == tenantId && g.State == GiftState.Refunded && g.RefundedAt >= since)
            .OrderByDescending(g => g.RefundedAt)
            .ThenBy(g => g.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<MembershipGift>> GetIssuedPastDateAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
        => await _db.MembershipGifts
            .Where(g => g.State == GiftState.Issued && g.ValidUntil < now)
            .OrderBy(g => g.ValidUntil)
            .ThenBy(g => g.Id)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> TrySaveConcurrentlyAsync(MembershipGift gift, CancellationToken cancellationToken)
    {
        var before = new HashSet<object>(
            _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).Select(e => e.Entity), ReferenceEqualityComparer.Instance);
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Drop what THIS attempt added (the gift's outbox rows) and detach the gift, so the next row of the sweep is not saved with them.
            foreach (var added in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added && !before.Contains(e.Entity)).ToList())
                added.State = EntityState.Detached;

            _db.Entry(gift).State = EntityState.Detached;
            return false;
        }
    }
}
