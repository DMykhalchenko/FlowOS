// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;

/// <summary>#6078. Keyed by <c>ActorId</c> directly (one window per person) — any row means the person set a quiet-hours window.</summary>
public sealed class PlatformQuietHoursEmptinessProbe : IEmptinessProbe
{
    private readonly NotificationsDbContext _db;

    public PlatformQuietHoursEmptinessProbe(NotificationsDbContext db) => _db = db;

    public string SourceName => "Notifications.PlatformQuietHours";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.QuietHours
            .AnyAsync(q => q.ActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
