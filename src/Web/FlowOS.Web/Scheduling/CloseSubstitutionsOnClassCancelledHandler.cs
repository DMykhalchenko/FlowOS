// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// #13506 — a cancelled class closes the substitution requests about it; the SubstitutionCancelled that raises then closes the asked teacher's item.
public sealed class CloseSubstitutionsOnClassCancelledHandler : IOutboxEventHandler
{
    private readonly CloseSubstitutionsForCancelledClassHandler _close;

    public CloseSubstitutionsOnClassCancelledHandler(CloseSubstitutionsForCancelledClassHandler close) => _close = close;

    public string EventType => typeof(FlowOS.Modules.Scheduling.Domain.Events.ClassCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<CancelledPayload>(message.Payload);
        if (payload?.SlotId is null)
            throw new InvalidOperationException("outbox.class_cancelled_unreadable");

        // A venue-less class has no studio, so nobody could have been asked to substitute in one.
        if (payload.TenantId is not { } tenant)
            return;

        await _close.HandleAsync(
                new CloseSubstitutionsForCancelledClassCommand(new TenantId(tenant.Value), new ScheduleSlotId(payload.SlotId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record CancelledPayload(GuidValue? TenantId, GuidValue? SlotId);

    private sealed record GuidValue(Guid Value);
}
