// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #6523 — TenantId is nullable so this same command cancels a venue-less slot too (the manage page's
// own «Скасувати подію»), the same shape UpdateScheduleSlotCommand/CreateScheduleSlotCommand already
// carry. RequestingActorId is consulted ONLY on the null-tenant path — see UpdateScheduleSlotCommand's
// own comment for the full reasoning (repeated per-file rather than cross-referenced, since both
// commands independently need to state it to a reader who opens only one of them).
public sealed record CancelSlotCommand(TenantId? TenantId, ScheduleSlotId SlotId, string ReasonCode, PlatformActorId? RequestingActorId = null);

public sealed class CancelSlotHandler
{
    private readonly IScheduleSlotRepository _repository;

    public CancelSlotHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<ScheduleSlotDto> HandleAsync(
        CancelSlotCommand command,
        CancellationToken cancellationToken)
    {
        var slot = command.TenantId is { } tenantId
            ? await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.slot_not_found")
            : await FindOwnedVenuelessSlotAsync(command, cancellationToken).ConfigureAwait(false);

        slot.Cancel(command.ReasonCode, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }

    // #6523 — a venue-less slot: no tenant to scope the lookup on, and ownership is re-asserted here
    // rather than trusted from the Web layer (matches GetSlotForEditQuery/UpdateScheduleSlotCommand's
    // own null-tenant branches).
    private async Task<Domain.Entities.ScheduleSlot> FindOwnedVenuelessSlotAsync(CancelSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");
        if (slot.TenantId is not null
            || command.RequestingActorId is not { } actorId
            || slot.Owner.Kind != SlotOwnerKind.Practitioner
            || slot.Owner.Id != actorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");
        return slot;
    }
}
