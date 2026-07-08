using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #2093 — per-discipline practice volume, feeding the aura's proportional-by-event-count blend
// (Phase 2 of #2063). Cross-tenant by design, like GetConductedClassCountQuery/GetAttendedClassCountQuery
// (#1753): partitioned strictly by trust subject. Counts sealed occurrences grouped by the occurrence's
// denormalized Discipline (a taxonomy slug, null-discipline occurrences excluded); mirrors the existing
// Conducted/Attended role-scope split rather than a single generic query, since the two role scopes feed
// different callers (practitioner hero vs. student hero) with different Role filters.
public sealed record GetConductedDisciplineDistributionQuery(TrustSubjectRef Subject);

public sealed class GetConductedDisciplineDistributionQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetConductedDisciplineDistributionQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<string, int>> HandleAsync(GetConductedDisciplineDistributionQuery query, CancellationToken cancellationToken)
        => _repository.GetConductedDisciplineDistributionAsync(query.Subject, cancellationToken);
}

public sealed record GetAttendedDisciplineDistributionQuery(TrustSubjectRef Subject);

public sealed class GetAttendedDisciplineDistributionQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetAttendedDisciplineDistributionQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<string, int>> HandleAsync(GetAttendedDisciplineDistributionQuery query, CancellationToken cancellationToken)
        => _repository.GetAttendedDisciplineDistributionAsync(query.Subject, cancellationToken);
}
