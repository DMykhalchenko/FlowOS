// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#6078. Actor-scoped preference rows for a notification addressed to the person themself (#2678) — any row means the person set or was defaulted into a preference here.</summary>
public sealed class PlatformNotificationPreferenceEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PlatformNotificationPreferenceEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PlatformNotificationPreference";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.PlatformNotificationPreferences
            .AnyAsync(p => p.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
