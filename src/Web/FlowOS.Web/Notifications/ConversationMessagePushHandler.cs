// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #9400 (owner ruling 2026-11-03, D22-M1) — a push on EVERY personal message: the one consumer of <see cref="MessageSent"/> that reaches a person
/// outside the screen. The recipient of a conversation of two is the person written to, or — when the message is for a space — each of the space's
/// owner and administrators (the people who read that space's conversations, DEC-257). No e-mail is ever requested: a message is not one of the
/// mandatory letters (D22-M1). The team chat is NOT this handler's: it pushes only on an @-mention, by its own consumer.
/// </summary>
/// <remarks>
/// The push says who writes and what (D52-X30, owner 2026-11-24, #11384): the sender as the title — «Марія · Простір Дихання» when a space writes — and the start of the text as the line, read from the
/// conversation's read model (<see cref="IMessagePushContent"/>), because the event never has the body. ADR-0026 item 2 is about the live signals, not the push. When the text cannot be read the push
/// goes by its template and is not lost. There is no «hide the text» switch yet (owner). The row is not for the bell: the bell does not read a message's template (NotificationTaxonomy.MessageTemplateKeys).
/// One tag per conversation (<see cref="NotificationParameterKeys.ActionItemTag"/>) so a newer message replaces the previous push of the same
/// conversation (D22-P4), while the correlation key is the MESSAGE — the notification's uniqueness guard is per correlation, so keying it by
/// conversation would refuse every message after the first. A person with no push device is skipped here rather than given a row the dispatcher
/// can only mark undeliverable.
/// </remarks>
internal sealed class ConversationMessagePushHandler(
    RequestNotificationHandler requestNotification,
    IPushSubscriptionRepository pushSubscriptions,
    ISpaceAuthority spaces,
    IMessagePushContent content,
    ILogger<ConversationMessagePushHandler> logger) : IOutboxEventHandler
{
    public const string Key = "conversations.message_received";

    public string EventType => typeof(MessageSent).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var sent = JsonSerializer.Deserialize<MessageSent>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        // D52-X60: the founder's welcome waits in «Підтримка FlowOS» to be read; it is no message to be woken for.
        if (sent.Kind.IsWelcome())
            return;

        // The platform is no person to push to: its operators are told by their own side (DEC-425).
        IEnumerable<PlatformActorId> recipients = sent.Recipient.IsPlatform
            ? []
            : sent.Recipient.IsSpace
                ? await spaces.GetOwnersAndAdminsAsync(new TenantId(sent.Recipient.Id), cancellationToken).ConfigureAwait(false)
                : [new PlatformActorId(sent.Recipient.Id)];

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = $"/me/messages/c/{sent.ConversationId.Value}",
            [NotificationParameterKeys.ActionItemTag] = sent.ConversationId.Value.ToString(),
        };

        // D52-X30 (#11384): the push says who writes and what — read once for all the recipients, from the conversation's read model (the event never has the text).
        if (await content.ForMessageAsync(sent, cancellationToken).ConfigureAwait(false) is { } text)
        {
            parameters[NotificationParameterKeys.PushTitle] = text.Title;
            parameters[NotificationParameterKeys.PushBody] = text.Body;
        }

        foreach (var recipient in recipients.Where(r => r != sent.Author).Distinct())
        {
            if ((await pushSubscriptions.GetByActorAsync(recipient, cancellationToken).ConfigureAwait(false)).Count == 0)
                continue;

            try
            {
                await requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform, NotificationChannel.WebPush, Key, RecipientRef.ForActor(recipient.Value).ToString(),
                        sent.MessageId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                // At-least-once delivery replaying a message already handled: the person has the row.
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                logger.LogWarning("Domain refused the {TemplateKey} push for outbox message {OutboxId}: {Code}. Not retried.", Key, message.Id, ex.Message);
            }
        }
    }
}
