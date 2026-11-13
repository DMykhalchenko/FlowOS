// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #7398 — a walk-in was removed from the sealed roster: their visit is voided. The whole present set is re-read and reconciled (AttendedVisitsReconciler), so this event only says which class to look at.
public sealed class AttendedVisitsOnParticipantRemovedAfterSealHandler : IOutboxEventHandler
{
    private readonly AttendedVisitsReconciler _reconciler;

    public AttendedVisitsOnParticipantRemovedAfterSealHandler(AttendedVisitsReconciler reconciler) => _reconciler = reconciler;

    public string EventType => typeof(ParticipantRemovedAfterSeal).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.participant_removed_after_seal_unreadable");

        return _reconciler.ReconcileAsync(payload.OccurrenceId, cancellationToken);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId);
}
