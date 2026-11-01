// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Application.Queries;

// DEC-278 / D27-T2, T3 — where a person came to a teacher is read at display by the occurrence reference, because the
// teacher-client chain row carries no tenant and no place (INV-REL-003, INV-REL-005). Cross-tenant by design, and safe on one
// precondition: the references come from the caller's own chain rows, never from a request. It returns only the class each
// reference belongs to, never the occurrence; a reference that does not exist is absent.
public sealed record GetOccurrenceSlotsQuery(IReadOnlyCollection<Guid> OccurrenceIds);

public sealed class GetOccurrenceSlotsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetOccurrenceSlotsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, Guid>> HandleAsync(GetOccurrenceSlotsQuery query, CancellationToken cancellationToken)
        => _repository.FindSlotsOfAsync(query.OccurrenceIds, cancellationToken);
}
