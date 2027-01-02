// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Memberships.Infrastructure.Persistence;

public sealed class TeacherMembershipRepository : ITeacherMembershipRepository
{
    private readonly MembershipsDbContext _db;

    public TeacherMembershipRepository(MembershipsDbContext db) => _db = db;

    public Task<TeacherMembershipPlan?> FindPlanAsync(MembershipPlanId id, PlatformActorId teacherId, CancellationToken cancellationToken)
        => _db.TeacherMembershipPlans.FirstOrDefaultAsync(p => p.Id == id && p.ActorId == teacherId, cancellationToken);

    // AsNoTracking and an Id tiebreaker for the reasons MembershipPlanRepository gives: a pure DTO feed on a circuit-long scope,
    // and a price alone is not a total order.
    public async Task<IReadOnlyList<TeacherMembershipPlan>> GetPlansAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
        => await _db.TeacherMembershipPlans
            .AsNoTracking()
            .Where(p => p.ActorId == teacherId)
            .OrderBy(p => p.PriceKopecks).ThenBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public Task<TeacherMembership?> FindAsync(MembershipId id, PlatformActorId teacherId, CancellationToken cancellationToken)
        => _db.TeacherMemberships.FirstOrDefaultAsync(m => m.Id == id && m.ActorId == teacherId, cancellationToken);

    public Task<TeacherMembership?> FindByDrawnAttendanceAsync(Guid attendanceId, CancellationToken cancellationToken)
        => _db.TeacherMemberships.FirstOrDefaultAsync(m => m.ConsumedVisits.Any(v => v.AttendanceId == attendanceId), cancellationToken);

    public async Task<IReadOnlyList<Guid>> GetDrawnAttendanceIdsAsync(IReadOnlyCollection<Guid> attendanceIds, CancellationToken cancellationToken)
        => await _db.TeacherMemberships
            .SelectMany(m => m.ConsumedVisits)
            .Where(v => attendanceIds.Contains(v.AttendanceId))
            .Select(v => v.AttendanceId)
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TeacherMembership>> GetSoldToAsync(
        PlatformActorId teacherId, IReadOnlyCollection<PlatformActorId> studentIds, CancellationToken cancellationToken)
        => await _db.TeacherMemberships
            .AsNoTracking()
            .Where(m => m.ActorId == teacherId && studentIds.Contains(m.StudentId))
            .OrderBy(m => m.ValidUntil).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

