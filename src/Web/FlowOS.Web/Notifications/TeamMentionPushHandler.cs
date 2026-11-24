// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #9400 (DEC-397 item 6, owner ruling 2026-11-03) — the team chat is silent by default and speaks only to a person the author MENTIONED: the one consumer of
/// <see cref="TeamMessagePosted"/> that reaches a person outside the screen. The people are the ids the author chose from the chat's members and stored with the message — never names parsed out of
/// the text — and each is checked to be a member of the space NOW, so a person who left between the send and the drain is not pinged for a chat they can no longer open. Never the author. **A mention
/// pushes whatever the person chose for the team chat, «без звуку» included** (board ChatTeamMention, owner 2026-11-03): the setting decides how the chat speaks about ordinary messages, a mention is
/// somebody calling this person by name. «усі» also gets the mention, as one push (<see cref="TeamMessagePushHandler"/> leaves the mentioned to this handler).
/// </summary>
/// <remarks>
/// Web Push only, no e-mail (D22-M1); the title and the line are read through <see cref="IMessagePushContent"/> (D52-X30), because the event never carries the body. One tag per chat (<see cref="NotificationParameterKeys.ActionItemTag"/>) so a newer mention replaces
/// the older one on the device; the correlation key is the MESSAGE, because the uniqueness guard is per correlation. A person with no push device gets no row.
/// </remarks>
internal sealed class TeamMentionPushHandler(
    RequestNotificationHandler requestNotification,
    IPushSubscriptionRepository pushSubscriptions,
    ISpaceAuthority authority,
    IEnumerable<ISpaceTeamMembers> teamMembers,
    IMessagePushContent content,
    ILogger<TeamMentionPushHandler> logger) : IOutboxEventHandler
{
    public const string Key = "conversations.team_mention";

    public string EventType => typeof(TeamMessagePosted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var posted = JsonSerializer.Deserialize<TeamMessagePosted>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = $"/me/messages/c/{posted.ConversationId.Value}",
            [NotificationParameterKeys.ActionItemTag] = posted.ConversationId.Value.ToString(),
        };

        // D52-X30 (#11384): the mention pushes who wrote and the start of what they wrote, like a personal message.
        if (await content.ForTeamMessageAsync(posted, cancellationToken).ConfigureAwait(false) is { } text)
        {
            parameters[NotificationParameterKeys.PushTitle] = text.Title;
            parameters[NotificationParameterKeys.PushBody] = text.Body;
        }

        foreach (var person in (posted.Mentions ?? []).Where(p => p != posted.Author).Distinct())
        {
            if (!await IsMemberAsync(posted.TenantId, person, cancellationToken).ConfigureAwait(false))
                continue;

            if ((await pushSubscriptions.GetByActorAsync(person, cancellationToken).ConfigureAwait(false)).Count == 0)
                continue;

            try
            {
                await requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        TenantId.Platform, NotificationChannel.WebPush, Key, RecipientRef.ForActor(person.Value).ToString(),
                        posted.MessageId.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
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

    private async Task<bool> IsMemberAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken)
    {
        if (await authority.IsOwnerOrAdminAsync(person, space, cancellationToken).ConfigureAwait(false))
            return true;

        foreach (var source in teamMembers)
            if (await source.IsLeaderAsync(space, person, cancellationToken).ConfigureAwait(false))
                return true;

        return false;
    }
}
