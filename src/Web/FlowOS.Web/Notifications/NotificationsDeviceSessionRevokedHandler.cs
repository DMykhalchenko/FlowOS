// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Notifications;

// net11 3.7 (#11872): a device session ended (signed out, security stamp changed, reuse of a spent refresh token), so the push token of that device is removed — a
// device that is signed out must not keep receiving what the person is shown. Idempotent: the outbox delivers at least once and a redelivery finds no row.
public sealed class NotificationsDeviceSessionRevokedHandler(IServiceScopeFactory scopeFactory) : IOutboxEventHandler
{
    public string EventType => typeof(DeviceSessionRevoked).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DeviceSessionRevokedPayload>(message.Payload);

        // An unreadable revocation must be loud: skipping it would leave a signed-out device registered for push.
        if (payload?.ActorId is null || payload.SessionId is null || payload.SessionId == Guid.Empty)
            throw new InvalidDataException("The outbox payload of a DeviceSessionRevoked event is unreadable.");

        using var scope = scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RemoveDevicePushTokenHandler>()
            .HandleAsync(new RemoveDevicePushTokenCommand(new PlatformActorId(payload.ActorId.Value), payload.SessionId.Value), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record DeviceSessionRevokedPayload(GuidValue? ActorId, Guid? SessionId);
}
