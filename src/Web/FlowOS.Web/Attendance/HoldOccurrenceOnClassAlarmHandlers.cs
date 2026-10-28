// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Attendance.Application.Commands;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Attendance;

// #7347 / DEC-229 item 6 — Scheduling raises ClassAlarmEntered / ClassAlarmEnded; Attendance must stop counting the class's closing time while
// it is held. Web is the composition root, so it is the one place that may hold both vocabularies. Both are idempotent: the commands change
// nothing on a redelivery, and are quiet when the class has no occurrence yet.
public sealed class HoldOccurrenceOnClassAlarmEnteredHandler : IOutboxEventHandler
{
    private readonly HoldOccurrenceForAlarmHandler _hold;

    public HoldOccurrenceOnClassAlarmEnteredHandler(HoldOccurrenceForAlarmHandler hold) => _hold = hold;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassAlarmEntered).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<EnteredPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_alarm_entered_unreadable");

        await _hold.HandleAsync(
                new HoldOccurrenceForAlarmCommand(payload.TenantId is { } t ? new TenantId(t.Value) : null, new SlotId(payload.SlotId.Value), payload.EnteredAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record EnteredPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset EnteredAtUtc);

    private sealed record GuidValue(Guid Value);
}

public sealed class ReleaseOccurrenceOnClassAlarmEndedHandler : IOutboxEventHandler
{
    private readonly ReleaseOccurrenceFromAlarmHandler _release;

    public ReleaseOccurrenceOnClassAlarmEndedHandler(ReleaseOccurrenceFromAlarmHandler release) => _release = release;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassAlarmEnded).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<EndedPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_alarm_ended_unreadable");

        await _release.HandleAsync(
                new ReleaseOccurrenceFromAlarmCommand(payload.TenantId is { } t ? new TenantId(t.Value) : null, new SlotId(payload.SlotId.Value), payload.EndedAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record EndedPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset EndedAtUtc, DateTimeOffset EnteredAtUtc);

    private sealed record GuidValue(Guid Value);
}

// #7347 / DEC-385 — Scheduling raises ClassMovedPending when a class is moved after an alarm; Attendance closes the act held at the old time with the outcome
// Moved. Idempotent and quiet when the class has no occurrence, or only the new time's.
public sealed class MarkOccurrenceMovedOnClassMovedPendingHandler : IOutboxEventHandler
{
    private readonly MarkOccurrenceMovedHandler _moved;

    public MarkOccurrenceMovedOnClassMovedPendingHandler(MarkOccurrenceMovedHandler moved) => _moved = moved;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassMovedPending).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<MovedPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_moved_pending_unreadable");

        await _moved.HandleAsync(
                new MarkOccurrenceMovedCommand(payload.TenantId is { } t ? new TenantId(t.Value) : null, new SlotId(payload.SlotId.Value), payload.MovedAtUtc),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record MovedPayload(GuidValue? TenantId, GuidValue? SlotId, DateTimeOffset MovedAtUtc);

    private sealed record GuidValue(Guid Value);
}
