// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6232. Either side of the request is this person's own data — the student who sent it (<c>StudentId</c>) or the practitioner it is addressed to (<c>PractitionerId</c>).</summary>
public sealed class SessionInterestRequestEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public SessionInterestRequestEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.SessionInterestRequest";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.SessionInterestRequests
            .AnyAsync(r => r.StudentId == actorId || r.PractitionerId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
