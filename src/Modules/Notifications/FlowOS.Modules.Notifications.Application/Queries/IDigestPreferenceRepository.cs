// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Per-actor digest-cadence store (#2862) — one row per person, tenant-agnostic, mirroring
// IQuietHoursRepository.
public interface IDigestPreferenceRepository
{
    Task<PlatformDigestPreference?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PlatformDigestPreference preference, CancellationToken cancellationToken);

    // #6095, DEC-137 §4/§6 — the account-merge step drops the retired actor's cadence outright.
    Task RemoveAsync(PlatformDigestPreference preference, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
