// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;

/// <summary>DEC-406 (#10259). Keyed by <c>PractitionerActorId</c> — any row is a wish for a Google Meet link that has not been fulfilled (a fulfilled one is deleted).</summary>
public sealed class MeetLinkRequestEmptinessProbe : IEmptinessProbe
{
    private readonly PractitionerDbContext _db;

    public MeetLinkRequestEmptinessProbe(PractitionerDbContext db) => _db = db;

    public string SourceName => "Practitioner.MeetLinkRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.MeetLinkRequests
            .AnyAsync(r => r.PractitionerActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
