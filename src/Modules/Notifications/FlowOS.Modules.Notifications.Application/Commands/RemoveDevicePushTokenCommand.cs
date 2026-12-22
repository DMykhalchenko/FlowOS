// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

// The person turned push off on this device, or its session ended (net11 3.7, #11872). Idempotent: a session with no token has nothing to remove, and that is the
// answer the person wanted, so it is not an error. Only the caller's own row is removed — a row of this session that names another person is left alone.
public sealed record RemoveDevicePushTokenCommand(PlatformActorId ActorId, Guid DeviceSessionId);

public sealed class RemoveDevicePushTokenHandler(IDevicePushTokenRepository tokens)
{
    public async Task HandleAsync(RemoveDevicePushTokenCommand command, CancellationToken cancellationToken)
    {
        var existing = await tokens.FindBySessionAsync(command.DeviceSessionId, cancellationToken).ConfigureAwait(false);
        if (existing is null || existing.ActorId != command.ActorId)
            return;

        await tokens.RemoveAsync(existing, cancellationToken).ConfigureAwait(false);
        await tokens.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
