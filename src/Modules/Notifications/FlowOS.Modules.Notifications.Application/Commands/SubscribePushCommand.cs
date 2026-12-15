// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The person's browser registered (or re-registered) a device for Web Push (#7454). The actor is the signed-in person, from the session —
// never a field. One row per device: the endpoint is the key.
public sealed record SubscribePushCommand(PlatformActorId ActorId, string Endpoint, string P256dh, string Auth, string? Device);

public sealed class SubscribePushHandler
{
    private readonly IPushSubscriptionRepository _subscriptions;
    private readonly TimeProvider _clock;

    public SubscribePushHandler(IPushSubscriptionRepository subscriptions, TimeProvider clock)
    {
        _subscriptions = subscriptions;
        _clock = clock;
    }

    // One retry: the loser of a race on one endpoint reloads, finds the winner's row and refreshes it (or, for another person's, moves it).
    // A second refusal in a row is not a race any more and is reported as it is.
    private const int MaxAttempts = 2;

    public async Task<PushSubscription> HandleAsync(SubscribePushCommand command, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var now = _clock.GetUtcNow();
            var existing = await _subscriptions.FindByEndpointAsync(command.Endpoint, cancellationToken).ConfigureAwait(false);

            // The same device (endpoint) is already known. If it is this person's, refresh the rotated keys and the label in place. If it was
            // another account's — the device signed out and a different person signed in on it — the old owner no longer has this endpoint, so
            // its row is removed and a fresh one is added for whoever holds it now.
            if (existing is not null && existing.ActorId == command.ActorId)
            {
                existing.Refresh(command.P256dh, command.Auth, command.Device, now);
                await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return existing;
            }

            if (existing is not null)
                await _subscriptions.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);

            var subscription = PushSubscription.Register(command.ActorId, command.Endpoint, command.P256dh, command.Auth, command.Device, now);
            await _subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
            if (attempt >= MaxAttempts)
            {
                await _subscriptions.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return subscription;
            }

            if (await _subscriptions.TrySaveRegistrationAsync(cancellationToken).ConfigureAwait(false))
                return subscription;
        }
    }
}
