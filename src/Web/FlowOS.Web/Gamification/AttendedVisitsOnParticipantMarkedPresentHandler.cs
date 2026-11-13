// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #7398 — a person became present after the seal (a late self-attest, a corroborated or added walk-in, a host's resolution). Before the seal the reconcile is a no-op — the seal itself reconciles. The whole present set is re-read and reconciled (AttendedVisitsReconciler), so this event only says which class to look at.
public sealed class AttendedVisitsOnParticipantMarkedPresentHandler : IOutboxEventHandler
{
    private readonly AttendedVisitsReconciler _reconciler;

    public AttendedVisitsOnParticipantMarkedPresentHandler(AttendedVisitsReconciler reconciler) => _reconciler = reconciler;

    public string EventType => typeof(ParticipantMarkedPresent).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.participant_marked_present_unreadable");

        return _reconciler.ReconcileAsync(payload.OccurrenceId, cancellationToken);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId);
}
