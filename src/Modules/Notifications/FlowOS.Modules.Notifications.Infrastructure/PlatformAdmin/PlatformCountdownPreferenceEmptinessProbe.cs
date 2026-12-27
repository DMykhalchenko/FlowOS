// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#6078, #7371. Keyed by <c>ActorId</c> — a row means the person picked a countdown threshold.</summary>
public sealed class PlatformCountdownPreferenceEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PlatformCountdownPreferenceEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PlatformCountdownPreference";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.CountdownPreferences
            .AnyAsync(p => p.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
