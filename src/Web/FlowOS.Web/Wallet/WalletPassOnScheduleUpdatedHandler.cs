// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Wallet;

// Time, place, format and title of a class are printed on the passes of its bookings.
public sealed class WalletPassOnScheduleUpdatedHandler(WalletPassChanges changes) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ScheduleUpdated).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        return changes.MarkClassAsync(payload.SlotId.Value, payload.OccurredAtUtc, cancellationToken);
    }

    private sealed record Payload(GuidValue SlotId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
