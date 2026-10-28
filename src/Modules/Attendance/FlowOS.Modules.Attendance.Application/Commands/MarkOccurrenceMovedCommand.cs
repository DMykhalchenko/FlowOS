// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #7347 / DEC-385 — Scheduling tells this module that a class was moved after an alarm (an event, never a reference); the composition root turns it into this. Quiet when
// the class has no occurrence yet, and quiet for an occurrence opened AFTER the move: that one is the new time's, and a redelivery of the old event must not close it.
public sealed record MarkOccurrenceMovedCommand(TenantId? TenantId, SlotId SlotId, DateTimeOffset MovedAtUtc);

public sealed class MarkOccurrenceMovedHandler
{
    private readonly IActOccurrenceRepository _repository;

    public MarkOccurrenceMovedHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task HandleAsync(MarkOccurrenceMovedCommand command, CancellationToken cancellationToken)
        => ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (occurrence is null || occurrence.OpenedAt > command.MovedAtUtc)
                return false;

            occurrence.MarkMoved(command.MovedAtUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
