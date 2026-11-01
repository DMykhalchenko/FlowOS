// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #9204 — the owner's «Видалити чернетку»: a draft class is removed outright, with no reason, because nobody was told about it. Whoever may edit the draft may delete it, so the
// lookup is the edit's: by tenant for a studio draft, by owning practitioner for a venue-less one (RequestingActorId is consulted ONLY on the null-tenant path, as in CancelSlotCommand).
// A draft in any state goes — an unfinished hosting request and a not-yet-opened creation included — but a class that was opened for booking is not a draft and keeps leaving through Cancel.
public sealed record DeleteDraftSlotCommand(TenantId? TenantId, ScheduleSlotId SlotId, PlatformActorId? RequestingActorId = null);

public sealed class DeleteDraftSlotHandler
{
    private readonly IScheduleSlotRepository _repository;

    public DeleteDraftSlotHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task HandleAsync(DeleteDraftSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = command.TenantId is { } tenantId
            ? await _repository.FindAsync(command.SlotId, tenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.slot_not_found")
            : await FindOwnedVenuelessSlotAsync(command, cancellationToken).ConfigureAwait(false);

        slot.EnsureDeletableDraft();

        await _repository.RemoveAsync(slot, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<Domain.Entities.ScheduleSlot> FindOwnedVenuelessSlotAsync(DeleteDraftSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindByIdAsync(command.SlotId, cancellationToken).ConfigureAwait(false);
        if (slot is null
            || slot.TenantId is not null
            || command.RequestingActorId is not { } actorId
            || slot.Owner.Kind != SlotOwnerKind.Practitioner
            || slot.Owner.Id != actorId.Value)
            throw new InvalidOperationException("schedule.slot_not_found");
        return slot;
    }
}
