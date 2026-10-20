// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications;

// DEC-255 D21-K11 (#7422) — the teacher's hosting request expired unanswered at the class start (DoD#2: the
// teacher is told the outcome). In-app only, to the teacher as an ACTOR, for the reasons
// SlotHostingRequestConfirmedNotificationHandler states. Dedupe on the request id.
internal sealed class SlotHostingRequestExpiredNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = SlotHostingNotificationTemplateKeys.Expired;

    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<SlotHostingRequestExpiredNotificationHandler> _logger;

    public SlotHostingRequestExpiredNotificationHandler(
        RequestNotificationHandler requestNotification,
        ILogger<SlotHostingRequestExpiredNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(SlotHostingRequestExpired).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var domainEvent = JsonSerializer.Deserialize<SlotHostingRequestExpired>(message.Payload)
            ?? throw new InvalidOperationException("outbox.slot_hosting_expired_unreadable");

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    domainEvent.TenantId,
                    NotificationChannel.InApp,
                    TemplateKey,
                    RecipientRef.ForActor(domainEvent.RequesterActorId.Value).ToString(),
                    domainEvent.RequestId.Value.ToString()),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. "
                + "Not retried — a rejection does not become acceptance.",
                TemplateKey, message.Id, ex.Message);
        }
    }
}
