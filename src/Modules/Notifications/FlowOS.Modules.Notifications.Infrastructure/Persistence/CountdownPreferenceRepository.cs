// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class CountdownPreferenceRepository : ICountdownPreferenceRepository
{
    private readonly NotificationsDbContext _db;

    public CountdownPreferenceRepository(NotificationsDbContext db) => _db = db;

    public Task<PlatformCountdownPreference?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.CountdownPreferences.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task AddAsync(PlatformCountdownPreference preference, CancellationToken cancellationToken)
    {
        _db.CountdownPreferences.Add(preference);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(PlatformCountdownPreference preference, CancellationToken cancellationToken)
    {
        _db.CountdownPreferences.Remove(preference);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
