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
        var rawIds = instructorIds.Select(i => i.Value).ToList();
        return await _db.ScheduleSlots
            .Where(s =>
                s.InstructorId != null &&
                rawIds.Contains(s.InstructorId!.Value.Value) &&
                s.Status == ScheduleSlotStatus.BookingOpen &&
                s.TimeRange.StartUtc >= from &&
                s.TimeRange.StartUtc < to)
            .OrderBy(s => s.TimeRange.StartUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken)
    {
        _db.ScheduleSlots.Add(slot);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
