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
/// #9400 (DEC-397 item 6, board NotifSettingsTeam) — the team chat speaks for EVERY message to the people who chose «усі». The default is «лише згадки» and «без звуку» is silence, so this handler reaches only
/// a member whose own setting is <see cref="TeamChatNotifyLevel.All"/>: the space's owners and administrators and its leaders, each once, never the author. A person the author MENTIONED is left to
/// <see cref="TeamMentionPushHandler"/> — one push, not two. The members are asked at drain time, as everywhere, so a person who left is not pushed.
/// </summary>
/// <remarks>
/// Web Push only, no e-mail (D22-M1), no name and no text. One tag per chat, shared with the mention push, so the newer of the two replaces the older on the device; the correlation key is the MESSAGE.
/// A person with no push device gets no row.
/// </remarks>
internal sealed class TeamMessagePushHandler(
    RequestNotificationHandler requestNotification,
    IPushSubscriptionRepository pushSubscriptions,
    ITeamChatSettingRepository settings,
    ISpaceAuthority authority,
    IEnumerable<ISpaceTeamMembers> teamMembers,
    ILogger<TeamMessagePushHandler> logger) : IOutboxEventHandler
{
    public const string Key = "conversations.team_message";

    public string EventType => typeof(TeamMessagePosted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var posted = JsonSerializer.Deserialize<TeamMessagePosted>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var members = new HashSet<PlatformActorId>(await authority.GetOwnersAndAdminsAsync(posted.TenantId, cancellationToken).ConfigureAwait(false));
        foreach (var source in teamMembers)
            foreach (var leader in await source.GetLeadersAsync(posted.TenantId, cancellationToken).ConfigureAwait(false))
                members.Add(leader);

        members.Remove(posted.Author);
        foreach (var mentioned in posted.Mentions ?? [])
            members.Remove(mentioned);

        var levels = await settings.LevelsOfAsync([.. members], cancellationToken).ConfigureAwait(false);
        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = $"/me/messages/c/{posted.ConversationId.Value}",
            [NotificationParameterKeys.ActionItemTag] = posted.ConversationId.Value.ToString(),
        };

        foreach (var person in members.Where(m => levels[m] == TeamChatNotifyLevel.All))
        {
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
}
