// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// #7347 / DEC-385 item 6 — the system moves a class whose alarm outlasted the space's threshold; the lookup is the alarm's (a null tenant reaches only a class with no studio).
public sealed record MoveAlarmedSlotCommand(TenantId? TenantId, ScheduleSlotId SlotId);

// The host chooses the new time of a moved class. Same two shapes as PauseSlotCommand: a tenant-scoped caller is authorised upstream, and a class with no studio is checked
// against its practitioner owner here, with one answer for «no such class» and «not yours».
public sealed record ChooseNewTimeCommand(
    TenantId? TenantId, ScheduleSlotId SlotId, TimeRange TimeRange, PlatformActorId? RequestingActorId = null);

public sealed class MoveAlarmedSlotHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public MoveAlarmedSlotHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(MoveAlarmedSlotCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotAlarmLookup.FindAsync(_repository, command.TenantId, command.SlotId, cancellationToken).ConfigureAwait(false);

        slot.MoveFromAlarm(_clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}

public sealed class ChooseNewTimeHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly TimeProvider _clock;

    public ChooseNewTimeHandler(IScheduleSlotRepository repository, TimeProvider? clock = null)
    {
        _repository = repository;
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<ScheduleSlotDto> HandleAsync(ChooseNewTimeCommand command, CancellationToken cancellationToken)
    {
        var slot = await SlotOwnership
            .FindAsync(_repository, command.TenantId, command.SlotId, command.RequestingActorId, cancellationToken)
            .ConfigureAwait(false);

        // The hall and the instructor must be free at the new time, as for any edit of a class's time (#3352).
        await SlotAvailabilityGuard.EnsureAvailableAsync(
            _repository, slot.TenantId, command.TimeRange.StartUtc, command.TimeRange.EndUtc, slot.HallId, slot.InstructorId, slot.Id, cancellationToken).ConfigureAwait(false);

        slot.ChooseNewTime(command.TimeRange, _clock.GetUtcNow());

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return ScheduleSlotDto.From(slot);
    }
}
