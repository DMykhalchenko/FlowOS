// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class DevicePushTokenRepository(NotificationsDbContext db) : IDevicePushTokenRepository
{
    // No tenant filter, by design: a device token belongs to the person, like PushSubscription.
    public Task<DevicePushToken?> FindBySessionAsync(Guid deviceSessionId, CancellationToken cancellationToken)
        => db.DevicePushTokens.FirstOrDefaultAsync(t => t.DeviceSessionId == deviceSessionId, cancellationToken);

    public async Task<IReadOnlyList<DevicePushToken>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await db.DevicePushTokens.Where(t => t.ActorId == actorId).OrderBy(t => t.CreatedAtUtc).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task AddAsync(DevicePushToken token, CancellationToken cancellationToken)
    {
        db.DevicePushTokens.Add(token);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(DevicePushToken token, CancellationToken cancellationToken)
    {
        db.DevicePushTokens.Remove(token);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task<bool> TrySaveRegistrationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
