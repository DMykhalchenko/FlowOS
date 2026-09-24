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

    // #6095, DEC-137 §4/§6 — the account-merge step drops every one of the retired actor's rows here;
    // GetByActorAsync above already reads them all with no tenant to scope by.
    Task RemoveRangeAsync(IReadOnlyList<PlatformNotificationPreference> preferences, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
