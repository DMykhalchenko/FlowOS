// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Attendance;

// #12076 — Scheduling raises ClassCancelled; a class cancelled after it began (only from an alarm, DEC-359) has an open act that did not happen, and Attendance
// abandons it, which resolves its «відмітити присутність» item. Quiet for a class that never opened an act — the usual cancel, before the start.
public sealed class AbandonOccurrenceOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly AbandonOccurrenceHandler _abandon;

    public AbandonOccurrenceOnClassCancelledHandler(AbandonOccurrenceHandler abandon) => _abandon = abandon;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CancelledPayload>(message.Payload);
        if (payload?.SlotId is null || string.IsNullOrWhiteSpace(payload.ReasonCode))
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        await _abandon.HandleAsync(
                new AbandonOccurrenceCommand(
                    payload.TenantId is { } t ? new TenantId(t.Value) : null, new SlotId(payload.SlotId.Value), payload.ReasonCode, payload.CancelledAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record CancelledPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset CancelledAtUtc, string? ReasonCode);

    private sealed record GuidValue(Guid Value);
}
