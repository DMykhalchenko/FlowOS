// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #7462 (DEC-268) — the closed classes of a space among the slots asked about, each with the number of Students who were Present. A slot with no sealed occurrence is absent, so «замало даних» can be told from
// «нікого не було»: the first has no entry, the second has a zero. Counts only; the Web join to Scheduling supplies the start, the title and the capacity.
public sealed record CountPresentStudentsBySlotsQuery(TenantId? TenantId, IReadOnlyCollection<Guid> SlotIds);

public sealed class CountPresentStudentsBySlotsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public CountPresentStudentsBySlotsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, int>> HandleAsync(CountPresentStudentsBySlotsQuery query, CancellationToken cancellationToken)
        => _repository.CountPresentStudentsBySlotsAsync(query.TenantId, query.SlotIds, cancellationToken);
}
