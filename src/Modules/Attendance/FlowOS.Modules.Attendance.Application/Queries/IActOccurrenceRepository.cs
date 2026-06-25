using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

public interface IActOccurrenceRepository
{
    Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId tenantId, CancellationToken cancellationToken);
    Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken cancellationToken);
    Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken);
    Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
