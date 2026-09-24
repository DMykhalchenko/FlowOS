// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class PlatformNotificationPreferenceRepository : IPlatformNotificationPreferenceRepository
{
    private readonly NotificationsDbContext _db;

    public PlatformNotificationPreferenceRepository(NotificationsDbContext db) => _db = db;

    // No tenant filter, and that is not an omission (#2678): this preference belongs to the person, so
    // scoping the read by a studio is precisely the bug. Every other read in this module is tenant-scoped
    // and should be — see NotificationPreferenceRepository, which stays that way.
    public Task<PlatformNotificationPreference?> FindAsync(
        PlatformActorId actorId, string notificationType,
        NotificationChannel channel, CancellationToken cancellationToken)
        => _db.PlatformNotificationPreferences.FirstOrDefaultAsync(
            p => p.ActorId == actorId
                 && p.NotificationType == notificationType
                 && p.Channel == channel,
            cancellationToken);

    public async Task<IReadOnlyList<PlatformNotificationPreference>> GetByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.PlatformNotificationPreferences
              .Where(p => p.ActorId == actorId)
              .ToListAsync(cancellationToken)
              .ConfigureAwait(false);

    public Task AddAsync(PlatformNotificationPreference preference, CancellationToken cancellationToken)
    {
        _db.PlatformNotificationPreferences.Add(preference);
        return Task.CompletedTask;
    }

    public Task RemoveRangeAsync(IReadOnlyList<PlatformNotificationPreference> preferences, CancellationToken cancellationToken)
    {
        _db.PlatformNotificationPreferences.RemoveRange(preferences);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);
}
