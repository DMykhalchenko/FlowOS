// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6078. Either side is this person's own data — the teacher (<c>TeacherId</c>) or the client (<c>ClientActorId</c>) named on the act.</summary>
public sealed class TeacherClientActEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public TeacherClientActEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.TeacherClientAct";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TeacherClientActs
            .AnyAsync(a => a.TeacherId == actorId || a.ClientActorId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
