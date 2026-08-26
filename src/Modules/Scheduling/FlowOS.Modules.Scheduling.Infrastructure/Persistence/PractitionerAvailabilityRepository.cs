// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Scheduling.Infrastructure.Persistence;

internal sealed class PractitionerAvailabilityRepository : IPractitionerAvailabilityRepository
{
    private readonly SchedulingDbContext _db;

    public PractitionerAvailabilityRepository(SchedulingDbContext db) => _db = db;

    public Task<PractitionerAvailability?> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.PractitionerAvailabilities.SingleOrDefaultAsync(a => a.ActorId == actorId, cancellationToken);

    public void Add(PractitionerAvailability availability) => _db.PractitionerAvailabilities.Add(availability);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
