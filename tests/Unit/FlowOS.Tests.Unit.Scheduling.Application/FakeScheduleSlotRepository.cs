using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

internal sealed class FakeScheduleSlotRepository : IScheduleSlotRepository
{
    private readonly List<ScheduleSlot> _store = [];

    public int Count => _store.Count;

    public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(s => s.Id == id && s.TenantId == tenantId));

    public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken)
        => Task.FromResult(_store.FirstOrDefault(s => s.Id == id));

    public Task<bool> ExistsForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Any(s => s.TenantId == tenantId && s.InstructorId == instructorId));

    public Task<IReadOnlyList<ScheduleSlot>> GetFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(_store.Where(s => s.TenantId == tenantId && s.InstructorId == instructorId
            && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm && s.TimeRange is { } r && r.StartUtc > fromUtc).ToList());

    public Task<IReadOnlyList<InstructorLedSummary>> GetFutureLedSummaryAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<InstructorLedSummary>>(_store
            .Where(s => s.TenantId == tenantId && s.InstructorId is not null && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm && s.TimeRange is { } r && r.StartUtc > fromUtc)
            .GroupBy(s => s.InstructorId!.Value)
            .Select(g => new InstructorLedSummary(g.Key, g.Count(), g.Select(s => s.Discipline).Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d!).Distinct().ToList()))
            .ToList());

    public Task<int> CountFutureForInstructorAsync(TenantId tenantId, StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => Task.FromResult(_store.Count(s => s.TenantId == tenantId && s.InstructorId == instructorId
            && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm && s.TimeRange is { } r && r.StartUtc > fromUtc));

    // Status-agnostic window, matching the real repository (any status — the caller filters). Used by
    // the public class-calendar read (#2846), which returns BookingOpen + Cancelled and drops Draft.
    public Task<IReadOnlyList<ScheduleSlot>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId == tenantId &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc <= to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());


    public Task<IReadOnlyList<ScheduleSlot>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken ct)

        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(_store.Where(s => s.TenantId == tenantId && ids.Contains(s.Id)).ToList());


    public Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(_store.Where(s => s.TenantId == tenantId).Skip(skip).Take(take).ToList());

    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => Task.FromResult(_store.Count(s => s.TenantId == tenantId));

    public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId == tenantId &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(
        IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId.HasValue && tenantIds.Contains(s.TenantId.Value) &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetPublishedForFeedByTenantIdsAsync(
        IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId.HasValue && tenantIds.Contains(s.TenantId.Value) &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.IncludeInPublicFeed &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc <= to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlySet<TenantId>> ListTenantIdsWithBookingOpenSlotAsync(
        IReadOnlyCollection<TenantId> candidateTenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlySet<TenantId>>(
            _store.Where(s =>
                s.TenantId.HasValue && candidateTenantIds.Contains(s.TenantId.Value) &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                !s.ByInvitation &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .Select(s => s.TenantId!.Value)
            .ToHashSet());

    public Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(
        IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.InstructorId.HasValue &&
                instructorIds.Contains(s.InstructorId.Value) &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(
        IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.InstructorId.HasValue &&
                instructorIds.Contains(s.InstructorId.Value) &&
                s.Status != ScheduleSlotStatus.Cancelled &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetOwnedOrLedInWindowAsync(
        PlatformActorId actorId, IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                (s.Owner == SlotOwner.Practitioner(actorId)
                    || (s.InstructorId.HasValue && instructorIds.Contains(s.InstructorId.Value))) &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc <= to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    public Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId == tenantId &&
                s.Status != ScheduleSlotStatus.Cancelled &&
                s.ScheduledRange.StartUtc >= from &&
                s.ScheduledRange.StartUtc < to)
            .OrderBy(s => s.ScheduledRange.StartUtc)
            .ToList());

    // ADR-0029 / #8799 — what the handlers asked to lock, and whether each lock came before the overlap read it protects.
    public List<(TenantId Tenant, HallId Hall)> HallWindowLocks { get; } = [];

    public int OverlapReads { get; private set; }

    public int OverlapReadsBeforeTheFirstLock { get; private set; } = -1;

    public Task LockHallWindowAsync(TenantId tenantId, HallId hallId, CancellationToken cancellationToken)
    {
        if (HallWindowLocks.Count == 0)
            OverlapReadsBeforeTheFirstLock = OverlapReads;

        HallWindowLocks.Add((tenantId, hallId));
        return Task.CompletedTask;
    }

    // flowos-ops#2731 — how many times a unit of work that failed before saving gave its lock's transaction back.
    public int HallWindowLockReleases { get; private set; }

    public Exception? ThrowOnOverlapRead { get; set; }

    public Task ReleaseHallWindowLockAsync(CancellationToken cancellationToken)
    {
        HallWindowLockReleases++;
        return Task.CompletedTask;
    }

    // #3352 — mirrors ScheduleSlotRepository.GetOverlappingAsync exactly (interval overlap + hall/instructor
    // scope + self-exclusion), so handler tests exercise the same semantics the real EF query provides.
    public Task<IReadOnlyList<ScheduleSlot>> GetOverlappingAsync(
        TenantId tenantId,
        DateTimeOffset startUtc,
        DateTimeOffset endUtc,
        HallId? hallId,
        StudioInstructorId? instructorId,
        ScheduleSlotId? excludeSlotId,
        CancellationToken cancellationToken)
    {
        OverlapReads++;
        if (ThrowOnOverlapRead is { } failure)
            throw failure;

        return Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s =>
                s.TenantId == tenantId &&
                s.Status != ScheduleSlotStatus.Cancelled &&
                s.ScheduledRange.StartUtc < endUtc &&
                s.ScheduledRange.EndUtc > startUtc &&
                ((hallId.HasValue && s.HallId == hallId)
                    || (instructorId.HasValue && s.InstructorId == instructorId)
                    || (!hallId.HasValue && !instructorId.HasValue && s.HallId == null && s.InstructorId == null)) &&
                (excludeSlotId == null || s.Id != excludeSlotId))
            .ToList());
    }

    /// #4338 — opt-in storage-failure hook, given the 1-based ordinal of the Add. Returns the exception
    /// to throw, or null to let the Add through. It exists so a test can reach the failure shape a domain
    /// double cannot produce: something that is NOT an InvalidOperationException.
    public Func<int, Exception?>? AddFailure { get; set; }

    private int _adds;

    public Task<IReadOnlyList<ScheduleSlot>> ListHostingRequestDraftsAsync(PlatformActorId ownerActorId, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<ScheduleSlot>>(
            _store.Where(s => s.Status == ScheduleSlotStatus.Draft
                && s.Organizer.Kind == SlotOrganizerKind.HostStudio
                && s.Owner.Kind == SlotOwnerKind.Practitioner
                && s.Owner.Id == ownerActorId.Value)
            .OrderByDescending(s => s.UpdatedAt)
            .ToList());

    public Task<int> CountOnlineByOwnerAsync(
        SlotOwner owner, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken, ScheduleSlotId? excludeSlotId = null)
        => Task.FromResult(_store.Count(s =>
            s.Format == FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online
            && (excludeSlotId is null || s.Id != excludeSlotId)
            && s.Status != ScheduleSlotStatus.Cancelled
            && s.Owner.Kind == owner.Kind
            && s.Owner.Id == owner.Id
            && s.ScheduledRange.StartUtc >= fromUtc
            && s.ScheduledRange.StartUtc < toUtc));

    public Task RemoveAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _store.Remove(slot);
        return Task.CompletedTask;
    }

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        if (AddFailure?.Invoke(++_adds) is { } failure) throw failure;

        _store.Add(slot);
        return Task.CompletedTask;
    }

    public int SaveCount { get; private set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }
}
