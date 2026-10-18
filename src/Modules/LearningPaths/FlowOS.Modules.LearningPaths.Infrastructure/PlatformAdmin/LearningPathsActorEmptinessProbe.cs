// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.LearningPaths.Infrastructure.PlatformAdmin;

/// <summary>#6305, DEC-146 (item 5 is DEC-154's). A plan the actor authored as a teacher, or an enrolment naming them as the
/// subject or in its plan-owner snapshot. Kind-qualified on both reads: a CRM client id sharing the actor's Guid is not this person's
/// row (a studio plan's client enrolment is CRM's to count, through the linked client).</summary>
public sealed class LearningPathsActorEmptinessProbe : IEmptinessProbe
{
    private readonly LearningPathsDbContext _db;

    public LearningPathsActorEmptinessProbe(LearningPathsDbContext db) => _db = db;

    public string SourceName => "LearningPaths.LearningPath";

    public async Task<ProbeAnswer> ProbeAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var ownsPlan = await _db.LearningPaths
            .AnyAsync(p => p.OwnerKind == PlanOwnerKind.Practitioner && p.OwnerId == actorId.Value, cancellationToken)
            .ConfigureAwait(false);
        if (ownsPlan)
            return ProbeAnswer.NonZero;

        var enrolled = await _db.Enrollments
            .AnyAsync(e => (e.SubjectKind == EnrollmentSubjectKind.PlatformActor && e.SubjectId == actorId.Value)
                        || (e.PlanOwnerKind == PlanOwnerKind.Practitioner && e.PlanOwnerId == actorId.Value), cancellationToken)
            .ConfigureAwait(false);
        return enrolled ? ProbeAnswer.NonZero : ProbeAnswer.Zero;
    }
}
