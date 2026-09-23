// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly (one cadence per person) — any row means the person set a digest cadence.</summary>
public sealed class PlatformDigestPreferenceEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PlatformDigestPreferenceEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PlatformDigestPreference";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.DigestPreferences
            .AnyAsync(p => p.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
