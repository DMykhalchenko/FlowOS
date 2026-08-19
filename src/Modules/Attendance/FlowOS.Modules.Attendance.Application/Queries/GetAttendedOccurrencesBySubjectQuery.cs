// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// Cross-tenant by design (#1753): a subject's attended events are partitioned strictly by trust
// subject, never by the studio they happened in. Lists (not counts) the most recent sealed
// occurrences where the subject was present as Student — newest first. Row detail is joined from
// Scheduling by SlotId at the Web composition root; this list-and-count pair stays consistent.
public sealed record GetAttendedOccurrencesBySubjectQuery(TrustSubjectRef Subject, int Limit = 12);

public sealed class GetAttendedOccurrencesBySubjectQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetAttendedOccurrencesBySubjectQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyList<SealedOccurrenceRef>> HandleAsync(GetAttendedOccurrencesBySubjectQuery query, CancellationToken cancellationToken)
        => _repository.ListAttendedBySubjectAsync(query.Subject, query.Limit, cancellationToken);
}
