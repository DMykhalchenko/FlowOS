// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

/// <summary>
/// #4626 / DEC-098 — keeps Scheduling's own copy of Leasing's live grants current, so slot creation can
/// ask "is this actor leased here" without a synchronous cross-module read.
/// </summary>
/// <remarks>
/// In the Web layer because Web is the composition root: Leasing must not reference Scheduling and
/// Scheduling must not reference Leasing, and this needs both. The same reason every other outbox
/// consumer lives here.
/// </remarks>
public sealed class LeasedHostGrantOnLeaseActivatedHandler : IOutboxEventHandler
{
    private readonly ILeasedHostGrantRepository _grants;
    private readonly TimeProvider _clock;

    public LeasedHostGrantOnLeaseActivatedHandler(ILeasedHostGrantRepository grants, TimeProvider clock)
    {
        _grants = grants;
        _clock = clock;
    }

    public string EventType => typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<HostLeaseActivatedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.host_lease_activated_unreadable");

        var hallId = payload.HallId is { } raw ? new HallId(raw) : (HallId?)null;
        var now = _clock.GetUtcNow();

        // The outbox delivers at least once, so a redelivery must leave ONE row saying the same thing
        // rather than a second grant for the same lease.
        var existing = await _grants.FindAsync(payload.HostLeaseId.Value, cancellationToken).ConfigureAwait(false);

        if (existing is not null)
            existing.Refresh(hallId, payload.RateKopecks, payload.EffectiveFromUtc, payload.EffectiveToUtc, now);
        else
            _grants.Add(LeasedHostGrant.Project(
                payload.HostLeaseId.Value,
                new TenantId(payload.TenantId.Value),
                new PlatformActorId(payload.GranteeActorId.Value),
                hallId,
                payload.RateKopecks,
                payload.EffectiveFromUtc,
                payload.EffectiveToUtc,
                now));

        await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record HostLeaseActivatedPayload(
        GuidValue HostLeaseId,
        GuidValue TenantId,
        GuidValue GranteeActorId,
        Guid? HallId,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset EffectiveToUtc,
        long RateKopecks,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}

/// <summary>
/// The other half: an ended grant stops authorising the NEXT create. It touches nothing already created —
/// a SlotOwner is fixed at slot creation exactly as Order.Payee is fixed at booking confirmation (DEC-098).
/// </summary>
public sealed class LeasedHostGrantOnLeaseEndedHandler : IOutboxEventHandler
{
    private readonly ILeasedHostGrantRepository _grants;

    public LeasedHostGrantOnLeaseEndedHandler(ILeasedHostGrantRepository grants) => _grants = grants;

    public string EventType => typeof(FlowOS.Modules.Leasing.Domain.Events.HostLeaseEnded).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<HostLeaseEndedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.host_lease_ended_unreadable");

        var existing = await _grants.FindAsync(payload.HostLeaseId.Value, cancellationToken).ConfigureAwait(false);

        // Already gone is the SUCCESS case, not an error: a redelivered ending must be a no-op.
        if (existing is null)
            return;

        _grants.Remove(existing);
        await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private sealed record HostLeaseEndedPayload(
        GuidValue HostLeaseId,
        GuidValue TenantId,
        GuidValue GranteeActorId,
        Guid? HallId,
        string ReasonCode,
        DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
