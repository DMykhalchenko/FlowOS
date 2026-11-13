// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Gamification;

// #7398 — the class is sealed: its present students become visits. The whole present set is re-read and reconciled (AttendedVisitsReconciler), so this event only says which class to look at.
public sealed class AttendedVisitsOnOccurrenceSealedHandler : IOutboxEventHandler
{
    private readonly AttendedVisitsReconciler _reconciler;

    public AttendedVisitsOnOccurrenceSealedHandler(AttendedVisitsReconciler reconciler) => _reconciler = reconciler;

    public string EventType => typeof(OccurrenceSealed).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.occurrence_sealed_unreadable");

        return _reconciler.ReconcileAsync(payload.OccurrenceId, cancellationToken);
    }

    private sealed record Payload(ActOccurrenceId OccurrenceId);
}
