// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Queries;

namespace FlowOS.Modules.Notifications.Application.Commands;

// net11 3.7 (#11872): one push to every live native-shell device of a person. Not yet called by any channel: routing a notification here needs the
// owner's consent rule and the provider credentials (В5/В6), both open.
public sealed record SendDevicePushCommand(PlatformActorId ActorId, DevicePushPayload Payload);

public sealed record SendDevicePushResult(int Sent, int Retry, int Removed);

public sealed class SendDevicePushHandler(IDevicePushTokenRepository tokens, IDevicePushGateway gateway, IDeviceSessionLiveness liveness)
{
    public async Task<SendDevicePushResult> HandleAsync(SendDevicePushCommand command, CancellationToken cancellationToken)
    {
        if (!gateway.IsConfigured)
            return new SendDevicePushResult(0, 0, 0);

        var all = await tokens.GetByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        var live = await liveness.LiveAmongAsync([.. all.Select(t => t.DeviceSessionId)], cancellationToken).ConfigureAwait(false);

        int sent = 0, retry = 0, removed = 0;
        foreach (var token in all)
        {
            if (!live.Contains(token.DeviceSessionId))
                continue;

            var outcome = await gateway.SendAsync(new DevicePushTarget(token.Provider, token.Token), command.Payload, cancellationToken).ConfigureAwait(false);
            switch (outcome)
            {
                case DevicePushOutcome.Sent:
                    sent++;
                    break;
                case DevicePushOutcome.TokenInvalid:
                    await tokens.RemoveAsync(token, cancellationToken).ConfigureAwait(false);
                    removed++;
                    break;
                default:
                    retry++;
                    break;
            }
        }

        if (removed > 0)
            await tokens.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new SendDevicePushResult(sent, retry, removed);
    }
}
