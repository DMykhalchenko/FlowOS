// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

public sealed record CancelSlotCommand(TenantId TenantId, ScheduleSlotId SlotId, string ReasonCode);

public sealed class CancelSlotHandler
{
    private readonly IScheduleSlotRepository _repository;

    public CancelSlotHandler(IScheduleSlotRepository repository)
        => _repository = repository;

    public async Task<ScheduleSlotDto> HandleAsync(
        CancelSlotCommand command,
        CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        slot.Cancel(command.ReasonCode, DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
