// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7347 / DEC-229 item 5 — an alarm enters and leaves a class. The caller is the system (the alarm source, a later task), not a person,
// so there is no actor to check: the alarm belongs to a place, and the lookup is scoped to the tenant that owns it. A class with no
// studio has no place to alarm for, and one answer covers «no such class» and «not this tenant's».
public sealed record EnterSlotAlarmCommand(TenantId TenantId, ScheduleSlotId SlotId);

public sealed record EndSlotAlarmCommand(TenantId TenantId, ScheduleSlotId SlotId);

public sealed class EnterSlotAlarmHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public EnterSlotAlarmHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(EnterSlotAlarmCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        slot.EnterAlarm(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}

public sealed class EndSlotAlarmHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public EndSlotAlarmHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(EndSlotAlarmCommand command, CancellationToken cancellationToken)
    {
        var slot = await _repository.FindAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        slot.EndAlarm(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
