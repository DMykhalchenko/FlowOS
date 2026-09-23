// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6078. Either side of the edge is this person's own data — the teacher (<c>TeacherId</c>) or the student (<c>StudentId</c>).</summary>
public sealed class TeacherStudentEdgeEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public TeacherStudentEdgeEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.TeacherStudentEdge";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TeacherStudentEdges
            .AnyAsync(e => e.TeacherId == actorId || e.StudentId == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
