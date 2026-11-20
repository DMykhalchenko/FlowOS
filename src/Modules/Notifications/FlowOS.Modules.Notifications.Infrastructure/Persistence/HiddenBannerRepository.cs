// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class HiddenBannerRepository : IHiddenBannerRepository
{
    private readonly NotificationsDbContext _db;

    public HiddenBannerRepository(NotificationsDbContext db) => _db = db;

    public async Task<IReadOnlyList<PlatformHiddenBanner>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        => await _db.HiddenBanners.Where(b => b.ActorId == actorId).ToListAsync(cancellationToken).ConfigureAwait(false);

    public Task<bool> ExistsAsync(PlatformActorId actorId, HiddenBannerKind kind, Guid slotId, long episodeTicks, CancellationToken cancellationToken)
        => _db.HiddenBanners.AnyAsync(
            b => b.ActorId == actorId && b.Kind == kind && b.SlotId == slotId && b.EpisodeTicks == episodeTicks, cancellationToken);

    public Task AddAsync(PlatformHiddenBanner banner, CancellationToken cancellationToken)
    {
        _db.HiddenBanners.Add(banner);
        return Task.CompletedTask;
    }

    public Task RemoveRangeAsync(IReadOnlyCollection<PlatformHiddenBanner> banners, CancellationToken cancellationToken)
    {
        _db.HiddenBanners.RemoveRange(banners);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
