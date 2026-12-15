// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class PushSubscriptionRepository : IPushSubscriptionRepository
{
    private readonly NotificationsDbContext _db;

    public PushSubscriptionRepository(NotificationsDbContext db) => _db = db;

    // No tenant filter, by design (#7454): a push subscription belongs to the person, like PlatformNotificationPreference.
    public Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken cancellationToken)
        => _db.PushSubscriptions.FirstOrDefaultAsync(s => s.Endpoint == endpoint, cancellationToken);

    public async Task<IReadOnlyList<PushSubscription>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PushSubscriptions.Where(s => s.ActorId == actorId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(PushSubscription subscription, CancellationToken cancellationToken)
    {
        _db.PushSubscriptions.Add(subscription);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(PushSubscription subscription, CancellationToken cancellationToken)
    {
        _db.PushSubscriptions.Remove(subscription);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveRegistrationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            _db.ChangeTracker.Clear();
            return false;
        }
    }
}
