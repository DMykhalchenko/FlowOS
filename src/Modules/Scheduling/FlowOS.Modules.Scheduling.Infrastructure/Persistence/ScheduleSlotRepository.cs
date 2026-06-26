using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class ScheduleSlotRepository : IScheduleSlotRepository
{
    private readonly SchedulingDbContext _db;

    public ScheduleSlotRepository(SchedulingDbContext db) => _db = db;

    public Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots
              .FirstOrDefaultAsync(s => s.Id == id && s.TenantId == tenantId, cancellationToken);

    public Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken)
        => _db.ScheduleSlots.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken)
        => await _db.ScheduleSlots.Where(s => s.TenantId == tenantId).OrderBy(s => s.Id).Skip(skip).Take(take).ToListAsync(cancellationToken);

    public Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        => _db.ScheduleSlots.CountAsync(s => s.TenantId == tenantId, cancellationToken);

    public async Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.TenantId == tenantId &&
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange.StartUtc >= from &&
                        s.TimeRange.StartUtc < to)
                    .OrderBy(s => s.TimeRange.StartUtc)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public async Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(
        IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        tenantIds.Contains(s.TenantId) &&
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange.StartUtc >= from &&
                        s.TimeRange.StartUtc < to)
                    .OrderBy(s => s.TimeRange.StartUtc)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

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
                s.TimeRange.StartUtc >= from &&
                s.TimeRange.StartUtc < to)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates
            .Where(s => rawIds.Contains(s.InstructorId!.Value.Value))
            .OrderBy(s => s.TimeRange.StartUtc)
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.Status == ScheduleSlotStatus.BookingOpen &&
                        s.TimeRange.StartUtc >= from &&
                        s.TimeRange.StartUtc < to)
                    .OrderBy(s => s.TimeRange.StartUtc)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public async Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
                    .Where(s =>
                        s.TenantId == tenantId &&
                        s.Status != ScheduleSlotStatus.Cancelled &&
                        s.TimeRange.StartUtc >= from &&
                        s.TimeRange.StartUtc < to)
                    .OrderBy(s => s.TimeRange.StartUtc)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false);

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _db.ScheduleSlots.Add(slot);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
