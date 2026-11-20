// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#7477. Keyed by <c>ActorId</c> — any row means the person closed a banner.</summary>
public sealed class PlatformHiddenBannerEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PlatformHiddenBannerEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PlatformHiddenBanner";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.HiddenBanners
            .AnyAsync(b => b.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
