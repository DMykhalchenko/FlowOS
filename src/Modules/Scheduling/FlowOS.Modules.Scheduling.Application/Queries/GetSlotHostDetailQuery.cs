// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Tenant-scoped load of one slot's host-facing descriptive facts (#5233), for the «Заняття» admin
// detail sheet (SlotDetail) — mirrors GetSlotForEditQuery's shape (tenant-scoped by id, no status
// filter anywhere in the read path: neither this handler nor IScheduleSlotRepository.FindAsync's own
// EF query narrows by status, verified by reading both). A host managing their own class needs to see
// it in any status — Draft, BookingOpen or Cancelled alike. Returns null only when the slot itself
// does not exist in the tenant.
//
// Deliberately its own query rather than reusing GetEventDetailQuery, even though that one ALSO
// resolves any status (confirmed live: a Draft slot renders fully on /me/event/{id}, not "not found" —
// SlotDetail.razor's own header comment claims otherwise and is stale). The reason to stay separate is
// that GetEventDetailQuery exists to feed EventDetailClient's cross-module composition (CRM, Payments,
// Booking, Practitioner — booking state, trial eligibility, payment status), none of which this
// read-only admin view needs; this one stays inside Scheduling alone.
public sealed record GetSlotHostDetailQuery(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class GetSlotHostDetailHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly IStudioInstructorRepository _instructors;

    public GetSlotHostDetailHandler(
        IScheduleSlotRepository slots, IHallRepository halls, IStudioInstructorRepository instructors)
    {
        _slots = slots;
        _halls = halls;
        _instructors = instructors;
    }

    public async Task<SlotHostDetailDto?> HandleAsync(GetSlotHostDetailQuery query, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindAsync(query.SlotId, query.TenantId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return null;

        var hall = slot.HallId is { } hallId
            ? await _halls.FindAsync(hallId, query.TenantId, cancellationToken).ConfigureAwait(false)
            : null;
        var instructor = slot.InstructorId is { } instructorId
            ? await _instructors.FindAsync(instructorId, query.TenantId, cancellationToken).ConfigureAwait(false)
            : null;

        return new SlotHostDetailDto(
            slot.Id.Value, instructor?.DisplayName, hall?.Name, hall?.PhotoUrl, slot.CoverImageUrl, slot.PriceKopecks,
            slot.OriginalStart, instructor?.LinkedActorId?.Value);
    }
}
