// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #5886 — the payee side of "money is owed back" (#11704: the studio's host, or a practitioner payee themselves). <c>PaymentRefundOwed</c> (raised by every writer of
/// <see cref="Payment.MarkRefundOwed"/> — <see cref="FlowOS.Web.Payments.PaymentRefundOwedOnBookingCancellationHandler"/>,
/// <see cref="FlowOS.Web.Payments.PaymentRefundOwedOnOrderVoidedHandler"/>,
/// <see cref="FlowOS.Web.Payments.PaymentRefundOwedOnSettlementOfVoidedOrderHandler"/>, and
/// <c>ProcessLiqPayCallbackHandler</c>'s success-against-a-voided-order branch), plus
/// <c>MonobankPaymentSettledAfterFailure</c> and <c>LiqPayPaymentSettledAfterFailure</c> — which land the
/// row in <see cref="PaymentStatus.RefundOwed"/> WITHOUT going through <c>MarkRefundOwed</c> (see
/// <see cref="Payment.MarkCompletedByMonobankAfterFailure"/> / <see cref="Payment.MarkCompletedByLiqPayAfterFailure"/>)
/// — all mean the same fact to the host: money is sitting with the studio that it does not get to keep,
/// and nobody was told. Before this, none of the three events had a consumer at all (#5886's own bug text).
/// </summary>
/// <remarks>
/// <para>The correlation key is the PAYMENT, matching <see cref="PaymentHostNotificationHandler"/>'s
/// sibling family: each event names exactly one Payment row entering RefundOwed, and a redelivered outbox
/// message collides with the row the first attempt wrote (unique on tenant/recipient/correlation/channel/
/// template) rather than sending twice.</para>
///
/// <para>Re-reads the CURRENT status rather than trusting the event, same reasoning as
/// <see cref="PaymentHostNotificationHandler"/>: under at-least-once delivery a replay can arrive after the
/// row has moved on — the host already refunded it, or a refund attempt was confirmed — and "you owe this
/// back" is then a stale fact about money the studio no longer holds.</para>
/// </remarks>
public abstract class PaymentRefundOwedHostAlertHandler : IOutboxEventHandler
{
    public const string TemplateKey = "payment.host_refund_owed";

    // #12318 — «Вхідні» always (DEC-336 item 1), like the over-settled sibling: a letter about this is off until the person switches it on and Telegram may be unbound.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram, NotificationChannel.InApp];

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantHostResolver _hostResolver;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly HostPushRequester _push;
    private readonly ILogger _logger;

    protected PaymentRefundOwedHostAlertHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        HostPushRequester push,
        ILogger logger)
    {
        _payments = payments;
        _orders = orders;
        _hostResolver = hostResolver;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _clients = clients;
        _push = push;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<RefundOwedPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.settlement_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        var payment = await _payments
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (payment is null)
        {
            _logger.LogWarning(
                "{EventType} for payment {PaymentId} on tenant {TenantId} dropped: the payment was not found; the studio was not told.",
                EventType, payload.PaymentId.Value, tenantId.Value);
            return;
        }

        // Re-read the CURRENT status rather than trusting the event — see class remarks.
        if (payment.Status is not PaymentStatus.RefundOwed)
        {
            _logger.LogInformation(
                "{EventType} for payment {PaymentId} on tenant {TenantId} dropped: the payment is {PaymentStatus} now, not RefundOwed (already refunded or moved on).",
                EventType, payment.Id.Value, tenantId.Value, payment.Status);
            return;
        }

        // #7486 layer 8d — the host pressed «Повернути одну» a moment ago and the refund sheet is open under their hands: telling them by message that a refund is owed is noise.
        if (payment.RefundReason == RefundOwedReason.MergeDuplicate)
            return;

        // #11704 — the order's payee owes it back: a practitioner payee (a renter's class in the studio's hall) is told themselves, and the studio is not.
        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        var teacher = PractitionerMoney.PayeeOf(order);
        var actorId = teacher ?? await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (actorId is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for the refund owed on payment {PaymentId} on tenant {TenantId} — " +
                "studio has no Host-role account. Not retried.",
                payment.Id.Value, tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(actorId.Value.Value).ToString();

        // #3893 — ask which channels can actually reach this person BEFORE writing a row, same as
        // PaymentHostNotificationHandler. Email is never filtered out, so a host who has connected nothing
        // still hears.
        var channels = await _reachability
            .FilterAsync(Channels, tenantId, actorId.Value, cancellationToken)
            .ConfigureAwait(false);

        var parameters = await BuildParametersAsync(tenantId, payment, cancellationToken).ConfigureAwait(false);

        // D52-X25 — the money owed back is told to its payee by push too, when they have a device.
        await _push.RequestAsync(
            tenantId, TemplateKey, teacher is null ? EventRelation.Hosts : EventRelation.Leads, actorId.Value, payment.Id.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, cancellationToken)
            .ConfigureAwait(false);

        var reached = 0;
        foreach (var channel in channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId,
                        channel,
                        TemplateKey,
                        recipient,
                        payment.Id.Value.ToString(),
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
                reached++;
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                reached++;
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the payment.host_refund_owed notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }

        // #10901 — an Error, not a Warning: a payee that owes a customer money and heard through no channel is exactly what
        // FlowOSProdAppErrors exists to page on (prod 19.11: Email refused as channel_not_configured, Telegram unreachable, nothing else tried).
        // The studio's action item (a practitioner: their «Оплати» row) is the durable fallback; this line makes the silence loud.
        if (reached == 0)
        {
            _logger.LogError(
                "Refund owed on payment {PaymentId} on tenant {TenantId} reached its payee ({Payee}) through NO channel ({Channels} tried); " +
                "their list of payments and actions is the only trace of it.",
                payment.Id.Value, tenantId.Value, teacher is null ? "the studio" : "a practitioner", channels.Count);
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildParametersAsync(
        TenantId tenantId, Payment payment, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string>
        {
            ["Price"] = PublicPriceDisplay.Format((await PaymentDto.FromAsync(payment, _payments, cancellationToken).ConfigureAwait(false)).FigureKopecks),
        };

        if (payment.ClientId.AsCrmClientId is { } crmClientId)
            parameters[NotificationParameterKeys.SubjectClientId] = crmClientId.ToString();

        if (!string.IsNullOrWhiteSpace(payment.ClientDisplayName))
        {
            parameters["Name"] = payment.ClientDisplayName;
            return parameters;
        }

        var client = await _clients
            .FindAsync(new ClientId(payment.ClientId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (client is not null && !client.IsErased)
            parameters["Name"] = $"{client.FirstName} {client.LastName}".Trim();

        return parameters;
    }

    // The three raising events share this prefix (TenantId/PaymentId/OrderId/OccurredAt); each adds
    // members of its own (Reason, InvoiceId, SupersededFailureCode) that System.Text.Json ignores here.
    // Value objects serialise as { "Value": "<guid>" }.
    private sealed record RefundOwedPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
