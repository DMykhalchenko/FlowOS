// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Mastery;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class EfDisciplineMasteryRepository : IDisciplineMasteryRepository
{
    private readonly PractitionerDbContext _db;

    public EfDisciplineMasteryRepository(PractitionerDbContext db) => _db = db;

    public Task<DisciplineMastery?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.DisciplineMasteries
            .Include("_units")
            .FirstOrDefaultAsync(m => m.ActorId == actorId, cancellationToken);

    // The read path (avatar aura for a feed page) needs many actors at once; loading them one by one is
    // the N+1 this replaces. The aggregate holds only its units, so this loads a handful of rows per
    // actor — the unbounded credit history lives in its own entity and is never touched by a read.
    public async Task<IReadOnlyList<DisciplineMastery>> FindByActorsAsync(
        IReadOnlyList<PlatformActorId> actorIds,
        CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0)
            return [];

        return await _db.DisciplineMasteries
            .AsNoTracking()
            .Include("_units")
            .Where(m => actorIds.Contains(m.ActorId))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
    }

    public Task AddAsync(DisciplineMastery mastery, CancellationToken cancellationToken)
    {
        _db.DisciplineMasteries.Add(mastery);
        return Task.CompletedTask;
    }

    public Task<bool> HasCreditedOccurrenceAsync(
        PlatformActorId actorId,
        MasteryOccurrenceRef occurrenceRef,
        string disciplineName,
        CancellationToken cancellationToken)
    {
        var key = MasteryOccurrenceCredit.KeyOf(disciplineName);
        return _db.MasteryOccurrenceCredits
            .AsNoTracking()
            .AnyAsync(c => c.ActorId == actorId && c.OccurrenceRef == occurrenceRef && c.DisciplineKey == key, cancellationToken);
    }

    public Task AddOccurrenceCreditAsync(MasteryOccurrenceCredit credit, CancellationToken cancellationToken)
    {
        _db.MasteryOccurrenceCredits.Add(credit);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
