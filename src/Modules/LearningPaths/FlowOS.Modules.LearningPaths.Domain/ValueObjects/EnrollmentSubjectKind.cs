// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Domain.ValueObjects;

// DEC-146 (item 5 is DEC-154's) — WHO is enrolled: a studio's CRM client (every enrolment before #6304) or a platform actor
// enrolled into a teacher's own plan. Persisted as a string; the outbox serialises it by ORDINAL, so a
// new kind goes at the END (see PlanOwnerKind).
public enum EnrollmentSubjectKind
{
    Client = 0,
    PlatformActor = 1,
}
