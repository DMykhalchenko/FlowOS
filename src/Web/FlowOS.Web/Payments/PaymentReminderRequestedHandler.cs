// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Notifications;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.Events;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #7329 (A7) - the host pressed «Нагадати»: tell the payer, once. <c>PaymentReminderRequested</c> only says a reminder was asked (and
/// that it was within the order's 24 h limit); this turns it into the message, the way <see cref="PaymentReminderSweeper"/> turns an
/// abandoned checkout into one. It lives in Web because it spans Payments (the event), Booking (is the seat still held, and which class) and
/// Notifications (the dispatch), and no module may reference another (#1904).
/// </summary>
/// <remarks>
/// Nothing is sent for a booking that is gone or no longer confirmed - there is nothing left to pay FOR - and nothing for a payer with no
/// resolvable address. The correlation key carries the instant of the request, so a redelivery of THIS event is refused as a duplicate by
/// Notifications' own dedup while a reminder asked a day later is a new message.
/// </remarks>
public sealed class PaymentReminderRequestedHandler : IOutboxEventHandler
{
    public const string TemplateKey = "payment.client_payment_reminder";

    private readonly IBookingRepository _bookings;
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly HostPushRequester _push;
    private readonly PayerPushActorResolver _payers;
    private readonly ILogger<PaymentReminderRequestedHandler> _logger;

    public PaymentReminderRequestedHandler(
        IBookingRepository bookings, IOrderRepository orders, IPaymentRepository payments,
        RequestNotificationHandler requestNotification, HostPushRequester push, PayerPushActorResolver payers, ILogger<PaymentReminderRequestedHandler> logger)
    {
        _bookings = bookings;
        _orders = orders;
        _payments = payments;
        _requestNotification = requestNotification;
        _push = push;
        _payers = payers;
        _logger = logger;
    }

    public string EventType => typeof(PaymentReminderRequested).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var reminder = JsonSerializer.Deserialize<PaymentReminderRequested>(message.Payload)
            ?? throw new InvalidOperationException($"outbox.payload_not_readable:{EventType}");

        if (!BookingPaymentOrderId.TryParseBookingId(reminder.SubjectRef, out var bookingId))
            return;

        var booking = await _bookings
            .FindAsync(new BookingId(bookingId), reminder.TenantId, cancellationToken)
            .ConfigureAwait(false);
        if (booking is null || booking.Status != BookingStatus.Confirmed)
            return;

        // #10937 L2 — the order is asked AGAIN at delivery, with the question the request was asked with (Order.ReminderRefusal, the one source of the answer): the outbox drains after the request, and in
        // between the payer may have paid, the host may have recorded cash, the order may have been voided or refunded. A «pay X» e-mail about an order that no longer owes X is the one reminder that must
        // not be sent. The sweeper does the same for its own reminders (it asks IsSettled before sending).
        var order = await _orders.FindAsync(reminder.OrderId, reminder.TenantId, cancellationToken).ConfigureAwait(false);
        if (order is not null)
        {
            var settlements = await _payments.GetByOrderAsync(order.Id, reminder.TenantId, cancellationToken).ConfigureAwait(false);
            if (order.ReminderRefusal(settlements.Select(SettlementLine.From)) is { } refusal)
            {
                _logger.LogInformation(
                    "The payment reminder for order {OrderId} is not sent: {Refusal} (the order changed between the request and its delivery).", reminder.OrderId.Value, refusal);
                return;
            }
        }

        var recipient = PaymentPayerRecipient.Of(reminder.ClientId);
        if (recipient is null)
        {
            _logger.LogWarning("Order {OrderId} has no resolvable recipient for the host's payment reminder.", reminder.OrderId.Value);
            return;
        }

        var parameters = new Dictionary<string, string>
        {
            [NotificationParameterKeys.TargetRoute] = $"/me/event/{booking.SlotId.Value}",
            ["Price"] = PublicPriceDisplay.Format(reminder.OutstandingKopecks),
        };

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    reminder.TenantId, NotificationChannel.Email, TemplateKey, recipient,
                    $"{reminder.OrderId.Value}:{reminder.OccurredAt.UtcTicks}", parameters),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
            // A redelivery of the same request: already told.
        }
        // #14064 — the e-mail is off until the person switches it on (DEC-336): the normal state, not a fault to log.
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.ChannelNotConfigured)
        {
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(ex, "{TemplateKey} refused for order {OrderId}.", TemplateKey, reminder.OrderId.Value);
        }

        // D52-X25 — the payment reminder is one of the two student-payment matters that push: the payer is told on a device too, when they have one.
        if (await _payers.ResolveAsync(reminder.ClientId, reminder.TenantId, cancellationToken).ConfigureAwait(false) is { } payer)
            await _push.RequestAsync(
                reminder.TenantId, TemplateKey, EventRelation.Attends, payer, $"{reminder.OrderId.Value}:{reminder.OccurredAt.UtcTicks}", parameters,
                isRequeue: message.WasRequeued, cancellationToken).ConfigureAwait(false);
    }
}
