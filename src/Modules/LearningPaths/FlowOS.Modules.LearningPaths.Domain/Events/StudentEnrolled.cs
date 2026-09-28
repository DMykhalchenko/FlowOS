// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record StudentEnrolled(
    TenantId? TenantId,
    PlanOwner PlanOwner,
    EnrollmentId EnrollmentId,
    LearningPathId LearningPathId,
    EnrollmentSubject Subject,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // #6306 — mirrors LearningPathCreated's own rule, from the SUBJECT's side rather than the owner's: a
    // Client subject is CRM's export responsibility (a studio's own client record), a PlatformActor
    // subject (a teacher-plan enrolment) has no CRM record anywhere and would otherwise be invisible to
    // that person's own export.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != EnrollmentSubjectKind.PlatformActor)
            return;

        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "learning_paths.enrollment")
              .Field("enrollment_id", EnrollmentId.Value.ToString())
              .Field("learning_path_id", LearningPathId.Value.ToString())
              .Field("enrolled_at", OccurredAt);
    }
}
