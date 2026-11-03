// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #9400 (DEC-397 item 6, owner ruling 2026-11-03) — the team chat is silent by default and speaks only to a person the author MENTIONED: the one consumer of
/// <see cref="TeamMessagePosted"/> that reaches a person outside the screen. The people are the ids the author chose from the chat's members and stored with the message — never names parsed out of
/// the text — and each is checked to be a member of the space NOW, so a person who left between the send and the drain is not pinged for a chat they can no longer open. Never the author, and never
/// a person who chose «без звуку» for the team chats (<see cref="ITeamChatSettingRepository"/>); «лише згадки» is the default and «усі» also gets the mention, as one push.
/// </summary>
/// <remarks>
/// Web Push only, no e-mail (D22-M1), no name and no text: the event never carries the body. One tag per chat (<see cref="NotificationParameterKeys.ActionItemTag"/>) so a newer mention replaces
/// the older one on the device; the correlation key is the MESSAGE, because the uniqueness guard is per correlation. A person with no push device gets no row.
/// </remarks>
internal sealed class TeamMentionPushHandler(
    RequestNotificationHandler requestNotification,
    IPushSubscriptionRepository pushSubscriptions,
    ITeamChatSettingRepository settings,
    ISpaceAuthority authority,
    IEnumerable<ISpaceTeamMembers> teamMembers,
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

        var mentioned = (posted.Mentions ?? []).Where(p => p != posted.Author).Distinct().ToList();
        var levels = await settings.LevelsOfAsync(mentioned, cancellationToken).ConfigureAwait(false);

        foreach (var person in mentioned)
        {
            // «без звуку» is the person's own choice (board NotifSettingsTeam): not even a mention pushes. The counter in the list is theirs whatever they chose.
            if (levels[person] == TeamChatNotifyLevel.Muted)
                continue;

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
