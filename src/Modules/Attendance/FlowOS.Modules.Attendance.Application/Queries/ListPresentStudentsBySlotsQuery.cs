// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #7463 (DEC-269) — the students Present at the closed classes among these slots of one tenant (null: the classes with no studio). A visit is a student and a slot; the time is the slot's, joined in Web.
public sealed record ListPresentStudentsBySlotsQuery(TenantId? TenantId, IReadOnlyCollection<Guid> SlotIds);

public sealed class ListPresentStudentsBySlotsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public ListPresentStudentsBySlotsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyList<StudentVisitRef>> HandleAsync(ListPresentStudentsBySlotsQuery query, CancellationToken cancellationToken)
        => _repository.ListPresentStudentsBySlotsAsync(query.TenantId, query.SlotIds, cancellationToken);
}
