// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7347 / DEC-229 item 5 — an alarm enters and leaves a class. The caller is the system (the alarm source, a later task), not a person,
// so there is no actor to check: the lookup is scoped to the tenant that owns the class, and one answer covers «no such class» and «not this
// tenant's». A null tenant names a class with no studio (DEC-364) — an independent teacher's — and reaches ONLY such a class, never a studio's.
public sealed record EnterSlotAlarmCommand(TenantId? TenantId, ScheduleSlotId SlotId);

public sealed record EndSlotAlarmCommand(TenantId? TenantId, ScheduleSlotId SlotId);

internal static class SlotAlarmLookup
{
    internal static async Task<ScheduleSlot> FindAsync(IScheduleSlotRepository repository, TenantId? tenantId, ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        var slot = tenantId is { } tenant
            ? await repository.FindAsync(slotId, tenant, cancellationToken).ConfigureAwait(false)
            : await repository.FindByIdAsync(slotId, cancellationToken).ConfigureAwait(false);

        return slot is not null && slot.TenantId == tenantId
            ? slot
            : throw new InvalidOperationException("schedule.slot_not_found");
    }
}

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
        var slot = await SlotAlarmLookup.FindAsync(_repository, command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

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
        var slot = await SlotAlarmLookup.FindAsync(_repository, command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

        slot.EndAlarm(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
