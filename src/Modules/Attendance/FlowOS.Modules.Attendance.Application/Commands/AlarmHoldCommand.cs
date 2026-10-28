// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #7347 / DEC-229 item 6 — a class in an alarm is not abandoned by the timeout, and the time it was held is not counted against the host's
// closing window. Scheduling tells this module only that the class's alarm began and ended (an event, never a reference); the composition root
// turns each event into one of these. Both are quiet when there is no occurrence to hold: an alarm can begin before the class has opened.
public sealed record HoldOccurrenceForAlarmCommand(TenantId? TenantId, SlotId SlotId, DateTimeOffset SinceUtc);

public sealed record ReleaseOccurrenceFromAlarmCommand(TenantId? TenantId, SlotId SlotId, DateTimeOffset EndedUtc);

public sealed class HoldOccurrenceForAlarmHandler
{
    private readonly IActOccurrenceRepository _repository;

    public HoldOccurrenceForAlarmHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task HandleAsync(HoldOccurrenceForAlarmCommand command, CancellationToken cancellationToken)
        => ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (occurrence is null)
                return false;

            occurrence.HoldForAlarm(command.SinceUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}

public sealed class ReleaseOccurrenceFromAlarmHandler
{
    private readonly IActOccurrenceRepository _repository;

    public ReleaseOccurrenceFromAlarmHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task HandleAsync(ReleaseOccurrenceFromAlarmCommand command, CancellationToken cancellationToken)
        => ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (occurrence is null)
                return false;

            occurrence.ReleaseFromAlarm(command.EndedUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
