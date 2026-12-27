// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Per-actor countdown threshold store (#7371) — one row per person, tenant-agnostic.
public interface ICountdownPreferenceRepository
{
    Task<PlatformCountdownPreference?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PlatformCountdownPreference preference, CancellationToken cancellationToken);
    Task RemoveAsync(PlatformCountdownPreference preference, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
