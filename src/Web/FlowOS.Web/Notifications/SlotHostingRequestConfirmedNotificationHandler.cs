// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Domain.Events;

namespace FlowOS.Web.Notifications;

// DEC-249 D21-K1 (#7422) — the studio confirmed the teacher's hosting request (DoD#2: the teacher is told the
// outcome). In-app only, to the teacher as an ACTOR — a hosting request is addressed by one studio to a person
// from outside its tenant, so a client ref would reach the wrong scope. An IOutboxEventHandler, never a
// post-commit dispatch, so the note exists iff the confirmation's commit did (ADR-0015). Dedupe on the request
// id: an at-least-once replay collapses to one note per confirmation.
internal sealed class SlotHostingRequestConfirmedNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = SlotHostingNotificationTemplateKeys.Confirmed;

    private readonly RequestNotificationHandler _requestNotification;
    private readonly ILogger<SlotHostingRequestConfirmedNotificationHandler> _logger;

    public SlotHostingRequestConfirmedNotificationHandler(
        RequestNotificationHandler requestNotification,
        ILogger<SlotHostingRequestConfirmedNotificationHandler> logger)
    {
        _requestNotification = requestNotification;
        _logger = logger;
    }

    public string EventType => typeof(SlotHostingRequestConfirmed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var domainEvent = JsonSerializer.Deserialize<SlotHostingRequestConfirmed>(message.Payload)
            ?? throw new InvalidOperationException("outbox.slot_hosting_confirmed_unreadable");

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
            // Replay of a confirmation the teacher was already told about — the in-app uniqueness guard on the
            // request id. Letting it bubble would retry the drain forever.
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
