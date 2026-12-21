// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Web.LearningPaths;

// «Навчання»'s own row (#5246, docs/ui/components/EnrollmentDetail/spec.md) — one enrollment, cross-tenant,
// with the curriculum's title and studio name already resolved so the cell needs no per-row fetch. The
// required-steps fraction, not the raw step count — Enrollment.MarkStepComplete's own gate, so this read
// and the domain's "is this done" question never disagree (the same rule LearningPathEnrollmentView above
// follows from the studio's side). TenantId/TenantName are nullable since #6306: a teacher-plan enrolment
// (LearningPath.Owner.Kind == Practitioner) has no tenant at all (IPlatformOwned).
// PlanOwner rides along (#6306) so EnrollmentDetail can act on the row (GetProgress/MarkStepComplete/
// Withdraw) without a separate TenantId parameter — a teacher-plan row has none, and PlanOwner is the
// one fact every one of those calls actually needs (each already takes PlanOwner at the Application layer).
public sealed record StudentEnrollmentSummary(
    Guid? TenantId,
    string? TenantName,
    PlanOwner PlanOwner,
    Guid EnrollmentId,
    Guid LearningPathId,
    string LearningPathTitle,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete,
    // Who the plan is from — the studio's name, or the teacher's short name («Марія Б.») for a teacher plan: what tells two plans of one list apart («Меню», D52-N13). Null when a teacher has no profile name.
    string? OwnerName = null,
    // D52-X44 (#11633) — the form of the plan and what its progress is made of: a Levels plan names its current level, an Hours plan counts minutes against a goal.
    string Form = "Steps",
    string? LevelName = null,
    int? LevelIndex = null,
    int LevelCount = 0,
    int HoursMinutes = 0,
    int? HoursGoalMinutes = null,
    // #9736 — every level of a Levels plan by name, in order, so a row can draw them all and mark the current one (LevelIndex); null for the other forms.
    IReadOnlyList<string>? Levels = null);

public interface IEnrollmentClient
{
    Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken);

    // #6306 (DEC-146 (item 5 is DEC-154's) rule 4) — the teacher-plan leg: enrolling an actor into the TEACHER's own plan,
    // gated on an open TeacherStudentEdge. The gate is composed HERE, not in LearningPaths.Application —
    // that module must not reference Relationships (this feature's own AC).
    Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(
        PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken cancellationToken);

    // #6306 — widened from TenantId to PlanOwner: a teacher-plan enrollment has no tenant, and the
    // student's own EnrollmentDetail sheet (the only caller of these three) needs to withdraw/complete a
    // step/read progress on EITHER kind of row. Every Application-layer command/query already took a
    // PlanOwner — only the Web client's own signature was tenant-shaped.
    Task<EnrollmentProgressView> WithdrawAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> MarkStepCompleteAsync(PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken);
    Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<EnrollmentProgressView> GetProgressAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken);

    // «Навчання» cell's own source (#5246) — every enrollment this actor holds, across every studio they
    // are a CRM client of, PLUS every teacher-plan enrolment held under the actor's own PlatformActor
    // subject (#6306). Actor-scoped, not tenant-scoped.
    Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
