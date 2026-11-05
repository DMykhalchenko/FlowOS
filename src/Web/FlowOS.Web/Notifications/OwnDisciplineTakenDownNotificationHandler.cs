// SPDX-License-Identifier: Apache-2.0
using System.Collections.Immutable;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Domain.Events;

namespace FlowOS.Web.Notifications;

// D49-D7a / #9546 — tells the teacher, in-app, that a platform operator took one of their OWN disciplines off /p, and why. Single recipient, in-app only
// (the reason is the operator's words about the teacher's page; an e-mail is the owner's call). Correlated on the outbox message id, so an at-least-once replay
// collapses into one notice. The teacher cannot restore the discipline, only add another — the notice says what was taken and why, nothing more.
internal sealed class OwnDisciplineTakenDownNotificationHandler(
    RequestNotificationHandler requestNotification,
    ILogger<OwnDisciplineTakenDownNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "practitioner.own_discipline_taken_down";

    public string EventType => typeof(OwnDisciplineTakenDown).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var taken = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        if (taken.ActorId is null || string.IsNullOrWhiteSpace(taken.DisciplineName))
            throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform,
                    NotificationChannel.InApp,
                    TemplateKey,
                    RecipientRef.ForActor(taken.ActorId.Value).ToString(),
                    message.Id.ToString(),
                    ImmutableDictionary<string, string>.Empty
                        .Add("Discipline", taken.DisciplineName)
                        .Add("Reason", taken.Reason ?? string.Empty),
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery: the teacher already has this notice.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain refusal is permanent for this event; bubbling it would jam the outbox row's retries for ever.
            logger.LogWarning("The {TemplateKey} notification was refused for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }

    private sealed record Payload(GuidValue? ActorId, string? DisciplineName, string? Reason);

    private sealed record GuidValue(Guid Value);
}
