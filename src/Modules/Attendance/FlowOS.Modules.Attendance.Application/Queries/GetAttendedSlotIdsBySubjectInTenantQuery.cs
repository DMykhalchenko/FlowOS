// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #9277 — which classes of this studio a person has actually attended, whether or not they ever booked one.
// A visit is a SEALED occurrence of this tenant in which the subject was Present as a Student, the same
// definition GetStudentVisitsInTenantQuery uses. It exists for the newcomer decision: a student the studio
// has taught in person, paid in cash and recorded at the door, holds an attendance and no confirmed booking.
public sealed record GetAttendedSlotIdsBySubjectInTenantQuery(TenantId TenantId, TrustSubjectRef Subject);

public sealed class GetAttendedSlotIdsBySubjectInTenantQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetAttendedSlotIdsBySubjectInTenantQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyList<Guid>> HandleAsync(GetAttendedSlotIdsBySubjectInTenantQuery query, CancellationToken cancellationToken)
        => _repository.ListAttendedSlotIdsBySubjectInTenantAsync(query.TenantId, query.Subject, cancellationToken);
}
