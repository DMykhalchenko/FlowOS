// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Events;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// D52-X73 п. 1 (#12415) — the bank returned more than a refund asked: the space gets one line in «Події», in the app only. Both figures come from the event,
/// so a replay after the host has recorded the bank's sum still says what happened.
/// </summary>
public sealed class PaymentRefundOverpaidNotificationHandler(
    IPaymentRepository payments,
    IOrderRepository orders,
    ITenantHostResolver hostResolver,
    RequestNotificationHandler requestNotification,
    ILogger<PaymentRefundOverpaidNotificationHandler> logger) : IOutboxEventHandler
{
    public const string TemplateKey = "payment.host_refund_overpaid";

    public string EventType => typeof(PaymentRefundBankReturnedMore).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var returned = JsonSerializer.Deserialize<PaymentRefundBankReturnedMore>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        var payment = await payments.FindAsync(returned.PaymentId, returned.TenantId, cancellationToken).ConfigureAwait(false);
        if (payment is null)
        {
            logger.LogWarning("No payment {PaymentId} for outbox message {OutboxId}: the space is not told the bank returned more. Not retried.", returned.PaymentId.Value, message.Id);
            return;
        }

        var order = await orders.FindAsync(payment.OrderId, returned.TenantId, cancellationToken).ConfigureAwait(false);
        var actorId = PractitionerMoney.PayeeOf(order) ?? await hostResolver.ResolveHostActorAsync(returned.TenantId, cancellationToken).ConfigureAwait(false);
        if (actorId is null)
        {
            logger.LogWarning("No notifiable actor for the over-returned refund {PaymentId} on tenant {TenantId}. Not retried.", payment.Id.Value, returned.TenantId.Value);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            ["Returned"] = PublicPriceDisplay.Format(returned.ReturnedKopecks),
            ["Asked"] = PublicPriceDisplay.Format(returned.AskedKopecks),
        };

        try
        {
            await requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    returned.TenantId, NotificationChannel.InApp, TemplateKey, RecipientRef.ForActor(actorId.Value.Value).ToString(), payment.Id.Value.ToString(), parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // At-least-once delivery replaying an event already handled: the line is there.
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            logger.LogWarning("Domain refused the {TemplateKey} notification for outbox message {OutboxId}: {Code}. Not retried.", TemplateKey, message.Id, ex.Message);
        }
    }
}
