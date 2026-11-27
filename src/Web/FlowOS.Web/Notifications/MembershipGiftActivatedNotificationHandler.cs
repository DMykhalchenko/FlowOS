// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Notifications;

// D52-X39e (#11551) — tells the BUYER of a gift that it was activated: «Інфо», so in the app only, never a push or an e-mail, and the space is told nothing. It names the person the gift was written
// for (the name the buyer typed), never the account that activated it: anyone who holds the link may. The buyer is a person, so the notice is addressed under the platform tenant; it is correlated on
// the gift, so a redelivery collides with the row the first attempt wrote.
internal sealed class MembershipGiftActivatedNotificationHandler(
    RequestNotificationHandler requestNotification,
    IMembershipGiftRepository gifts,
    ITenantRepository tenants,
    ILogger<MembershipGiftActivatedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "memberships.gift_activated";

    public string EventType => typeof(MembershipGiftActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var activated = JsonSerializer.Deserialize<MembershipGiftActivated>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var gift = await gifts.FindAsync(activated.TenantId, activated.GiftId, cancellationToken).ConfigureAwait(false);
        if (gift is null)
        {
            logger.LogWarning("No gift {GiftId} for outbox message {OutboxId}: its buyer is not told. Not retried.", activated.GiftId.Value, message.Id);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["Name"] = gift.RecipientName,
            ["Plan"] = gift.PlanName,
        };
        if (await tenants.FindAsync(gift.TenantId, cancellationToken).ConfigureAwait(false) is { } space)
            parameters["Space"] = space.Name;

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(gift.Buyer.Value).ToString(), gift.Id.Value.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the buyer has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }
}
