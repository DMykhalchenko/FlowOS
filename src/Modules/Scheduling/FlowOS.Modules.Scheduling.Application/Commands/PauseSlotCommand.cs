// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7309 / DEC-182 item 3, DEC-192 F2 — pause and resume a class by hand. No reason is asked. Same two shapes as CancelSlotCommand: a
// tenant-scoped caller is authorised upstream and the lookup is scoped to the tenant; a venue-less slot's caller is checked against its
// practitioner owner here, with one answer for «no such slot» and «not yours».
public sealed record PauseSlotCommand(
    TenantId? TenantId, ScheduleSlotId SlotId, DateTimeOffset ResumeAtUtc, PlatformActorId? RequestingActorId = null);

public sealed record ResumeSlotCommand(TenantId? TenantId, ScheduleSlotId SlotId, PlatformActorId? RequestingActorId = null);

public sealed class PauseSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public PauseSlotHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(PauseSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotOwnership
            .FindAsync(_repository, command.TenantId, command.SlotId, command.RequestingActorId, cancellationToken)
            .ConfigureAwait(false);

        slot.Pause(command.ResumeAtUtc, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}

public sealed class ResumeSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public ResumeSlotHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(ResumeSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotOwnership
            .FindAsync(_repository, command.TenantId, command.SlotId, command.RequestingActorId, cancellationToken)
            .ConfigureAwait(false);

        slot.Resume(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}

internal static class SlotOwnership
{
    public static async Task<Domain.Entities.ScheduleSlot> FindAsync(
        IScheduleSlotRepository repository, TenantId? tenantId, ScheduleSlotId slotId, PlatformActorId? requestingActorId,
        CancellationToken cancellationToken, bool allowRentedHall = false)
    {
        var slot = tenantId is { } tenant
            ? await repository.FindAsync(slotId, tenant, cancellationToken).ConfigureAwait(false)
            : await repository.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);

        if (slot is null
            || (tenantId is null
                && ((slot.TenantId is not null && !(allowRentedHall && slot.HallId is not null))
                    || requestingActorId is not { } actorId
                    || slot.Owner.Kind != SlotOwnerKind.Practitioner
                    || slot.Owner.Id != actorId.Value)))
            throw new InvalidOperationException("schedule.slot_not_found");

        return slot;
    }
}
