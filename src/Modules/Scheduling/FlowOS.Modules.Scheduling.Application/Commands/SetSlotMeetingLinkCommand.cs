// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #6978 / DEC-163 — repairing the link of an online class (a dead room mid-class), until the class ends
// (INV-SCH-012). Deliberately NOT Pro-gated: a host whose Pro lapsed can still fix a class that exists, and
// the gate is on creating new ones. Same two shapes as UpdateScheduleSlotCommand: a tenant-scoped caller is
// authorised upstream; a venue-less slot's caller is checked against its practitioner owner here.
public sealed record SetSlotMeetingLinkCommand(
    TenantId? TenantId,
    ScheduleSlotId SlotId,
    string MeetingLink,
    PlatformActorId? RequestingActorId = null);

public sealed class SetSlotMeetingLinkHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public SetSlotMeetingLinkHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(SetSlotMeetingLinkCommand command, CancellationToken cancellationToken)
    {
        var slot = command.TenantId is { } tenantId
            ? await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
            : await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);

        // The same answer for "no such slot" and "not yours" — the caller learns nothing about other owners' slots.
        if (slot is null
            || (command.TenantId is null
                && (slot.TenantId is not null
                    || command.RequestingActorId is not { } actorId
                    || slot.Owner.Kind != SlotOwnerKind.Practitioner
                    || slot.Owner.Id != actorId.Value)))
            throw new InvalidOperationException("schedule.slot_not_found");

        slot.SetMeetingLink(command.MeetingLink, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return ScheduleSlotDto.From(slot);
    }
}
