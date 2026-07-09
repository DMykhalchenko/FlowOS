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

    // Per-discipline practice volume (#2093) — same cross-tenant/subject scoping, grouped by the
    // occurrence's denormalized Discipline slug; occurrences with no discipline are excluded.
    Task<IReadOnlyDictionary<string, int>> GetConductedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<string, int>> GetAttendedDisciplineDistributionAsync(TrustSubjectRef subject, CancellationToken cancellationToken);

    // DEC-059 — occurrences still Open at/before the cutoff (OpenedAt &lt;= cutoff), for
    // OccurrenceTimeoutService to seal via TimeoutSealActOccurrenceCommand. System-wide (all tenants) —
    // the timeout sweep is not tenant-scoped.
    Task<IReadOnlyList<OpenOccurrenceRef>> FindOpenPastGraceAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    // Cross-tenant lists (newest first, capped by limit) partitioned strictly by subject (#1753) —
    // the ref carries only slot/tenant/sealed-at; Scheduling supplies the display detail per slot.
    Task<IReadOnlyList<SealedOccurrenceRef>> ListAttendedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<SealedOccurrenceRef>> ListConductedBySubjectAsync(TrustSubjectRef subject, int limit, CancellationToken cancellationToken);

    Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
