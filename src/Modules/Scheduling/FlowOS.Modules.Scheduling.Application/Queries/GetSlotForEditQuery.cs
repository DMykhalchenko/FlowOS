// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Tenant-scoped load of one slot's editable fields (#2173) for the admin edit form. Returns null when
// the slot does not exist in the tenant — the edit page then shows a not-found state.
public sealed record GetSlotForEditQuery(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class GetSlotForEditHandler
{
    private readonly IScheduleSlotRepository _slots;

    public GetSlotForEditHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task<SlotEditDto?> HandleAsync(GetSlotForEditQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        return slot is null ? null : SlotEditDto.From(slot);
    }
}
