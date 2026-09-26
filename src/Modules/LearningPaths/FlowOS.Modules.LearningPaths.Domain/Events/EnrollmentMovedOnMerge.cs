// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Domain.Events;

// #6305, DEC-137 §4/§6 — an enrolment's platform-actor references move onto the survivor: the owner
// snapshot of a teacher plan, the subject of an actor enrolment, or both. A client subject is never
// touched; CRM's client-links step re-points the person behind it.
public sealed record EnrollmentMovedOnMerge(
    EnrollmentId EnrollmentId,
    LearningPathId LearningPathId,
    PlanOwner PlanOwner,
    EnrollmentSubject Subject,
    PlatformActorId SurvivorActorId,
    PlatformActorId RetiredActorId,
    DateTimeOffset OccurredAt);
