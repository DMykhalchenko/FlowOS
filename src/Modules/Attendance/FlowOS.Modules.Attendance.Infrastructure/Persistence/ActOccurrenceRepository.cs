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
            .Include("_parts")
            .FirstOrDefaultAsync(o => o.Id == id && o.TenantId == tenantId, cancellationToken);

    public Task<ActOccurrence?> FindBySlotAsync(SlotId slotId, TenantId tenantId, CancellationToken cancellationToken)
        => _db.ActOccurrences
            .Include("_parts")
            .FirstOrDefaultAsync(o => o.SlotId == slotId && o.TenantId == tenantId, cancellationToken);

    public async Task AddAsync(ActOccurrence occurrence, CancellationToken cancellationToken)
        => await _db.ActOccurrences.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
