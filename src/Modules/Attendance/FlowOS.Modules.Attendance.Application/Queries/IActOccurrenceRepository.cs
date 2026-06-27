using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

public interface IActOccurrenceRepository
{
    Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken);

    // Cross-tenant counts partitioned strictly by subject (#1753) — no TenantId filter.
    Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken);
    Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken);

    Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
