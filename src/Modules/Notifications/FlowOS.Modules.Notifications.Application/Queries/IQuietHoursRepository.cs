// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Per-actor quiet-hours store (#2861) — one row per person, tenant-agnostic, mirroring
// IPlatformNotificationPreferenceRepository.
public interface IQuietHoursRepository
{
    Task<PlatformQuietHours?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(PlatformQuietHours quietHours, CancellationToken cancellationToken);

    // #6095, DEC-137 §4/§6 — the account-merge step drops the retired actor's window outright.
    Task RemoveAsync(PlatformQuietHours quietHours, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
