// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #12076 — Scheduling tells this module that a class was cancelled (an event, never a reference); the composition root turns it into this. A class that has
// begun is cancelled only as the way out of an alarm, and its act did not happen: it is abandoned, not left for the timeout seal, which would assert an empty room.
// Quiet when the class has no occurrence, for one opened AFTER the cancel, and for one already settled (sealed or moved): a redelivery changes nothing.
public sealed record AbandonOccurrenceCommand(TenantId? TenantId, SlotId SlotId, string ReasonCode, DateTimeOffset CancelledAtUtc);

public sealed class AbandonOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;

    public AbandonOccurrenceHandler(IActOccurrenceRepository repository) => _repository = repository;

    public Task HandleAsync(AbandonOccurrenceCommand command, CancellationToken cancellationToken)
        => ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
            if (occurrence is null || occurrence.OpenedAt > command.CancelledAtUtc)
                return false;

            if (occurrence.Status is OccurrenceStatus.Sealed or OccurrenceStatus.Abandoned or OccurrenceStatus.Moved)
                return false;

            occurrence.Abandon(command.ReasonCode, command.CancelledAtUtc);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
