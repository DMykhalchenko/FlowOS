// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// Cross-tenant by design: a student's attended-class tally is partitioned strictly by trust subject,
// never by the studio it happened in (#1753). Counts sealed occurrences where the subject was present
// as Student.
public sealed record GetAttendedClassCountQuery(TrustSubjectRef Subject);

public sealed class GetAttendedClassCountQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetAttendedClassCountQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<int> HandleAsync(GetAttendedClassCountQuery query, CancellationToken cancellationToken)
        => _repository.CountAttendedBySubjectAsync(query.Subject, cancellationToken);
}
