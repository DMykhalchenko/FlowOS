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
        var forRentalWindow = payload.ForRentalWindow ?? WasRentalWindow(payload.EffectiveFromUtc, payload.EffectiveToUtc);

        // The outbox delivers at least once, so a redelivery must leave ONE row saying the same thing
        // rather than a second grant for the same lease.
        var existing = await _grants.FindAsync(payload.HostLeaseId.Value, cancellationToken).ConfigureAwait(false);

        if (existing is null)
        {
            // #7756 — two drains can hold this one message at once (the outbox is at least once), and both find no
            // row. The insert is the race: the loser's TryAdd answers false and it falls through to the refresh
            // below, on the row the winner wrote, instead of failing on the duplicate key.
            var created = await _grants.TryAddAsync(
                LeasedHostGrant.Project(
                    payload.HostLeaseId.Value,
                    new TenantId(payload.TenantId.Value),
                    new PlatformActorId(payload.GranteeActorId.Value),
                    hallId,
                    payload.RateKopecks,
                    payload.EffectiveFromUtc,
                    payload.EffectiveToUtc,
                    now,
                    forRentalWindow),
                cancellationToken).ConfigureAwait(false);
            if (created)
                return;

            existing = await _grants.FindAsync(payload.HostLeaseId.Value, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("outbox.leased_host_grant_vanished");
        }

        // #4652 — a row that has already ENDED must not be brought back. The outbox continues past a
        // failed message, so this activation may be a retry that is arriving AFTER its own lease's
        // ending drained. Refreshing here would restore an authorisation nothing can revoke again:
        // HostLeaseEnded has been stamped handled, and it is the only event that would remove it.
        if (existing.EndedAtUtc is not null)
            return;

        existing.Refresh(hallId, payload.RateKopecks, payload.EffectiveFromUtc, payload.EffectiveToUtc, now, forRentalWindow);

        await _grants.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // #7918 — a message written before the marker existed carries none. A rental window never crosses midnight (DEC-362 B-2), so it is
    // at most one local day, 25 hours on the day the clocks go back; anything longer was a standing grant. A shorter standing grant read as a
    // rental only keeps its hours marked, the side that cannot double-book.
    private static readonly TimeSpan LongestRentalWindow = TimeSpan.FromHours(25);

    private static bool WasRentalWindow(DateTimeOffset fromUtc, DateTimeOffset toUtc) => toUtc - fromUtc <= LongestRentalWindow;

    private sealed record HostLeaseActivatedPayload(
        GuidValue HostLeaseId,
        GuidValue TenantId,
        GuidValue GranteeActorId,
        Guid? HallId,
        DateTimeOffset EffectiveFromUtc,
        DateTimeOffset EffectiveToUtc,
        long RateKopecks,
        bool? ForRentalWindow,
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

        // #4652 — the ending is RECORDED, not applied by deletion. Deleting the row was correct for the
        // ordinary case and silently wrong for the out-of-order one: an activation that threw once and is
        // retried after this point found nothing to collide with and re-created the grant, permanently.
        //
        // No row at all means the activation has not landed yet (it failed, and its retry is still ahead
        // of us). A tombstone is written so that retry has something to find. That is the whole fix: the
        // ending must leave a mark whether or not the activation ever did.
        if (existing is null)
        {
            // #7756 — as in the activation: a concurrent delivery may have written the row between the read above
            // and this insert. The loser records its ending on the winner's row.
            var created = await _grants.TryAddAsync(
                LeasedHostGrant.Tombstone(
                    payload.HostLeaseId.Value,
                    new TenantId(payload.TenantId.Value),
                    new PlatformActorId(payload.GranteeActorId.Value),
                    payload.HallId is { } raw ? new HallId(raw) : (HallId?)null,
                    payload.OccurredAt),
                cancellationToken).ConfigureAwait(false);
            if (created)
                return;

            existing = await _grants.FindAsync(payload.HostLeaseId.Value, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("outbox.leased_host_grant_vanished");
        }

        existing.MarkEnded(payload.OccurredAt);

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
