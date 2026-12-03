// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Booking.Infrastructure.Persistence;

public sealed class WaitlistRepository : IWaitlistRepository
{
    private readonly BookingDbContext _db;

    public WaitlistRepository(BookingDbContext db) => _db = db;

    public Task<WaitlistEntry?> FindAsync(WaitlistEntryId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e => e.Id == id && e.TenantId == tenantId, cancellationToken);

    public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken)
        => FindQueuedAsync(tenantId, BookingSubject.OfClient(clientId), slotId, cancellationToken);

    public Task<WaitlistEntry?> FindQueuedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e =>
                  e.TenantId == tenantId &&
                  e.SubjectKind == subject.Kind &&
                  e.SubjectId == subject.Id &&
                  e.SlotId == slotId &&
                  e.Status == WaitlistStatus.Queued,
              cancellationToken);

    public Task<WaitlistEntry?> FindPromotedAsync(TenantId tenantId, BookingSubject subject, SlotId slotId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e =>
                  e.TenantId == tenantId &&
                  e.SubjectKind == subject.Kind &&
                  e.SubjectId == subject.Id &&
                  e.SlotId == slotId &&
                  e.Status == WaitlistStatus.Promoted,
              cancellationToken);

    public Task<WaitlistEntry?> FindPromotedForBookingAsync(
        TenantId tenantId, BookingId cancelledBookingId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .FirstOrDefaultAsync(e =>
                  e.TenantId == tenantId &&
                  e.PromotedForBookingId == cancelledBookingId,
              cancellationToken);

    public async Task<IReadOnlyList<WaitlistEntry>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.WaitlistEntries
                    .Where(e => e.TenantId == tenantId && e.JoinedAtUtc >= from && e.JoinedAtUtc <= to)
                    .OrderBy(e => e.Position)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    // Cross-tenant by design (see IWaitlistRepository): the caller's clients are the scope.
    public async Task<IReadOnlyList<WaitlistEntry>> GetQueuedByClientsAcrossTenantsAsync(
        IReadOnlyCollection<ClientId> clientIds, CancellationToken cancellationToken)
    {
        if (clientIds.Count == 0)
            return [];

        var ids = clientIds.Select(c => c.Value).Distinct().ToList();
        return await _db.WaitlistEntries
            .Where(e => e.SubjectKind == BookingSubjectKind.Client && ids.Contains(e.SubjectId) && e.Status == WaitlistStatus.Queued)
            .OrderBy(e => e.JoinedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Cross-tenant by design (see IWaitlistRepository): the viewer's own actor id is the scope.
    public async Task<IReadOnlyList<WaitlistEntry>> GetQueuedByActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _db.WaitlistEntries
            .Where(e => e.SubjectKind == BookingSubjectKind.PlatformActor && e.SubjectId == actorId.Value && e.Status == WaitlistStatus.Queued)
            .OrderBy(e => e.JoinedAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    // Cross-tenant by design (see IWaitlistRepository): the slot set is the scope.
    public async Task<IReadOnlyList<WaitlistEntry>> GetAllByClientAsync(TenantId tenantId, ClientId clientId, CancellationToken cancellationToken) =>
        await _db.WaitlistEntries
            .Where(e => e.TenantId == tenantId && e.SubjectKind == BookingSubjectKind.Client && e.SubjectId == clientId.Value)
            .OrderBy(e => e.JoinedAtUtc)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WaitlistEntry>> GetAllByActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        await _db.WaitlistEntries
            .Where(e => e.SubjectKind == BookingSubjectKind.PlatformActor && e.SubjectId == actorId.Value)
            .OrderBy(e => e.JoinedAtUtc)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WaitlistEntry>> GetBySlotIdsAsync(
        IReadOnlyCollection<SlotId> slotIds, CancellationToken cancellationToken)
    {
        if (slotIds.Count == 0)
            return [];

        var ids = slotIds.Distinct().ToList();
        return await _db.WaitlistEntries
            .Where(e => ids.Contains(e.SlotId))
            .OrderBy(e => e.Position)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // #2602 — every lapsed offer, across all tenants: the caller is a background job, which belongs to no
    // studio. Ordered so a slot's lapsed offers are handled together and the result is deterministic.
    public async Task<IReadOnlyList<WaitlistEntry>> GetExpiredPromotionsAsync(DateTimeOffset now, CancellationToken cancellationToken)
        => await _db.WaitlistEntries
            .Where(x => x.Status == WaitlistStatus.Promoted
                     && x.PromotionExpiresAtUtc != null
                     && x.PromotionExpiresAtUtc <= now)
            .OrderBy(x => x.PromotionExpiresAtUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<WaitlistEntry>> GetQueuedBySlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => await _db.WaitlistEntries
                    .Where(e => e.TenantId == tenantId && e.SlotId == slotId && e.Status == WaitlistStatus.Queued)
                    .OrderBy(e => e.Position)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public Task<int> CountQueuedForSlotAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
        => _db.WaitlistEntries
              .CountAsync(e => e.TenantId == tenantId && e.SlotId == slotId && e.Status == WaitlistStatus.Queued, cancellationToken);

    public async Task<int> GetNextPositionAsync(TenantId tenantId, SlotId slotId, CancellationToken cancellationToken)
    {
        var max = await _db.WaitlistEntries
            .Where(e => e.TenantId == tenantId && e.SlotId == slotId)
            .MaxAsync(e => (int?)e.Position, cancellationToken)
            .ConfigureAwait(false);
        return (max ?? 0) + 1;
    }

    public async Task AddAsync(WaitlistEntry entry, CancellationToken cancellationToken)
        => await _db.WaitlistEntries.AddAsync(entry, cancellationToken).ConfigureAwait(false);

    // #8654 — the unique indexes are the SECOND half of "one queued entry per client and slot" and of
    // "a position is held once"; the join handler's checks are the first, and the loser of a race reaches the
    // database. Both indexes answer with the error the sequential path already raises. Matched on the index
    // NAME, not the bare SQLSTATE (see UniqueViolation): another unique index on this table is not a duplicate join.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            (pg.ConstraintName == QueuedClientSlotIndex || pg.ConstraintName == SlotPositionIndex))
        {
            throw new InvalidOperationException("booking.duplicate_waitlist_entry", ex);
        }
    }

    private const string QueuedClientSlotIndex = "ux_waitlist_entries_queued_client_slot";
    private const string SlotPositionIndex = "ux_waitlist_entries_slot_position";

    // Postgres: unique_violation. The seat was answered by a racing drain between our pre-check and our
    // write — exactly what the index is for (#2575).
    private const string UniqueViolation = "23505";

    public async Task<bool> TrySavePromotionAsync(WaitlistEntry entry, CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException { SqlState: UniqueViolation } pg &&
            pg.ConstraintName == PromotedForBookingIndex)
        {
            // Put the entry back the way the database has it. EF leaves a rejected entity tracked as
            // Modified, and this context is shared by every remaining message in the drain's batch — so
            // without this the next, unrelated cancellation's SaveChanges would re-send this same failed
            // UPDATE and die on it too, cascading until the batch is abandoned and its seats go unoffered.
            await _db.Entry(entry).ReloadAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }
    }

    private const string PromotedForBookingIndex = "ix_waitlist_entries_promoted_for_booking";
}
