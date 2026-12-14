// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;

namespace FlowOS.Web.Notifications;

// D52-X88 (#12603) — seven days passed with no confirmation from the teacher: the BUYER is told once that the gift was not made. A teacher's own cancel tells nobody here, the decision names only the lapse.
// «Інфо», in the app only; the row opens the order's own page, where the way to write to the teacher and to order again is.
internal sealed class TeacherGiftLapsedNotificationHandler(
    RequestNotificationHandler requestNotification,
    ITeacherMembershipRepository memberships,
    IPractitionerProfileRepository profiles,
    ILogger<TeacherGiftLapsedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "memberships.teacher_gift_lapsed";

    public string EventType => typeof(TeacherGiftOrderClosed).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var closed = JsonSerializer.Deserialize<TeacherGiftOrderClosed>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");
        if (!closed.Lapsed)
            return;

        var order = await memberships.FindGiftOrderAsync(closed.OrderId, closed.Buyer, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            logger.LogWarning("No gift order {OrderId} for outbox message {OutboxId}: its buyer is not told. Not retried.", closed.OrderId.Value, message.Id);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["Name"] = order.RecipientName,
            ["Plan"] = order.PlanName,
        };
        if (await profiles.FindByActorAsync(order.ActorId, cancellationToken).ConfigureAwait(false) is { Slug: { } slug })
            parameters[NotificationParameterKeys.TargetRoute] = $"/p/{Uri.EscapeDataString(slug.Value)}/buy/{order.PlanId.Value}?order={order.Id.Value}";

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    TenantId.Platform, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(order.Buyer.Value).ToString(), order.Id.Value.ToString(), parameters,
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
