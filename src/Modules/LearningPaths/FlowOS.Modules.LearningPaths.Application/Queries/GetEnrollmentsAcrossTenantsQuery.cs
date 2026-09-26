// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.LearningPaths.Application.Queries;

// Cross-tenant on purpose (#5246) — the same shape as Memberships' GetClientMembershipsAcrossTenantsQuery
// (#2017/#3961): «Навчання» is the STUDENT's own cell, and a student's enrollments span every studio they
// hold a client relationship with. Resolving actor → CRM client rows is the Web layer's job (composes CRM
// with LearningPaths, mirroring the #1904 rule Memberships already follows) — this module must not know
// CRM exists, so it takes the already-resolved ClientIds rather than a PlatformActorId.
public sealed record GetEnrollmentsAcrossTenantsQuery(IReadOnlyCollection<Guid> ClientIds);

public sealed class GetEnrollmentsAcrossTenantsQueryHandler
{
    private readonly IEnrollmentRepository _repository;

    public GetEnrollmentsAcrossTenantsQueryHandler(IEnrollmentRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<TenantScopedEnrollmentView>> HandleAsync(
        GetEnrollmentsAcrossTenantsQuery query, CancellationToken cancellationToken)
    {
        var enrollments = await _repository
            .GetByClientsAcrossTenantsAsync(query.ClientIds, cancellationToken)
            .ConfigureAwait(false);

        return enrollments.Select(TenantScopedEnrollmentView.From).ToList();
    }
}

// #5246 — required-steps fraction only (Enrollment.MarkStepComplete's own gate, IsRequired), the same
// filter LearningPathDetail's studio-side LearningPathEnrollmentView already applies (#5243), so the
// student's own read and the domain's "is this done" question never disagree. Deliberately its own DTO
// rather than an extension of StudentEnrollmentView (#5242, single-tenant): that one counts EVERY step,
// not just required ones, and nothing calls it yet — widening its shape here would change a meaning
// nobody has reviewed.
public sealed record TenantScopedEnrollmentView(
    Guid TenantId,
    Guid EnrollmentId,
    Guid LearningPathId,
    Guid ClientId,
    string Status,
    DateTimeOffset EnrolledAt,
    DateTimeOffset? CompletedAt,
    int RequiredTotal,
    int RequiredComplete)
{
    public static TenantScopedEnrollmentView From(Domain.Aggregates.Enrollment e)
    {
        var required = e.Progress.Where(p => p.IsRequired).ToList();
        return new TenantScopedEnrollmentView(
            // The repository returns Client subjects only, and a Client subject is always on a studio
            // plan (DEC-146 rule 2, and the enrollments CHECK constraint) — so a tenant is present.
            (e.TenantId ?? throw new InvalidOperationException("enrollment.client_subject_without_tenant")).Value, e.Id.Value, e.LearningPathId.Value, e.ClientId,
            e.Status.ToString(), e.EnrolledAt, e.CompletedAt,
            required.Count, required.Count(p => p.IsComplete));
    }
}
