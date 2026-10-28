// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// INV-SCH-020 (#8950, layer 2) — the place of a class that already exists and has no studio: a draft saved without one, or a class made before the
// rule. The address and/or the point on the map; one of them must remain (the aggregate refuses to clear a place). An online class and a class
// that has a studio refuse it (INV-SCH-010 / the studio is the venue).
//
// Scoped to the class's OWNER, who is the practitioner: the slot has no tenant, so there is no studio to ask. The same answer for «no such slot»
// and «not yours», as SetSlotMeetingLink and MoveSlotOnline give.
public sealed record SetSlotPlaceCommand(
    ScheduleSlotId SlotId,
    PlatformActorId RequestingActorId,
    string? Location = null,
    GeoCoordinates? GeoLocation = null);

public sealed class SetSlotPlaceHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public SetSlotPlaceHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(SetSlotPlaceCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);

        var yours = slot is not null
            && slot.Owner.Kind == SlotOwnerKind.Practitioner
            && slot.Owner.Id == command.RequestingActorId.Value;

        if (slot is null || !yours)
            throw new InvalidOperationException("schedule.slot_not_found");

        slot.SetPlace(command.Location, command.GeoLocation, _clock.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
