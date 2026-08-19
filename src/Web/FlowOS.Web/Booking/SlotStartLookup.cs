// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;

namespace FlowOS.Web.Booking;

// #3067 — resolves a slot's start instant for the booking paths that hold only a SlotId.
//
// The student-facing paths already carry the slot's detail (EventDetailDto.StartUtc) and pass it straight
// through. The staff/API paths do not: they receive a SlotId and a capacity from a request, and nothing
// else — the same asymmetry SlotInstructorBookerCheck exists to bridge, for the same reason (Booking must
// not reference Scheduling, so the composition happens here in the host, #1904).
//
// <para><b>It is resolved here and deliberately NOT taken from the request.</b> The neighbouring cancel
// endpoint accepts <c>ClassStartUtc</c> in its body and feeds it to the cancellation-window guard, which
// means a caller can choose the value the guard is measured against. Repeating that shape here would make
// the past-class guard decorative: anyone could book a class that already happened by claiming it starts
// tomorrow. A guard is only worth the trust placed in its input.</para>
public sealed class SlotStartLookup
{
    private readonly GetSlotsByIdsQueryHandler _slots;

    public SlotStartLookup(GetSlotsByIdsQueryHandler slots) => _slots = slots;

    /// <summary>
    /// The slot's start instant, or <c>null</c> when this tenant has no such slot.
    ///
    /// <para>Null is FAIL-CLOSED by contract: a caller that cannot establish when the class starts has not
    /// shown that it lies in the future, and must refuse rather than proceed. The query is tenant-scoped, so
    /// a slot belonging to another tenant also answers null — which is the correct answer to "may this
    /// tenant book it", arrived at from a different direction.</para>
    /// </summary>
    public async Task<DateTimeOffset?> FindStartUtcAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
    {
        var slots = await _slots
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [slotId]), cancellationToken)
            .ConfigureAwait(false);

        return slots.Count == 0 ? null : slots[0].StartUtc;
    }
}
