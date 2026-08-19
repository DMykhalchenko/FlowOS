// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// Cross-tenant by design (#1753): a subject's conducted events are partitioned strictly by trust
// subject. Lists (not counts) the most recent sealed occurrences where the subject was present as
// Teacher or Host — newest first. Mirrors CountConducted so a practitioner's/host's taught list and
// count stay consistent. Row detail is joined from Scheduling by SlotId at the Web composition root.
public sealed record GetConductedOccurrencesBySubjectQuery(TrustSubjectRef Subject, int Limit = 12);

public sealed class GetConductedOccurrencesBySubjectQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetConductedOccurrencesBySubjectQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyList<SealedOccurrenceRef>> HandleAsync(GetConductedOccurrencesBySubjectQuery query, CancellationToken cancellationToken)
        => _repository.ListConductedBySubjectAsync(query.Subject, query.Limit, cancellationToken);
}
