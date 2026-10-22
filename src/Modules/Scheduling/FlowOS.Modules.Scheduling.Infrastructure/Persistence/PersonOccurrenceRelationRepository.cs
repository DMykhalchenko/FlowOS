// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

public sealed class PersonOccurrenceRelationRepository : IPersonOccurrenceRelationRepository
{
    private readonly SchedulingDbContext _db;

    public PersonOccurrenceRelationRepository(SchedulingDbContext db) => _db = db;

    // DbSet.FindAsync, not a query: it consults the change tracker first (see IPersonOccurrenceRelationRepository.FindAsync).
    public async Task<PersonOccurrenceRelation?> FindAsync(PlatformActorId actorId, ScheduleSlotId slotId, CancellationToken cancellationToken)
        => await _db.PersonOccurrenceRelations.FindAsync([actorId, slotId], cancellationToken);

    public async Task<bool> TryAddAsync(PersonOccurrenceRelation relation, CancellationToken cancellationToken)
    {
        _db.PersonOccurrenceRelations.Add(relation);
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            _db.Entry(relation).State = EntityState.Detached;
            return false;
        }
    }

    public async Task<IReadOnlyList<PersonOccurrenceRelation>> ListBySlotAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
        => await _db.PersonOccurrenceRelations.Where(r => r.SlotId == slotId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAndPeriodAsync(
        PlatformActorId actorId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
        => await _db.PersonOccurrenceRelations
            .AsNoTracking()
            .Where(r => r.ActorId == actorId && r.StartUtc >= fromUtc && r.StartUtc < toUtc)
            .OrderBy(r => r.StartUtc)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PersonOccurrenceRelations.Where(r => r.ActorId == actorId).ToListAsync(cancellationToken);

    // Equality on the instructor translates to SQL; a Contains over the nullable value object does not (see ScheduleSlotRepository, #6294).
    public async Task<IReadOnlyList<ScheduleSlotId>> ListComingSlotIdsLedByAsync(StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
            .Where(s => s.InstructorId == instructorId
                && s.Status != ScheduleSlotStatus.Draft
                && s.Status != ScheduleSlotStatus.Cancelled
                && s.TimeRange!.Value.StartUtc >= fromUtc)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

    public void Remove(PersonOccurrenceRelation relation) => _db.PersonOccurrenceRelations.Remove(relation);

    public async Task<DateTimeOffset?> GetSlotStartUtcAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
        => await _db.ScheduleSlots
            .Where(s => s.Id == slotId && s.TimeRange != null)
            .Select(s => (DateTimeOffset?)s.TimeRange!.Value.StartUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
