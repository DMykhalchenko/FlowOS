// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

public sealed record StepCompleted(
    TenantId? TenantId,
    PlanOwner PlanOwner,
    EnrollmentId EnrollmentId,
    LearningPathId LearningPathId,
    EnrollmentSubject Subject,
    StepId StepId,
    DateTimeOffset OccurredAt)
    : ICarriesPersonalData
{
    // #6306 — see StudentEnrolled's own comment: only a PlatformActor subject (a teacher-plan enrolment)
    // describes anything here; a Client subject is CRM's export responsibility.
    public void Describe(IPersonalDataWriter writer)
    {
        if (Subject.Kind != EnrollmentSubjectKind.PlatformActor)
            return;

        writer.About(PersonalDataSubject.Actor(new PlatformActorId(Subject.Id)), "learning_paths.step_completed")
              .Field("enrollment_id", EnrollmentId.Value.ToString())
              .Field("learning_path_id", LearningPathId.Value.ToString())
              .Field("step_id", StepId.Value.ToString())
              .Field("completed_at", OccurredAt);
    }
}
