// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Places;
using FlowOS.BuildingBlocks.Domain.Online;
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
    // The reason a class cancelled by the alarm rule carries; the refund of existing cancellation follows the ClassCancelled event.
    public const string CancelledByAlarmReason = "alarm";

    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;
    private readonly IShelterRuleQuery? _rules;

    public EnterSlotAlarmHandler(IScheduleSlotRepository repository, TimeProvider? clock = null, IShelterRuleQuery? rules = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
        _rules = rules;
    }

    public async Task<ScheduleSlotDto> HandleAsync(EnterSlotAlarmCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotAlarmLookup.FindAsync(_repository, command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

        // DEC-359: an online class has no place to take shelter from, so an alarm does not touch it.
        if (slot.Format == ClassFormat.Online)
            return ScheduleSlotDto.From(slot);

        var rule = await RuleAsync(command.TenantId, cancellationToken).ConfigureAwait(false);
        if (rule?.Outcome == ShelterRuleOutcome.ContinueOnSite)
            return ScheduleSlotDto.From(slot);

        var now = _clock.GetUtcNow();
        slot.EnterAlarm(now);
        if (rule?.Outcome == ShelterRuleOutcome.Cancel)
            slot.CancelFromAlarm(CancelledByAlarmReason, now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }

    // A studio that declared no shelter keeps the pause (null); a class with no studio runs by the default rule (owner 2026-10-28).
    private async Task<ShelterRule?> RuleAsync(TenantId? tenantId, CancellationToken cancellationToken)
    {
        if (_rules is null)
            return null;

        return tenantId is { } tenant
            ? await _rules.FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            : _rules.DefaultForStudioLessClass;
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
