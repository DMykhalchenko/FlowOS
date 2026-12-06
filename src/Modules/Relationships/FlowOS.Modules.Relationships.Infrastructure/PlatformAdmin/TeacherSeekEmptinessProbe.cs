// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#12156. A space's request for a teacher carries the host who published it (<c>PublishedBy</c>), and a response carries the teacher who answered (<c>TeacherId</c>) — either is this person's own data.</summary>
public sealed class TeacherSeekEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public TeacherSeekEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.TeacherSeek";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TeacherSeekRequests.AnyAsync(r => r.PublishedBy == actorId, cancellationToken).ConfigureAwait(false)
            || await _db.TeacherSeekResponses.AnyAsync(r => r.TeacherId == actorId, cancellationToken).ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
