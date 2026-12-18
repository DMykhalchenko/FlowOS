// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;

namespace FlowOS.Web.Wallet;

// The leader is printed on the pass. A replacement (DEC-275) raises this event as well as SlotLeaderReplaced.
public sealed class WalletPassOnSlotInstructorAssignedHandler(WalletPassChanges changes) : IOutboxEventHandler
{
    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.SlotInstructorAssigned).FullName!;

    public Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        return changes.MarkClassAsync(payload.SlotId.Value, payload.OccurredAtUtc, cancellationToken);
    }

    private sealed record Payload(GuidValue SlotId, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
