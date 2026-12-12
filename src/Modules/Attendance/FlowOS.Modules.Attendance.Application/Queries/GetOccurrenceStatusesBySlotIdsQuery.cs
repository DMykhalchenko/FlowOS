// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// #6460 — batch twin of FindOccurrenceBySlotQuery for a picker (checkout's class/occurrence picker) that
// must know many slots' roster state at once. A slot absent from the result has never been opened.
public sealed record GetOccurrenceStatusesBySlotIdsQuery(TenantId? TenantId, IReadOnlyCollection<SlotId> SlotIds);

public sealed class GetOccurrenceStatusesBySlotIdsQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public GetOccurrenceStatusesBySlotIdsQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task<IReadOnlyDictionary<Guid, OccurrenceStatus>> HandleAsync(
        GetOccurrenceStatusesBySlotIdsQuery query, CancellationToken cancellationToken)
        => _repository.FindStatusesBySlotIdsAsync(query.SlotIds, query.TenantId, cancellationToken);
}
