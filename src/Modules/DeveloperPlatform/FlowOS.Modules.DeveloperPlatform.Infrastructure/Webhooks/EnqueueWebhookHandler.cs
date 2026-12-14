// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.Extensions.Logging;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Installations;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Webhooks;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Webhooks;

// One instance per published event type; the composition root owns the list, because the types are other modules'.
public sealed class EnqueueWebhookHandler(
    string eventType,
    string eventName,
    AppScope scope,
    ITenantAppInstallationRepository installations,
    IAppRegistrationRepository apps,
    IWebhookDeliveryRepository deliveries,
    IWebhookEventFilter filter,
    TimeProvider time,
    ILogger<EnqueueWebhookHandler> logger) : IOutboxEventHandler
{
    public string EventType => eventType;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        // A platform-scope event belongs to no studio, so no installation may see it.
        if (message.TenantId is not { } tenantId)
            return;

        if (WebhookBody.From(eventName, message) is not { } body)
        {
            logger.LogError("Outbox message {MessageId} ({Event}) is not a JSON object, so no webhook is queued", message.Id, eventName);
            return;
        }

        var live = await installations.GetLiveOfTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        var interested = live.Where(i => i.Scopes.Contains(scope) && i.InstalledAt <= message.OccurredAtUtc).ToList();
        if (interested.Count == 0 || await filter.IsHiddenAsync(tenantId, message.Payload, cancellationToken).ConfigureAwait(false))
            return;

        foreach (var installation in interested)
        {
            var app = await apps.FindAsync(installation.AppId, cancellationToken).ConfigureAwait(false);
            if (app?.WebhookUrl is null
                || await deliveries.ExistsAsync(installation.Id, message.Id, cancellationToken).ConfigureAwait(false))
                continue;

            deliveries.Add(WebhookDelivery.Enqueue(
                installation, scope, message.Id, eventName, body, time.GetUtcNow()));
        }

        await deliveries.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
