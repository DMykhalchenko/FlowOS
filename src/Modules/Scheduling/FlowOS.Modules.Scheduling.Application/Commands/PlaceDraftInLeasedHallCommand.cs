// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// DEC-362 B-5 / #7904 — a practitioner places their own venue-less draft in a studio's hall they have the use of. The owner stays the person; the venue
// becomes the studio (ScheduleSlot.PlaceInLeasedHall). Whether the lease covers the class is LeasedHallCoverage's rule; a draft with no time yet is
// asked about now. Without a lease nothing changes. The same answer for «no such slot» and «not yours».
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

        await LeasedHallCoverage.EnsureAsync(
            _halls, _grants, command.ActorId, new PlannedLeasedHall(command.StudioTenantId, command.HallId),
            slot.TimeRange?.StartUtc ?? _clock.GetUtcNow(), slot.TimeRange?.EndUtc, cancellationToken).ConfigureAwait(false);

        slot.PlaceInLeasedHall(command.StudioTenantId, command.HallId);
        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
