// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Web.Notifications;

// #8685, data-retention.md → Notifications ruling — a person's account was deleted: the notifications addressed to them are anonymised in
// place, and their action items, push subscriptions and preferences are erased (ErasePersonNotificationsHandler). The same signal
// the other module-local erasures read (PrivacyRequestCompleted, AccountDeletion).
//
// Idempotent: the outbox delivers at least once, and a redelivery finds nothing left to do.
public sealed class NotificationsAccountErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public NotificationsAccountErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(PrivacyRequestCompleted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PrivacyRequestCompletedPayload>(message.Payload);

        // A MISSING RequestType would default to ordinal 0 (DataExport) and silently skip a real deletion — and an unreadable
        // erasure must be loud: skipping it would leave a real person's notifications behind.
        if (payload?.ActorId is null || payload.RequestType is null)
            throw new InvalidOperationException("outbox.privacy_request_completed_unreadable");

        if (payload.RequestType.Value != PrivacyRequestType.AccountDeletion)
            return;

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ErasePersonNotificationsHandler>()
            .HandleAsync(new ErasePersonNotificationsCommand(new PlatformActorId(payload.ActorId.Value)), cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record PrivacyRequestCompletedPayload(GuidValue? ActorId, PrivacyRequestType? RequestType);
}
