// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.Persistence;

internal sealed class PractitionerCalendarBusyBlockRepository : IPractitionerCalendarBusyBlockRepository
{
    private readonly PractitionerDbContext _db;

    public PractitionerCalendarBusyBlockRepository(PractitionerDbContext db) => _db = db;

    public async Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
        => await _db.PractitionerCalendarBusyBlocks
            .Where(b => b.ActorId == actorId && b.StartUtc < to && from < b.EndUtc)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task ReplaceWindowAsync(
        PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd,
        IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken cancellationToken)
    {
        await _db.PractitionerCalendarBusyBlocks
            .Where(b => b.PractitionerIntegrationId == practitionerIntegrationId && b.StartUtc >= windowStart && b.EndUtc <= windowEnd)
            .ExecuteDeleteAsync(cancellationToken)
            .ConfigureAwait(false);

        _db.PractitionerCalendarBusyBlocks.AddRange(fresh);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
