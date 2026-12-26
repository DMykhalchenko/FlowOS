// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Privacy;

/// <summary>
/// «Нагадати простору» (#13553): a letter and a notification to the owners and administrators of every space of the account that
/// asked to be deleted. Web layer, like every outbox consumer here. The person themselves is not written to.
/// </summary>
public sealed class PrivacySpacesRemindedNotificationHandler(
    IClientRepository clients,
    ISpaceAuthority authority,
    ITenantRepository tenants,
    RequestNotificationHandler requestNotification,
    ILogger<PrivacySpacesRemindedNotificationHandler> logger) : IOutboxEventHandler
{
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    public string EventType => typeof(FlowOS.Modules.Platform.Domain.Privacy.PrivacySpacesReminded).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<RemindedPayload>(message.Payload);
        if (payload?.ActorId is null)
            throw new InvalidOperationException("outbox.privacy_reminder_unreadable");

        var subject = new PlatformActorId(payload.ActorId.Value);
        var linked = await clients.GetByLinkedActorAcrossTenantsAsync(subject, cancellationToken).ConfigureAwait(false);
        foreach (var space in linked.GroupBy(c => c.TenantId))
        {
            var tenantId = space.Key;
            // The space's own name for the person: it is the one its people recognise.
            var name = $"{space.First().FirstName} {space.First().LastName}".Trim();
            var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
            if (tenant is null)
                continue;

            var zone = TimeZoneInfo.FindSystemTimeZoneById(Tenant.DefaultTimeZoneId);
            var term = TimeZoneInfo.ConvertTime(payload.RequestedAtUtc + PrivacyResponseDeadlines.FulfilmentPromise, zone);
            var parameters = new Dictionary<string, string>
            {
                ["Person"] = name.Length == 0 ? "—" : name,
                ["SpaceName"] = tenant.Name,
                ["Term"] = term.ToString("d MMMM", CultureInfo.GetCultureInfo("uk-UA")),
                [NotificationParameterKeys.TargetRoute] = $"/me/messages/c/new?support=1&as={tenantId.Value}",
            };
            // One reminder a day (the aggregate refuses a second), so the day of this one is what tells a replay from the next.
            var correlationKey = $"{payload.RequestId!.Value}:{tenantId.Value}:{payload.OccurredAtUtc:O}";

            var recipients = await authority.GetOwnersAndAdminsAsync(tenantId, cancellationToken).ConfigureAwait(false);
            foreach (var recipient in recipients.Where(r => r != subject))
            {
                foreach (var channel in Channels)
                {
                    try
                    {
                        await requestNotification.HandleAsync(
                            new RequestNotificationCommand(
                                tenantId, channel, PrivacyNotificationTemplateKeys.DeletionSpaceReminder,
                                RecipientRef.ForActor(recipient.Value).ToString(), correlationKey, parameters,
                                IsRequeue: message.WasRequeued),
                            cancellationToken).ConfigureAwait(false);
                    }
                    catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
                    {
                        // At-least-once delivery: a replay collides with the row the first attempt wrote.
                    }
                    catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
                    {
                        logger.LogWarning(
                            "Domain refused the deletion reminder on channel {Channel} for tenant {TenantId}: {Code}. Not retried.",
                            channel, tenantId.Value, ex.Message);
                    }
                }
            }
        }
    }

    private sealed record RemindedPayload(GuidValue? ActorId, GuidValue? RequestId, DateTimeOffset RequestedAtUtc, DateTimeOffset OccurredAtUtc);

    private sealed record GuidValue(Guid Value);
}
