// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// The batch twin of GetConductedClassCountQuery, for surfaces that resolve many practitioners at once
// — Discover's projection asks about every row it is about to render (#2818).
//
// Cross-tenant for the same reason the singular one is (#1753): a practitioner's tally belongs to the
// person, never to the studio it happened in. That is the opposite scoping from a student's bookings
// read, and deliberately so — "what has this person taught" is a reputation question, "what did you
// book" is a privacy one.
//
// A subject with no conducted occurrence is ABSENT from the result, not present with 0. The caller
// decides what nothing means, and for a reputation surface that is "say nothing" rather than "say
// zero": a teacher who has not yet taught through this platform is not a teacher who has taught none.
public sealed record GetConductedClassCountsQuery(IReadOnlyCollection<TrustSubjectRef> Subjects);

public sealed class GetConductedClassCountsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetConductedClassCountsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<TrustSubjectRef, int>> HandleAsync(
        GetConductedClassCountsQuery query, CancellationToken cancellationToken)
        => _repository.CountConductedBySubjectsAsync(query.Subjects, cancellationToken);
}
