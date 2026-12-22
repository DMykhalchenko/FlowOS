// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The native shell handed over (or rotated) its push token (net11 3.7, #11872). The person and the session are the CALLER'S — from the bearer token, never a field of
// the request. One row per session: the same session registering again replaces the token in place.
public sealed record RegisterDevicePushTokenCommand(PlatformActorId ActorId, Guid DeviceSessionId, DevicePushTokenProvider Provider, string Token);

public sealed class RegisterDevicePushTokenHandler(IDevicePushTokenRepository tokens, TimeProvider clock)
{
    // One retry: the loser of a race on one session reloads, finds the winner's row and replaces its token. A second refusal in a row is not a race any more.
    private const int MaxAttempts = 2;

    public async Task HandleAsync(RegisterDevicePushTokenCommand command, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            var now = clock.GetUtcNow();
            var existing = await tokens.FindBySessionAsync(command.DeviceSessionId, cancellationToken).ConfigureAwait(false);

            if (existing is not null && existing.ActorId == command.ActorId)
            {
                existing.Replace(command.Provider, command.Token, now);
                await tokens.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            // A row of this session that names another person cannot be this session's: a session has one person. It is replaced, never trusted.
            if (existing is not null)
                await tokens.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);

            await tokens.AddAsync(
                DevicePushToken.Register(command.ActorId, command.DeviceSessionId, command.Provider, command.Token, now), cancellationToken).ConfigureAwait(false);
            if (attempt >= MaxAttempts)
            {
                await tokens.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
                return;
            }

            if (await tokens.TrySaveRegistrationAsync(cancellationToken).ConfigureAwait(false))
                return;
        }
    }
}
