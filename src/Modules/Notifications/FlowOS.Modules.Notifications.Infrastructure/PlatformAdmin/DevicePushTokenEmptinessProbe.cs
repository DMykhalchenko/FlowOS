// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>net11 3.7 (#11872). A person's native-shell push tokens (one row per device session) — any row means a device of the person is registered for push.</summary>
public sealed class DevicePushTokenEmptinessProbe(NotificationsDbContext db) : IEmptinessProbe
{
    public string SourceName => "Notifications.DevicePushToken";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await db.DevicePushTokens.AnyAsync(t => t.ActorId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
