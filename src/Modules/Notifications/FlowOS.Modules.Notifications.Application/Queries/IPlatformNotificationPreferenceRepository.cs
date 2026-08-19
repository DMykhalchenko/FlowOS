// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Keyed by the PERSON, with no tenant anywhere in the signature (#2678). That absence is the whole point:
// a preference about a notification addressed `actor:<guid>` cannot be found under a tenant, because the
// studio that sends it is one the person has not met.
public interface IPlatformNotificationPreferenceRepository
{
    Task<PlatformNotificationPreference?> FindAsync(
        PlatformActorId actorId, string notificationType, NotificationChannel channel, CancellationToken cancellationToken);

    Task<IReadOnlyList<PlatformNotificationPreference>> GetByActorAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(PlatformNotificationPreference preference, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
