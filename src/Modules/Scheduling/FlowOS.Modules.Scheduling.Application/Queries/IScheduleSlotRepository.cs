using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public interface IScheduleSlotRepository
{
    Task<ScheduleSlot?> FindAsync(ScheduleSlotId id, TenantId tenantId, CancellationToken cancellationToken);
    // Cross-tenant by-id lookup (event detail opened from a platform-scoped feed).
    Task<ScheduleSlot?> FindByIdAsync(ScheduleSlotId id, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetByTenantAsync(TenantId tenantId, int skip, int take, CancellationToken cancellationToken);
    Task<int> CountByTenantAsync(TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(IReadOnlyList<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Used by the student feed: open slots taught by the given instructor roster entries.
    Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByInstructorIdsAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Teacher «Актуальне» commitments (#2100): ALL non-cancelled slots led by the given instructor roster
    // entries in the range — past attended + future scheduled, not just the forward booking-open ones.
    Task<IReadOnlyList<ScheduleSlot>> GetByInstructorIdsAndDateRangeAsync(IReadOnlyList<StudioInstructorId> instructorIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // Cross-tenant platform discovery: all BookingOpen slots in the window regardless of tenant.
    Task<IReadOnlyList<ScheduleSlot>> GetAllBookingOpenByDateRangeAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    // All non-cancelled slots for the tenant in the given range (host day-view calendar).
    Task<IReadOnlyList<ScheduleSlot>> GetActiveByTenantAndDateRangeAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
    Task AddAsync(ScheduleSlot slot, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
