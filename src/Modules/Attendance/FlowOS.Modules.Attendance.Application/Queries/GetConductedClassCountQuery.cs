// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// Cross-tenant by design: a practitioner's conducted-class tally is partitioned strictly by trust
// subject, never by the studio it happened in (#1753). Counts sealed occurrences where the subject
// was present as Teacher or Host.
public sealed record GetConductedClassCountQuery(TrustSubjectRef Subject);

public sealed class GetConductedClassCountQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetConductedClassCountQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetConductedClassCountQuery query, CancellationToken cancellationToken)
        => _repository.CountConductedBySubjectAsync(query.Subject, cancellationToken);
}
