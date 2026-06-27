using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Attendance.Infrastructure.Persistence;

public sealed class ActOccurrenceRepository : IActOccurrenceRepository
{
    private readonly AttendanceDbContext _db;

    public ActOccurrenceRepository(AttendanceDbContext db) => _db = db;

    public Task<ActOccurrence?> FindAsync(ActOccurrenceId id, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .Include(o => o.Parts)
            .FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .Include(o => o.Parts)
            .FirstOrDefaultAsync(o => o.SlotId == slotId && o.TenantId == tenantId, cancellationToken);

    // Self-scoped: only acts where the caller was present reach the result, so the inbox load grows
    // with the caller's own attendance, not total studio throughput. Owned _issuedSignals load
    // automatically; only _parts needs an explicit Include. The window and per-edge eligibility are
    // decided by the aggregate (PendingReflectionEdgesFor).
    public async Task<IReadOnlyList<ActOccurrence>> FindSealedWithinReflectionWindowAsync(TenantId tenantId, TrustSubjectRef self, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var windowOpensAfter = now - ActOccurrence.ReflectionWindow;
        return await _db.ActOccurrences
            .Include(o => o.Parts)
            .Where(o => o.TenantId == tenantId
                && o.Status == OccurrenceStatus.Sealed
                && o.SealedAt >= windowOpensAfter
                && o.Parts.Any(p => p.Fulfilment == PartFulfilment.Present && p.Subject == self))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    // Cross-tenant by design (#1753): the tally belongs to the subject, not the studio — no TenantId
    // filter. Each occurrence is counted at most once (Parts.Any), and only sealed acts with a present
    // Teacher/Host part for this subject qualify.
    public Task<int> CountConductedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .CountAsync(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && (p.Role == ActRole.Teacher || p.Role == ActRole.Host)),
                cancellationToken);

    public Task<int> CountAttendedBySubjectAsync(TrustSubjectRef subject, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .CountAsync(o => o.Status == OccurrenceStatus.Sealed
                && o.Parts.Any(p => p.Subject == subject
                    && p.Fulfilment == PartFulfilment.Present
                    && p.Role == ActRole.Student),
                cancellationToken);

    public async Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken)
        => await _db.ActOccurrences.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
