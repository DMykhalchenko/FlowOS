// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Queries;

// #7477 — per-actor store of the banners a person closed, tenant-agnostic.
public interface IHiddenBannerRepository
{
    Task<IReadOnlyList<PlatformHiddenBanner>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<bool> ExistsAsync(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, long episodeTicks, CancellationToken cancellationToken);
    Task AddAsync(PlatformHiddenBanner banner, CancellationToken cancellationToken);
    Task RemoveRangeAsync(IReadOnlyCollection<PlatformHiddenBanner> banners, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
