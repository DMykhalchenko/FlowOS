// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

// #6812 — "is this slot an individual (one-to-one) session?", resolved server-side from the slot itself and
// never taken from a request: a caller-supplied flag would let anyone book a one-to-one session on a
// membership that does not cover it by claiming it is a group class. Composed here because Booking and
// Memberships must not reference Scheduling (#1904), the same reason SlotStartLookup lives in this folder.
//
// <para><b>A slot this tenant does not have counts as individual.</b> That is the restrictive reading, and
// deliberately so: the answer only ever narrows which membership may be drawn, so an unknown slot must not
// widen it. The booking itself refuses an unknown slot separately (<c>booking.slot_not_found</c>).</para>
public interface ISlotFormatLookup
{
    Task<bool> IsIndividualAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken);
}

public sealed class SlotFormatLookup : ISlotFormatLookup
{
    private readonly IScheduleSlotRepository _repository;

    public SlotFormatLookup(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<bool> IsIndividualAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(new ScheduleSlotId(slotId), tenantId, cancellationToken).ConfigureAwait(false);
        return slot is null || slot.EventType == ScheduleEventType.Individual;
    }
}
