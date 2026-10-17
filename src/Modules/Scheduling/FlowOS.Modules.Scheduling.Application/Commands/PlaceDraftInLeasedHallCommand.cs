// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-362 B-5 / #7904 — a practitioner places their own venue-less draft in a studio's hall they have the use of. The owner stays the person; the venue
// becomes the studio (ScheduleSlot.PlaceInLeasedHall). The lease is read from Scheduling's own projection of Leasing's grants, never from Leasing
// (DEC-098), and must cover the class: live (not ended), for this studio and hall (or every hall), and — when the draft has a time — over the whole of it.
// Without a lease nothing changes. The same answer for «no such slot» and «not yours».
public sealed record PlaceDraftInLeasedHallCommand(ScheduleSlotId SlotId, PlatformActorId ActorId, TenantId StudioTenantId, HallId HallId);

public sealed class PlaceDraftInLeasedHallHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly ILeasedHostGrantRepository _grants;
    private readonly TimeProvider _clock;

    public PlaceDraftInLeasedHallHandler(
        IScheduleSlotRepository slots, IHallRepository halls, ILeasedHostGrantRepository grants, TimeProvider? clock = null)
    {
        _slots = slots;
        _halls = halls;
        _grants = grants;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(PlaceDraftInLeasedHallCommand command, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null || slot.Owner.Kind != SlotOwnerKind.Practitioner || slot.Owner.Id != command.ActorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");

        // The hall must be the studio's own: a studio id and a hall id that do not belong together are not a place.
        _ = await _halls.FindAsync(command.HallId, command.StudioTenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.hall_not_found");

        // The moment the lease is asked about is the class's, not now: a rental window lies ahead, and a lease that has not begun yet is still the
        // one that covers a class inside it. A draft with no time yet is asked about now.
        var asOf = slot.TimeRange?.StartUtc ?? _clock.GetUtcNow();
        var live = await _grants.ListForActorAsync(command.StudioTenantId, command.ActorId, asOf, cancellationToken).ConfigureAwait(false);

        var covered = live.Any(g =>
            g.AuthorisesAt(asOf, command.HallId)
            && (slot.TimeRange is not { } range || range.EndUtc <= g.EffectiveToUtc));

        if (!covered)
            throw new InvalidOperationException("schedule.no_lease_for_hall");

        slot.PlaceInLeasedHall(command.StudioTenantId, command.HallId);
        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
