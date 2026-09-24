// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class DigestPreferenceRepository : IDigestPreferenceRepository
{
    private readonly NotificationsDbContext _db;

    public DigestPreferenceRepository(NotificationsDbContext db) => _db = db;

    public Task<PlatformDigestPreference?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => _db.DigestPreferences.FirstOrDefaultAsync(p => p.ActorId == actorId, cancellationToken);

    public Task AddAsync(PlatformDigestPreference preference, CancellationToken cancellationToken)
    {
        _db.DigestPreferences.Add(preference);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(PlatformDigestPreference preference, CancellationToken cancellationToken)
    {
        _db.DigestPreferences.Remove(preference);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
