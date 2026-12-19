// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Queries;

// D52-X44 (#13219) — a membership keeps only the attendance ids it was drawn on, and an attendance id is the participant part of an occurrence. Cross-tenant by design and safe on one
// precondition: the ids come from the caller's own membership rows, never from a request. It returns only the class each visit belongs to; an id that does not exist is absent.
public sealed record GetVisitSlotsQuery(IReadOnlyCollection<Guid> AttendanceIds);

public sealed class GetVisitSlotsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetVisitSlotsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, Guid>> HandleAsync(GetVisitSlotsQuery query, CancellationToken cancellationToken)
        => _repository.FindSlotsOfPartsAsync(query.AttendanceIds, cancellationToken);
}
