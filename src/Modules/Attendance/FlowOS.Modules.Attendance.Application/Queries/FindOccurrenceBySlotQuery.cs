// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

// DEC-059 — resolves a slot's occurrence id so the Web layer can seal it (SealActOccurrenceCommand
// takes an ActOccurrenceId, not a SlotId). Null when no occurrence has been opened for this slot yet.
public sealed record FindOccurrenceBySlotQuery(TenantId? TenantId, SlotId SlotId);

public sealed class FindOccurrenceBySlotQueryHandler
{
    private readonly IActOccurrenceRepository _repository;

    public FindOccurrenceBySlotQueryHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<Guid?> HandleAsync(FindOccurrenceBySlotQuery query, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindBySlotAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return occurrence?.Id.Value;
    }
}
