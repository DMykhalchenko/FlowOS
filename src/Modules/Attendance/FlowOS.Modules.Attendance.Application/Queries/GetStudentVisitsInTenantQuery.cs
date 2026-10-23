// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// One visit: this subject was present as a Student at the occurrence of this slot. No time here — Attendance
// keeps who came, not when the class was; the start of the slot is joined from Scheduling at the Web
// composition root (the same split SealedOccurrenceRef documents).
public sealed record StudentVisitRef(TrustSubjectRef Subject, Guid SlotId);

// Every visit of a studio's students, for the «Учні» list (#8286, DEC-277 D27-S3): last visit, number of
// visits, the segments. A visit is a SEALED occurrence of this tenant in which the part is a Student who
// was Present — the occurrences the student's own tally counts (GetAttendedClassCountQuery). The Web join
// to Scheduling then drops a visit whose slot has no start to date it by, so the list can show fewer than
// the tally for exactly those. The subject is either a platform actor or, for a person with no account,
// DEC-057's tenant-local surrogate; the caller matches both against its clients.
public sealed record GetStudentVisitsInTenantQuery(TenantId TenantId);

public sealed class GetStudentVisitsInTenantQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetStudentVisitsInTenantQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyList<StudentVisitRef>> HandleAsync(GetStudentVisitsInTenantQuery query, CancellationToken cancellationToken)
        => _repository.ListStudentVisitsInTenantAsync(query.TenantId, cancellationToken);
}
