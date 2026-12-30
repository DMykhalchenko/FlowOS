// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Gamification.Domain.Events;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Notifications;

// #13818 (board InboxDiscount) — tells the student that a rule of the space gave them a discount: «Інфо», so in the app only, never a push or an e-mail.
// Registered AFTER DiscountCouponOnRewardRuleGrantedHandler: the last day is read from the coupon that one makes. Correlated on the grant, so a redelivery
// collides with the row the first attempt wrote.
internal sealed class RewardDiscountGrantedNotificationHandler(
    RequestNotificationHandler requestNotification,
    IDiscountCouponRepository coupons,
    ITenantRepository tenants,
    StudioTime studioTime,
    ILogger<RewardDiscountGrantedNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "gamification.discount_granted";

    public string EventType => typeof(RuleDiscountGranted).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<RuleDiscountGrantedPayload>(message.Payload);
        if (payload is not { TenantId: { } tenant, GrantId: { } grant, Subject: { } subject })
            throw new InvalidOperationException("outbox.discount_granted_unreadable");

        var tenantId = new TenantId(tenant.Value);
        var coupon = (await coupons.GetByClientAsync(tenantId, subject.Id, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(c => c.SourceGrantId == grant.Value);
        var space = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (coupon is null || space is null)
        {
            logger.LogWarning("No coupon or no space for grant {GrantId}, outbox message {OutboxId}: the client is not told. Not retried.", grant.Value, message.Id);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["Percent"] = coupon.Percent.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Space"] = space.Name,
            ["Until"] = studioTime.ToDisplay(coupon.ExpiresAt).ToString("d MMMM", NotificationCulture.Of()),
            [NotificationParameterKeys.TargetRoute] = $"/s/{space.Slug}",
        };

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId, NotificationChannel.InApp, TemplateKey, RecipientRef.ForClient(coupon.ClientId).ToString(), grant.Value.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the client has the row.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }

    private sealed record RuleDiscountGrantedPayload(GuidValue? TenantId, GuidValue? GrantId, SubjectValue? Subject);

    private sealed record GuidValue(Guid Value);

    private sealed record SubjectValue(Guid Id);
}
