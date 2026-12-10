// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// DEC-146 (item 5 is DEC-154's) — every predicate matches Kind AND Id (the plan owner snapshot, the subject): a CRM ClientId
// and a PlatformActorId share one Guid column, the ADR-0019 collision case.
public interface IEnrollmentRepository
{
    Task<Enrollment?> FindAsync(EnrollmentId id, PlanOwner owner, CancellationToken cancellationToken);
    Task<Enrollment?> FindActiveAsync(LearningPathId learningPathId, EnrollmentSubject subject, CancellationToken cancellationToken);
    Task<IReadOnlyList<Enrollment>> GetBySubjectAsync(PlanOwner owner, EnrollmentSubject subject, CancellationToken cancellationToken);

    // #6306 — replaces GetByClientsAcrossTenantsAsync. Cross-tenant AND cross-kind on purpose (#5246,
    // widened by DEC-146): a student's own «Навчання» cell spans every studio they hold a client
    // relationship with (a Client-kind subject per tenant) PLUS their own teacher-plan enrolments (a
    // single PlatformActor-kind subject). Each subject carries its own Kind, so the impl matches Kind AND
    // Id per subject — never a bare Guid set — the same ADR-0019 collision the module's own header comment
    // names (a CRM ClientId and a PlatformActorId can share one Guid in the shared subject_id column).
    Task<IReadOnlyList<Enrollment>> GetForSubjectsAsync(IReadOnlyCollection<EnrollmentSubject> subjects, CancellationToken cancellationToken);

    // The studio's own read: everyone enrolled in ONE path, any status — LearningPathDetail's progress
    // section (component-canon §6b's read-only region). Distinct from GetBySubjectAsync, which is the
    // opposite axis (one client, every path they hold).
    Task<IReadOnlyList<Enrollment>> GetByLearningPathAsync(PlanOwner owner, LearningPathId learningPathId, CancellationToken cancellationToken);
    // D52-J: the list of an owner's plans says «8 учнів» per plan — one grouped read instead of one per plan. A plan nobody is enrolled in has no entry; a withdrawn
    // student is not counted (a completed one is: they did the plan).
    Task<IReadOnlyDictionary<LearningPathId, int>> CountStudentsByPlanAsync(PlanOwner owner, CancellationToken cancellationToken);

    // The account-merge step (#6305): every enrolment naming this actor as the teacher-plan owner OR as the
    // subject. Kind-qualified on both sides — a client whose id equals the actor's is not matched.
    Task<IReadOnlyList<Enrollment>> GetHeldByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task AddAsync(Enrollment enrollment, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
