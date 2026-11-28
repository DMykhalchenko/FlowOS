// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #6523 — TenantId is nullable so this same command serves a practitioner's OWN class too (the manage page's
// own «Скасувати подію»), the same shape UpdateScheduleSlotCommand/CreateScheduleSlotCommand already
// carry. RequestingActorId is consulted ONLY on the null-tenant path — see UpdateScheduleSlotCommand's
// own comment for the full reasoning (repeated per-file rather than cross-referenced, since both
// commands independently need to state it to a reader who opens only one of them). On that path the class may sit in a
// rented hall (#11698, D52-X46): cancelling it cancels the class and leaves the rental as it was.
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
            : await FindOwnedSlotAsync(command, cancellationToken).ConfigureAwait(false);

        slot.Cancel(command.ReasonCode, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }

    // #6523 — a practitioner's own class, with no studio or in a rented hall: no tenant of theirs to scope the lookup on, and ownership is
    // re-asserted here rather than trusted from the Web layer (matches UpdateScheduleSlotCommand's own null-tenant branch).
    private async Task<Domain.Entities.ScheduleSlot> FindOwnedSlotAsync(CancelSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");
        if (command.RequestingActorId is not { } actorId
            || slot.Owner.Kind != SlotOwnerKind.Practitioner
            || slot.Owner.Id != actorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");
        return slot;
    }
}
