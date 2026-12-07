// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Web.Leasing;

// «Шукаю зал» (D52-X63u, #12320 layer 9): the two events that make a hall available to a teacher who is looking. Both ask the match service, which asks the flag first.

// A hall went from not rentable to rentable. A re-save of terms that were already on is not an opening (BecameRentable); a studio-wide default has no hall and is not one either.
internal sealed class HallSeekOnHallOpenedHandler(HallSeekMatchService match) : IOutboxEventHandler
{
    public string EventType => typeof(RentalTermsSet).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var set = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        if (!set.BecameRentable || set.HallId is not { } hallId || set.TenantId is null)
            return;

        await match.HallOpenedAsync(new TenantId(set.TenantId.Value), hallId, set.OccurredAt, cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(GuidValue? TenantId, Guid? HallId, bool BecameRentable, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}

// A CONFIRMED rental was cancelled: its window is free. A withdrawn request nobody had answered frees nothing. A cancelled class is no match (D52-X63t); only this event is.
internal sealed class HallSeekOnRentalCancelledHandler(HallSeekMatchService match) : IOutboxEventHandler
{
    public string EventType => typeof(HallRentalCancelled).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var cancelled = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        if (!cancelled.WasConfirmed || cancelled.TenantId is null || cancelled.RequesterActorId is null)
            return;

        await match.WindowFreedAsync(
            new TenantId(cancelled.TenantId.Value), cancelled.HallId, cancelled.WindowStartUtc, cancelled.WindowEndUtc, cancelled.OccurredAt,
            new PlatformActorId(cancelled.RequesterActorId.Value), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(
        GuidValue? TenantId, GuidValue? RequesterActorId, Guid HallId, DateTimeOffset WindowStartUtc, DateTimeOffset WindowEndUtc, bool WasConfirmed, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
