// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// Keyed by the PERSON and by the device ENDPOINT, with no tenant anywhere (#7454): a push subscription belongs to the person, in every studio
// and in none, exactly as the notification addressed `actor:<guid>` does.
public interface IPushSubscriptionRepository
{
    // One device = one endpoint, so the endpoint is the natural key for an upsert (the browser re-subscribes with rotated keys).
    Task<PushSubscription?> FindByEndpointAsync(string endpoint, CancellationToken cancellationToken);

    // The person's devices — what the WebPush dispatcher sends to, and what «Профіль → Сповіщення» lists.
    Task<IReadOnlyList<PushSubscription>> GetByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    Task AddAsync(PushSubscription subscription, CancellationToken cancellationToken);

    // A 404/410 from the push service means the endpoint is gone for good; the dispatcher removes the row. The account-merge step drops a
    // retired actor's rows the same way.
    Task RemoveAsync(PushSubscription subscription, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    // AUD-NOTI-012 / #8689 — the save of a registration: false when another writer registered the same endpoint first (the unique index
    // refused this one). The tracker is cleared, so the caller loads again and finds the winner.
    Task<bool> TrySaveRegistrationAsync(CancellationToken cancellationToken);
}
