// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Relationships.Infrastructure.PlatformAdmin;

/// <summary>#6652. An invitation is the issuing teacher's own data; an accepted one also records who accepted it.</summary>
public sealed class TeacherStudentInvitationEmptinessProbe : IEmptinessProbe
{
    private readonly RelationshipsDbContext _db;

    public TeacherStudentInvitationEmptinessProbe(RelationshipsDbContext db) => _db = db;

    public string SourceName => "Relationships.TeacherStudentInvitation";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var any = await _db.TeacherStudentInvitations
            .AnyAsync(i => i.TeacherId == actorId || i.AcceptedBy == actorId, cancellationToken)
            .ConfigureAwait(false);
        return any ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
