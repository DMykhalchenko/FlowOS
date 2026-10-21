// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7431 — the step back of a publish that broke halfway. A personal class in a rented hall is made in three calls (her draft, its placement in the studio's hall, its opening); if the
// second or the third refuses, the draft the first made is not a draft she asked to keep, and a retry would make a second one. This removes it — and ONLY it: a slot of hers, still a
// draft, never opened (CreationPending). A slot that is not hers, that was already opened, or that does not exist answers the same «no such slot», so the command cannot be used to
// delete a class anyone was told about.
public sealed record DiscardOwnDraftCommand(ScheduleSlotId SlotId, PlatformActorId ActorId);

public sealed class DiscardOwnDraftHandler
{
    private readonly IScheduleSlotRepository _slots;

    public DiscardOwnDraftHandler(IScheduleSlotRepository slots) => _slots = slots;

    public async Task HandleAsync(DiscardOwnDraftCommand command, CancellationToken cancellationToken)
    {
        var slot = await _slots.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null
            || slot.Owner.Kind != SlotOwnerKind.Practitioner
            || slot.Owner.Id != command.ActorId.Value
            || slot.Status != ScheduleSlotStatus.Draft
            || !slot.CreationPending)
            throw new InvalidOperationException("schedule.slot_not_found");

        await _slots.RemoveAsync(slot, cancellationToken).ConfigureAwait(false);
        await _slots.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