    // Tracked, unlike the screens' reads: the account merge changes what it loads.
    public async Task<IReadOnlyList<TeacherMembershipPlan>> GetPlansToMoveAsync(PlatformActorId teacher, CancellationToken cancellationToken)
        => await _db.TeacherMembershipPlans
            .Where(p => p.ActorId == teacher)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TeacherMembership>> GetInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken)
        => await _db.TeacherMemberships
            .Where(m => m.ActorId == actor || m.StudentId == actor)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<TeacherMembership>> GetHeldByAsync(PlatformActorId studentId, CancellationToken cancellationToken)
        => await _db.TeacherMemberships
            .AsNoTracking()
            .Where(m => m.StudentId == studentId)
            .OrderBy(m => m.ValidUntil).ThenBy(m => m.Id)
            .ToListAsync(cancellationToken);

    public Task AddPlanAsync(TeacherMembershipPlan plan, CancellationToken cancellationToken)
    {
        _db.TeacherMembershipPlans.Add(plan);
        return Task.CompletedTask;
    }

    public Task AddAsync(TeacherMembership membership, CancellationToken cancellationToken)
    {
        _db.TeacherMemberships.Add(membership);
        return Task.CompletedTask;
    }

    public Task<TeacherMembershipSale?> FindSaleAsync(TeacherMembershipSaleId id, PlatformActorId teacherId, CancellationToken cancellationToken) =>
        _db.TeacherMembershipSales.FirstOrDefaultAsync(x => x.Id == id && x.ActorId == teacherId, cancellationToken);

    public async Task<IReadOnlyList<TeacherMembershipSale>> GetAwaitingSalesAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
        await _db.TeacherMembershipSales
            .Where(x => x.ActorId == teacherId && x.Status == TeacherMembershipSaleStatus.AwaitingPayment)
            .OrderBy(x => x.SoldAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherMembershipSale>> GetSalesInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        await _db.TeacherMembershipSales
            .Where(x => x.ActorId == actor || x.StudentId == actor)
            .OrderBy(x => x.SoldAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddSaleAsync(TeacherMembershipSale sale, CancellationToken cancellationToken)
    {
        _db.TeacherMembershipSales.Add(sale);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<TeacherMembershipGift>> GetIssuedGiftsPastDateAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken) =>
        await _db.TeacherMembershipGifts
            .Where(g => g.State == GiftState.Issued && g.ValidUntil < now)
            .OrderBy(g => g.ValidUntil)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherMembershipGift>> GetOpenGiftsOfTeacherAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
        await _db.TeacherMembershipGifts
            .Where(g => g.ActorId == teacherId && (g.State == GiftState.Issued || g.State == GiftState.Expired))
            .OrderBy(g => g.ValidUntil)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<TeacherMembershipGift?> FindGiftOfTeacherAsync(TeacherMembershipGiftId id, PlatformActorId teacherId, CancellationToken cancellationToken) =>
        _db.TeacherMembershipGifts.FirstOrDefaultAsync(g => g.Id == id && g.ActorId == teacherId, cancellationToken);

    public async Task<IReadOnlyList<TeacherGiftOrder>> GetGiftOrdersByIdsAsync(IReadOnlyList<TeacherGiftOrderId> ids, CancellationToken cancellationToken) =>
        await _db.TeacherGiftOrders.Where(o => ids.Contains(o.Id)).OrderBy(o => o.OrderedAt).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddGiftAsync(TeacherMembershipGift gift, CancellationToken cancellationToken)
    {
        _db.TeacherMembershipGifts.Add(gift);
        return Task.CompletedTask;
    }

    public Task<TeacherMembershipGift?> FindGiftByCodeAsync(GiftCode code, CancellationToken cancellationToken) =>
        _db.TeacherMembershipGifts.FirstOrDefaultAsync(g => g.Code == code, cancellationToken);

    public Task<TeacherMembershipGift?> FindGiftByPurchaseAsync(Guid purchaseId, PlatformActorId buyer, CancellationToken cancellationToken) =>
        _db.TeacherMembershipGifts.FirstOrDefaultAsync(g => g.PurchaseId == purchaseId && g.Buyer == buyer, cancellationToken);

    public async Task<IReadOnlyList<TeacherMembershipGift>> GetGiftsInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        await _db.TeacherMembershipGifts
            .Where(g => g.ActorId == actor || g.Buyer == actor || g.ActivatedBy == actor)
            .OrderBy(g => g.IssuedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task AddGiftOrderAsync(TeacherGiftOrder order, CancellationToken cancellationToken)
    {
        _db.TeacherGiftOrders.Add(order);
        return Task.CompletedTask;
    }

    public Task<TeacherGiftOrder?> FindGiftOrderAsync(TeacherGiftOrderId id, PlatformActorId buyer, CancellationToken cancellationToken) =>
        _db.TeacherGiftOrders.FirstOrDefaultAsync(o => o.Id == id && o.Buyer == buyer, cancellationToken);

    public Task<TeacherGiftOrder?> FindGiftOrderOfTeacherAsync(TeacherGiftOrderId id, PlatformActorId teacherId, CancellationToken cancellationToken) =>
        _db.TeacherGiftOrders.FirstOrDefaultAsync(o => o.Id == id && o.ActorId == teacherId, cancellationToken);

    public async Task<IReadOnlyList<TeacherGiftOrder>> GetAwaitingGiftOrdersAsync(PlatformActorId teacherId, CancellationToken cancellationToken) =>
        await _db.TeacherGiftOrders
            .Where(o => o.ActorId == teacherId && o.Status == TeacherGiftOrderStatus.AwaitingPayment)
            .OrderBy(o => o.OrderedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<TeacherGiftOrder>> GetDueGiftOrdersAsync(DateTimeOffset now, int batchSize, CancellationToken cancellationToken)
    {
        // ConfirmBy is OrderedAt plus a constant, so the database is asked for the order date.
        var orderedBefore = now.AddDays(-TeacherGiftOrder.ConfirmationDays);
        return await _db.TeacherGiftOrders
            .Where(o => o.Status == TeacherGiftOrderStatus.AwaitingPayment && o.OrderedAt <= orderedBefore)
            .OrderBy(o => o.OrderedAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<bool> TrySaveConcurrentlyAsync(TeacherGiftOrder order, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // Detached so its pending change is not saved again with the next row of the sweep.
            _db.Entry(order).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<TeacherGiftOrder>> GetGiftOrdersInvolvingAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        await _db.TeacherGiftOrders
            .Where(o => o.ActorId == actor || o.Buyer == actor)
            .OrderBy(o => o.OrderedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<bool> TrySaveConcurrentlyAsync(TeacherMembershipGift gift, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            // The whole save rolled back. Drop this gift and whatever was added with it (a refused membership, outbox rows), so a later call does not save them;
            // the other rows of a sweep stay tracked.
            _db.Entry(gift).State = EntityState.Detached;
            foreach (var added in _db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                added.State = EntityState.Detached;
            return false;
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
