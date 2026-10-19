// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#7454. A person's Web-Push subscriptions (one row per device) — any row means the person has registered a device for push.</summary>
public sealed class PushSubscriptionEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PushSubscriptionEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PushSubscription";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PushSubscriptions.AnyAsync(s => s.ActorId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
