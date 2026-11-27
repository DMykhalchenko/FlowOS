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

// D52-X39g (#11551) — tells the BUYER that the gift they paid for is ready, what the payment screen promises («і прийде сповіщення»): «Інфо», so in the app only, never a push or an e-mail, whatever confirmed
// the payment. It carries no code and no link to the gift: the tap opens «Мої оплати», where the link is behind the buyer's sign-in. A person's notice is addressed under the platform tenant and correlated on the
// gift, so a redelivery collides with the row the first attempt wrote.
internal sealed class MembershipGiftIssuedNotificationHandler(
    RequestNotificationHandler requestNotification,
    IMembershipGiftRepository gifts,
    ITenantRepository tenants,
    ILogger<MembershipGiftIssuedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "memberships.gift_ready";

    /// <summary>The buyer's «Мої оплати»: where the gift's row, its link and its QR are.</summary>
    public const string Target = "/me/payments";

    public string EventType => typeof(MembershipGiftIssued).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var issued = JsonSerializer.Deserialize<MembershipGiftIssued>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var gift = await gifts.FindAsync(issued.TenantId, issued.GiftId, cancellationToken).ConfigureAwait(false);
        if (gift is null)
        {
            logger.LogWarning("No gift {GiftId} for outbox message {OutboxId}: its buyer is not told. Not retried.", issued.GiftId.Value, message.Id);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["Name"] = gift.RecipientName,
            ["Plan"] = gift.PlanName,
            [NotificationParameterKeys.TargetRoute] = Target,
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
