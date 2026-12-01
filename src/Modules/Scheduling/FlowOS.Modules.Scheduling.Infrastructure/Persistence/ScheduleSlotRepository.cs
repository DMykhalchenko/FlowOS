// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class ScheduleSlotRepository : IScheduleSlotRepository, IAlarmedSlotReader, IAlarmWindowSlotReader
{
    private readonly SchedulingDbContext _db;

    private Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction? _ownedTransaction;

    public ScheduleSlotRepository(SchedulingDbContext db) => _db = db;

    public async Task LockHallWindowAsync(TenantId tenantId, HallId hallId, CancellationToken cancellationToken)
        => _ownedTransaction ??= await HallWindowLock.AcquireAsync(_db.Database, tenantId, hallId.Value, cancellationToken).ConfigureAwait(false);

    public async Task ReleaseHallWindowLockAsync(CancellationToken cancellationToken)
    {
        var owned = _ownedTransaction;
        _ownedTransaction = null;
        if (owned is not null)
            await owned.DisposeAsync().ConfigureAwait(false); // an uncommitted transaction rolls back on dispose
    }

    public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots
              .FirstOrDefaultAsync(s => s.Id == id && s.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetInAlarmAsync(CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s => s.Status == ScheduleSlotStatus.Alarm)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken)
        => _db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken)
        => _db.ScheduleSlots.AnyAsync(s => s.TenantId == tenantId && s.InstructorId == instructorId, cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
            .Where(s => s.TenantId == tenantId
                && s.InstructorId == instructorId
                && (s.Status == ScheduleSlotStatus.BookingOpen || s.Status == ScheduleSlotStatus.Paused || s.Status == ScheduleSlotStatus.Alarm)
                && s.TimeRange != null && s.TimeRange.Value.StartUtc > fromUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
    {
        var slots = await _db.ScheduleSlots
            .Where(s => s.TenantId == tenantId
                && s.InstructorId != null
                && (s.Status == ScheduleSlotStatus.BookingOpen || s.Status == ScheduleSlotStatus.Paused || s.Status == ScheduleSlotStatus.Alarm)
                && s.TimeRange != null
                && s.TimeRange.Value.StartUtc > fromUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return slots
            .GroupBy(s => s.InstructorId!.Value)
            .Select(g => new InstructorLedSummary(
                g.Key,
                g.Count(),
                g.Select(s => s.Discipline).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).Distinct().ToList()))
            .ToList();
    }

    public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => _db.ScheduleSlots.CountAsync(
            s => s.TenantId == tenantId
              && s.InstructorId == instructorId
              && (s.Status == ScheduleSlotStatus.BookingOpen || s.Status == ScheduleSlotStatus.Paused || s.Status == ScheduleSlotStatus.Alarm)
              && s.TimeRange != null && s.TimeRange.Value.StartUtc > fromUtc,
            cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
        // #11448 — by start time, the id only breaks a tie: ordered by the id (a GUID) a page was an arbitrary slice of the tenant's slots and
        // paging through it walked them in no order a person could read. A draft with no time sorts last.
        => await _db.ScheduleSlots.Where(s => s.TenantId == tenantId)
            .OrderBy(s => s.TimeRange!.Value.StartUtc).ThenBy(s => s.Id)
            .Skip(skip).Take(take).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(
        TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken)
    {
        // An empty set is a legitimate caller state (an empty feed window), and `WHERE Id IN ()` is not.
        if (ids.Count == 0) return [];

        return await _db.ScheduleSlots
            .Where(s => s.TenantId == tenantId && ids.Contains(s.Id))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
            .Where(s => s.TenantId == tenantId
                && s.TimeRange!.Value.StartUtc >= from
                && s.TimeRange!.Value.StartUtc <= to)
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots.CountAsync(s => s.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.TenantId == tenantId &&
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange!.Value.StartUtc >= from &&
                        s.TimeRange!.Value.StartUtc < to)
                    .OrderBy(s => s.TimeRange!.Value.StartUtc)
                    .ThenBy(s => s.Id)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    // #4952 — `tenantIds.Contains(s.TenantId.Value)` throws at query-translation time
    // (System.ArgumentException in NpgsqlArrayConverter.ArrayConversionExpression: "Expression of
    // type 'TenantId' cannot be used for parameter of type 'Nullable<TenantId>'"), not at runtime —
    // a known Npgsql/EF Core provider limitation building an array converter over a value-converted
    // NULLABLE element type (npgsql/efcore.pg#2189). Two-step instead: translatable predicates go to
    // SQL, the tenant-id-list filter runs in-memory — the same shape `GetBookingOpenByInstructorIdsAsync`
    // already uses for `InstructorId.Value.Value`, for the identical reason (EF/Npgsql can't translate
    // Contains over a nullable-converted id). Perf note: the date-range/status predicates still bound the
    // materialised set, but it is no longer tenant-scoped at the DB level — acceptable for now, revisit if
    // this becomes a hot path across many tenants.
    public async Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(
        IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var tenantIdSet = tenantIds.ToHashSet();
        var candidates = await _db.ScheduleSlots
                    .Where(s =>
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange!.Value.StartUtc >= from &&
                        s.TimeRange!.Value.StartUtc < to)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
        return candidates
            .Where(s => s.TenantId is { } tid && tenantIdSet.Contains(tid))
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(
        IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var tenantIdSet = tenantIds.ToHashSet();
        var candidates = await _db.ScheduleSlots
                    .Where(s =>
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.IncludeInPublicFeed &&
                        s.TimeRange!.Value.StartUtc >= from &&
                        s.TimeRange!.Value.StartUtc <= to)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
        return candidates
            .Where(s => s.TenantId is { } tid && tenantIdSet.Contains(tid))
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(
        IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (candidateTenantIds.Count == 0)
            return new HashSet<TenantId>();

        var candidateSet = candidateTenantIds.ToHashSet();
        var tenantIds = await _db.ScheduleSlots
            .Where(s =>
                s.TenantId != null &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                !s.ByInvitation &&
                s.TimeRange!.Value.StartUtc >= from &&
                s.TimeRange!.Value.StartUtc < to)
            .Select(s => s.TenantId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return tenantIds.Where(candidateSet.Contains).ToHashSet();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(
        IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (instructorIds.Count == 0) return [];
        var rawIds = instructorIds.Select(i => i.Value).ToHashSet();
        // Two-step: translatable predicates go to SQL; Contains on nullable-struct.Value.Value is in-memory.
        var candidates = await _db.ScheduleSlots
            .Where(s =>
                s.InstructorId != null &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.TimeRange!.Value.StartUtc >= from &&
                s.TimeRange!.Value.StartUtc < to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates
            .Where(s => rawIds.Contains(s.InstructorId!.Value.Value))
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(
        IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (instructorIds.Count == 0) return [];
        var rawIds = instructorIds.Select(i => i.Value).ToHashSet();
        // Two-step (as in GetBookingOpenByInstructorIds): translatable predicates → SQL, the nullable-
        // struct Contains → in-memory (EF can't translate Contains on InstructorId.Value.Value). Non-
        // cancelled (not booking-open only) so past led classes count. Cross-tenant by design — a teacher
        // may lead at several studios. Perf note (#2100 follow-up): the ±window bounds the materialised
        // set but it spans all tenants; push the instructor filter into SQL once the value-object key is
        // EF-translatable — applies to the sibling GetBookingOpenByInstructorIds too.
        var candidates = await _db.ScheduleSlots
            .Where(s =>
                s.InstructorId != null &&
                s.Status != ScheduleSlotStatus.Cancelled &&
                s.TimeRange!.Value.StartUtc >= from &&
                s.TimeRange!.Value.StartUtc < to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates
            .Where(s => rawIds.Contains(s.InstructorId!.Value.Value))
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(
        PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var inWindow = _db.ScheduleSlots.Where(s => s.TimeRange!.Value.StartUtc >= from && s.TimeRange!.Value.StartUtc <= to);

        var slots = await inWindow
            .Where(s => s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == actorId.Value)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // One query per roster entry (a teacher has a handful), each an equality that translates to SQL.
        // The obvious single query does not: EF 10 translates neither Contains over a list of the nullable
        // InstructorId value object (it fails building a JSON reader for nullable structs) nor over its
        // .Value — measured, #6294. Filtering in memory instead, as GetByInstructorIdsAndDateRangeAsync
        // does, would materialise every instructor-led slot of every studio across the feed's months-wide
        // window.
        foreach (var instructorId in instructorIds.Distinct())
        {
            slots.AddRange(await inWindow
                .Where(s => s.InstructorId == instructorId)
                .ToListAsync(cancellationToken)
                .ConfigureAwait(false));
        }

        return slots
            .DistinctBy(s => s.Id)
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange!.Value.StartUtc >= from &&
                        s.TimeRange!.Value.StartUtc < to)
                    .OrderBy(s => s.TimeRange!.Value.StartUtc)
                    .ThenBy(s => s.Id)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public async Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.TenantId == tenantId &&
                        s.Status != ScheduleSlotStatus.Cancelled &&
                        s.TimeRange!.Value.StartUtc >= from &&
                        s.TimeRange!.Value.StartUtc < to)
                    .OrderBy(s => s.TimeRange!.Value.StartUtc)
                    .ThenBy(s => s.Id)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    // The space filter is applied after the read, like GetBookingOpenByTenantIdsAndDateRangeAsync beside it: EF cannot translate Contains of a converted nullable TenantId (measured against a
    // real database), and the window is an hour long, so the candidates are the few classes of the whole platform that run or start within it.
    public async Task<IReadOnlyList<ScheduleSlot>> GetHoldableInWindowAsync(
        IReadOnlyCollection<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        if (tenantIds.Count == 0)
            return [];

        var spaces = tenantIds.ToHashSet();
        var candidates = await _db.ScheduleSlots
            .Where(s =>
                s.TenantId != null &&
                (s.Status == ScheduleSlotStatus.BookingOpen || s.Status == ScheduleSlotStatus.Paused) &&
                s.Format != FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online &&
                s.TimeRange!.Value.StartUtc < to &&
                s.TimeRange!.Value.EndUtc > from)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return candidates
            .Where(s => s.TenantId is { } tenant && spaces.Contains(tenant))
            .OrderBy(s => s.TimeRange!.Value.StartUtc)
            .ThenBy(s => s.Id.Value)
            .ToList();
    }

    // #3352 — classic interval overlap (existing.Start < newEnd && existing.End > newStart), scoped to the
    // same hall OR (when named) the same instructor. excludeSlotId lets an edit skip its own row.
    public async Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(
        TenantId tenantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        HallId? hallId,
        StudioInstructorId? instructorId,
        ScheduleSlotId? excludeSlotId,
        CancellationToken cancellationToken)
    {
        // The person's id as the plain Guid the window rows hold, read once so the query below compares a column with a parameter.
        var leaderId = instructorId?.Value;

        // #4952 — hallId can be null for a tenant-owned, venue-less (off-site) slot. That is NOT the
        // same gap SlotAvailabilityGuard skips for a fully tenant-less slot (this method is only ever
        // called with a real tenantId — the caller already returned early otherwise): two off-site
        // slots for the SAME tenant with neither a hall nor an instructor named have no other resource
        // to conflict on, so the third arm below treats "neither named" itself as the matching signal,
        // rather than letting the hall/instructor OR collapse to false and pass every such pair as
        // non-overlapping.
        return await _db.ScheduleSlots
                    .Where(s =>
                        s.TenantId == tenantId &&
                        s.Status != ScheduleSlotStatus.Cancelled &&
                        s.TimeRange!.Value.StartUtc < endUtc &&
                        s.TimeRange!.Value.EndUtc > startUtc &&
                        ((hallId.HasValue && s.HallId == hallId)
                            // DEC-384 item 3 — a person is committed for the window of THEIR part (one row per led part, one row for a class of one part), not for the
                            // whole class: the answer comes from the leader windows, the same table the exclusion constraint guards.
                            || (instructorId.HasValue && _db.SlotLeaderWindows.Any(w =>
                                w.SlotId == s.Id && w.TenantId == tenantId.Value && w.InstructorId == leaderId && w.StartUtc < endUtc && w.EndUtc > startUtc))
                            || (!hallId.HasValue && !instructorId.HasValue && s.HallId == null && s.InstructorId == null)) &&
                        (excludeSlotId == null || s.Id != excludeSlotId))
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
            .Where(s => s.Status == ScheduleSlotStatus.Draft
                && s.Organizer.Kind == SlotOrganizerKind.HostStudio
                && s.Owner.Kind == SlotOwnerKind.Practitioner
                && s.Owner.Id == ownerActorId.Value)
            .OrderByDescending(s => s.UpdatedAt)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<int> CountOnlineByOwnerAsync(
        SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken, ScheduleSlotId? excludeSlotId = null)
        => _db.ScheduleSlots.CountAsync(s =>
            (s.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online
            || s.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Hybrid)
            && (excludeSlotId == null || s.Id != excludeSlotId)
            && s.Status != ScheduleSlotStatus.Cancelled
            // A teacher's draft of a request to a foreign studio (organiser HostStudio, owner the teacher) is not yet a class of hers: it would run under that studio's limits (D21-O2).
            && s.Organizer.Kind != SlotOrganizerKind.HostStudio
            && s.Owner.Kind == owner.Kind
            && s.Owner.Id == owner.Id
            && s.TimeRange!.Value.StartUtc >= fromUtc
            && s.TimeRange!.Value.StartUtc < toUtc,
            cancellationToken);

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _db.ScheduleSlots.Add(slot);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _db.ScheduleSlots.Remove(slot);
        return Task.CompletedTask;
    }

    // ADR-0029 / #8795 — SlotAvailabilityGuard reads the overlaps and then writes, so two writers can both pass it; the
    // exclusion constraints refuse the second at the database. Translated by constraint NAME (23P01 covers every exclusion on the
    // table) into the SAME domain error the guard raises, so both paths answer identically. The EF/Npgsql types stay here.
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            try
            {
                await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

                // The transaction LockHallWindowAsync opened (if it did) ends here, and the hall lock with it.
                if (_ownedTransaction is not null)
                {
                    await _ownedTransaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                    await _ownedTransaction.DisposeAsync().ConfigureAwait(false);
                    _ownedTransaction = null;
                }
            }
            catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } pg)
            {
                throw pg.ConstraintName switch
                {
                    HallNoOverlapConstraint => new InvalidOperationException(DomainErrorCodes.Schedule.HallUnavailable, ex),
                    InstructorWindowNoOverlapConstraint => new InvalidOperationException(DomainErrorCodes.Schedule.InstructorUnavailable, ex),
                    _ => ex,
                };
            }
        }
        catch
        {
            // A failed save must not leave the lock's transaction open on this scope's context (flowos-ops#2731).
            await ReleaseHallWindowLockAsync(CancellationToken.None).ConfigureAwait(false);
            throw;
        }
    }

    public const string HallNoOverlapConstraint = "ex_schedule_slots_hall_no_overlap";
    // DEC-384 item 3 — replaces ex_schedule_slots_instructor_no_overlap, which held the person for the whole slot; this one holds them for the window of their part.
    public const string InstructorWindowNoOverlapConstraint = "ex_slot_leader_windows_no_overlap";
}
