// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Notifications;

// D52-X88 (#12603) — tells the BUYER that a teacher's gift was activated: the same quiet in-app fact as for a space's gift, with the teacher where the space stands. It names the person the gift was
// written for, never the account that activated it: anyone who holds the link may.
internal sealed class TeacherGiftActivatedNotificationHandler(
    RequestNotificationHandler requestNotification,
    ITeacherMembershipRepository memberships,
    IPractitionerProfileRepository profiles,
    ILogger<TeacherGiftActivatedNotificationHandler> logger) : IOutboxEventHandler
{
    public string EventType => typeof(TeacherMembershipGiftActivated).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var activated = JsonSerializer.Deserialize<TeacherMembershipGiftActivated>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var gifts = await memberships.GetGiftsInvolvingAsync(activated.TeacherId, cancellationToken).ConfigureAwait(false);
        var gift = gifts.FirstOrDefault(g => g.Id == activated.GiftId);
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
        if (await profiles.FindByActorAsync(gift.ActorId, cancellationToken).ConfigureAwait(false) is { } teacher)
            parameters["Space"] = teacher.DisplayName;

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, NotificationChannel.InApp, MembershipGiftActivatedNotificationHandler.TemplateKey, RecipientRef.ForActor(gift.Buyer.Value).ToString(),
                    gift.Id.Value.ToString(), parameters, IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the buyer has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogWarning(
                "Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", MembershipGiftActivatedNotificationHandler.TemplateKey, message.Id, ex.Message);
        }
    }
}
