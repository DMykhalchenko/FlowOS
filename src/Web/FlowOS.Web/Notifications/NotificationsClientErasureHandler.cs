// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;

namespace FlowOS.Web.Notifications;

// #8685, data-retention.md → Notifications ruling — a studio erased a client: the notifications ABOUT them that were addressed to somebody
// else (a host's «new booking by <client>») lose the name and the notes. The ones addressed TO the client are the account-deletion path's.
//
// Idempotent: the outbox delivers at least once, and a scrubbed row no longer names the client.
public sealed class NotificationsClientErasureHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public NotificationsClientErasureHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(ClientDataErased).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<ClientDataErasedPayload>(message.Payload);

        // An unreadable erasure must be loud: skipping it would leave a real person's name behind.
        if (payload?.TenantId is null || payload.ClientId is null)
            throw new InvalidOperationException("outbox.client_data_erased_unreadable");

        using var scope = _scopeFactory.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ScrubClientSubjectNotificationsHandler>()
            .HandleAsync(
                new ScrubClientSubjectNotificationsCommand(new TenantId(payload.TenantId.Value), payload.ClientId.Value),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private sealed record GuidValue(Guid Value);

    private sealed record ClientDataErasedPayload(GuidValue? TenantId, GuidValue? ClientId);
}
