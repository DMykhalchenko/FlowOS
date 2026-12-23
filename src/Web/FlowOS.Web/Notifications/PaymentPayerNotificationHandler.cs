// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #10568 / DEC-337 / D50-S1 — the PAYER's «Оплату отримано»: one e-mail for every settled payment, the counterpart of
/// <see cref="PaymentHostNotificationHandler"/> that tells the studio.
/// </summary>
/// <remarks>
/// It fans out over the same four settlement events for the same reason (no single success event: card, Monobank,
/// POS and recorded cash are four different <see cref="Payment"/> transitions), and it states the same two
/// suppressions: a comp or write-off moved no money, and a settlement against a voided order is money owed back.
/// A late settlement of a payment that was already <c>RefundOwed</c> raises a different event
/// (<c>LateSettlementCredited</c>) which this does not subscribe to, so it is excluded by construction.
/// The recipient is whoever paid (<see cref="Payment.ClientId"/>), a CRM client or a person; the correlation key is
/// the payment, so a redelivered message collides with the row the first attempt wrote.
/// </remarks>
internal abstract class PaymentPayerNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "payment.payer_received";

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly ClassWhereLine _where;
    private readonly StudioTime _studioTime;
    private readonly IReleaseFlagGate _flags;
    private readonly ILogger _logger;

    protected PaymentPayerNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        RequestNotificationHandler requestNotification,
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        ClassWhereLine where,
        StudioTime studioTime,
        IReleaseFlagGate flags,
        ILogger logger)
    {
        _payments = payments;
        _orders = orders;
        _requestNotification = requestNotification;
        _bookings = bookings;
        _slots = slots;
        _where = where;
        _studioTime = studioTime;
        _flags = flags;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        if (!_flags.IsEnabled(ReleaseFlags.NotificationsPayerPaymentReceived))
            return;

        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.settlement_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);
        var payment = await _payments
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (payment is null || payment.Kind is not (SettlementKind.Charge or SettlementKind.Cash))
            return;

        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            return;

        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is not null && order.IsVoided)
            return;

        var recipient = payment.ClientId switch
        {
            { AsCrmClientId: { } clientId } => RecipientRef.ForClient(clientId),
            { AsPlatformActorId: { } actorId } => RecipientRef.ForActor(actorId.Value),
            _ => (RecipientRef?)null,
        };
        if (recipient is null)
            return;

        var parameters = await BuildParametersAsync(tenantId, payment, order, payload.OccurredAt, cancellationToken).ConfigureAwait(false);

        try
        {
            await _requestNotification.HandleAsync(
                new RequestNotificationCommand(
                    tenantId,
                    NotificationChannel.Email,
                    TemplateKey,
                    recipient.Value.ToString(),
                    payment.Id.Value.ToString(),
                    parameters,
                    IsRequeue: message.WasRequeued),
                cancellationToken).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
        {
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogWarning(
                "Domain refused the payment.payer_received notification for outbox message {OutboxId}: {Code}. Not retried — a rejection does not become acceptance.",
                message.Id, ex.Message);
        }
    }

    // The details table of the letter: what was paid for, when it was paid, where (only for a class), the sum and the number. The number is the first eight characters of the order's id, upper-cased:
    // an order has no sequence number of its own, and the payer needs something short to quote.
    private async Task<Dictionary<string, string>> BuildParametersAsync(
        TenantId tenantId, Payment payment, Order? order, DateTimeOffset paidAt, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string>
        {
            ["Price"] = PublicPriceDisplay.Format(payment.AmountKopecks),
            ["When"] = _studioTime.ToDisplay(paidAt).ToString("d MMMM, HH:mm", NotificationCulture.Of()),
            ["Number"] = payment.OrderId.Value.ToString("N")[..8].ToUpperInvariant(),
        };

        if (order is null)
            return parameters;

        if (!string.IsNullOrWhiteSpace(order.Description))
            parameters["Item"] = order.Description;

        if (!BookingPaymentOrderId.TryParseBookingId(order.CurrentSubjectRef, out var bookingId))
            return parameters;

        var booking = await _bookings.FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        var slot = booking is null ? null : await _slots.FindAsync(new ScheduleSlotId(booking.SlotId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return parameters;

        if (!string.IsNullOrWhiteSpace(slot.Title))
            parameters["Item"] = slot.Title;

        if (await _where.ResolveAsync(slot, tenantId, cancellationToken).ConfigureAwait(false) is { } where)
            parameters["Where"] = where;

        return parameters;
    }

    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
