// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// #6306 — replaces GetEnrollmentsAcrossTenantsQuery. That query took bare Client Guids and its own view
// THREW for a tenant-less enrollment (enrollment.client_subject_without_tenant), so it could not represent
// a teacher-plan (PlatformActor-subject) row at all. This one takes the subject's KIND along with its id
// (EnrollmentSubject, not a bare Guid — ADR-0019's collision case: a CRM ClientId and a PlatformActorId
// share one Guid column) and its own view carries a NULLABLE tenant, so «Навчання»'s cross-tenant read
// (#5246) can show both a studio's plan and a teacher's own plan in one query. Resolving actor → CRM
// ClientIds, and actor → its own PlatformActor subject, is the Web layer's job (mirrors the #1904 rule):
// this module takes the already-resolved subject set.
public sealed record GetEnrollmentsForSubjectsQuery(IReadOnlyCollection<EnrollmentSubject> Subjects);

public sealed class GetEnrollmentsForSubjectsQueryHandler
{
    private readonly IEnrollmentRepository _repository;

    public GetEnrollmentsForSubjectsQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<SubjectScopedEnrollmentView>> HandleAsync(
        GetEnrollmentsForSubjectsQuery query, CancellationToken cancellationToken)
    {
        var enrollments = await _repository
            .GetForSubjectsAsync(query.Subjects, cancellationToken)
            .ConfigureAwait(false);

        return enrollments.Select(SubjectScopedEnrollmentView.From).ToList();
    }
}

// #5246's required-steps-only filter (MarkStepComplete's own gate, IsRequired), carried over unchanged.
// PlanOwner rides along (not just TenantId) so the Web layer can resolve a teacher-plan row's title via
// GetOwnedLearningPathsQuery(PlanOwner.Practitioner(actorId), ...) exactly the way it already resolves a
// studio row's title via PlanOwner.Studio(tenantId) — the same query, either owner kind.
public sealed record SubjectScopedEnrollmentView(
    Guid? TenantId,
    Domain.ValueObjects.PlanOwner PlanOwner,
    Guid EnrollmentId,
    Guid LearningPathId,
    EnrollmentSubject Subject,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete,
    // D52-X44 (#11633) — the progress of a Levels or an Hours plan, which RequiredTotal / RequiredComplete (the steps) do not say.
    string Form = nameof(Domain.ValueObjects.PathForm.Steps),
    int? LevelIndex = null,
    int LevelCount = 0,
    int HoursMinutes = 0)
{
    public static SubjectScopedEnrollmentView From(Domain.Aggregates.Enrollment e)
    {
        var required = e.Progress.Where(p => p.IsRequired).ToList();
        return new SubjectScopedEnrollmentView(
            e.TenantId?.Value, e.PlanOwner, e.Id.Value, e.LearningPathId.Value, e.Subject,
            e.Status.ToString(), e.EnrolledAt, e.CompletedAt,
            required.Count, required.Count(p => p.IsComplete),
            e.Form.ToString(), e.LevelIndex, e.LevelCount, e.HoursMinutes);
    }
}
