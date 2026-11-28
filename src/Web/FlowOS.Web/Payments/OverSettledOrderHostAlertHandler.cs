// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Web.Notifications;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Payments;

/// <summary>
/// #3782 — tells the order's payee (#11704: the studio's host actor, or a practitioner payee themselves) when a settlement it just recorded leaves an order
/// OVER-settled: <c>Order.OutstandingKopecks &lt; 0</c>, a credit sitting undetected in the ledger
/// (a retried checkout landing alongside the stale attempt it replaced, a reschedule that double-settles,
/// a POS/offline row recorded on top of an online one).
/// </summary>
/// <remarks>
/// <para>Fans out over the same four settlement-completion events as
/// <see cref="PaymentHostNotificationHandler"/> — <c>PaymentCompleted</c>, <c>MonobankPaymentCompleted</c>,
/// <c>PosChargeCompleted</c>, <c>PaymentAccepted</c> — for the same reason: there is no single event that
/// means "a settlement just landed against this order", and every one of the three known paths to a
/// negative balance is, by construction, one of these four settling. Unlike that sibling, the settlement's
/// own <c>Kind</c> is not filtered here: a Comp or WriteOff still reduces <c>OutstandingKopecks</c>, so an
/// over-comped order is exactly as real a credit as an overpaid one.</para>
///
/// <para><b>The correlation key is the ORDER, not the payment</b> — deliberately <c>once per order, ever</c>.
/// A studio told about a credit is expected to act on it (refund, apply it elsewhere, or leave it and know
/// why); repeating the alert on every subsequent settlement against the same order would not help them find
/// it faster and would train the channel to be ignored. If the same order swings negative again after being
/// resolved, this alert will not fire a second time — a known, accepted limit rather than an oversight
/// (there is no "alerted" flag to clear, unlike <c>PrivacyRequestAdminAlerter</c>'s stamped request).</para>
/// </remarks>
public abstract class OverSettledOrderHostAlertHandler : IOutboxEventHandler
{
    public const string TemplateKey = "payment.host_over_settled";

    // InApp puts it next to the queue a host already checks; Email reaches someone not currently looking
    // at FlowOS. No Telegram leg (unlike the sibling family) — this is a detection alert, not a receipt,
    // and two channels are enough for a studio to actually see it.
    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.InApp];

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantHostResolver _hostResolver;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly OverSettledOrderActionItemWriter _actionItems;
    private readonly HostPushRequester _push;
    private readonly ILogger _logger;

    protected OverSettledOrderHostAlertHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        OverSettledOrderActionItemWriter actionItems,
        HostPushRequester push,
        ILogger logger)
    {
        _payments = payments;
        _orders = orders;
        _hostResolver = hostResolver;
        _requestNotification = requestNotification;
        _clients = clients;
        _actionItems = actionItems;
        _push = push;
        _logger = logger;
    }

    public abstract string EventType { get; }

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<SettlementPayload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.settlement_unreadable");

        var tenantId = new TenantId(payload.TenantId.Value);

        var payment = await _payments
            .FindAsync(new PaymentId(payload.PaymentId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);

        if (payment is null)
        {
            _logger.LogInformation(
                "{EventType} for payment {PaymentId} on tenant {TenantId} dropped: the payment was not found.",
                EventType, payload.PaymentId.Value, tenantId.Value);
            return;
        }

        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            _logger.LogWarning(
                "{EventType} for payment {PaymentId} on tenant {TenantId} dropped: its order {OrderId} was not found.",
                EventType, payment.Id.Value, tenantId.Value, payment.OrderId);
            return;
        }

        // Re-read the order's FULL settlement history rather than trusting this one payment's amount — the
        // balance is a fact about the order, and the credit may span more than the settlement that just
        // tipped it negative (a voided order always reads 0 here; see Order.OutstandingKopecks).
        var settlements = await _payments
            .GetByOrderAsync(order.Id, tenantId, cancellationToken)
            .ConfigureAwait(false);

        var lines = settlements.Select(SettlementLine.From).ToList();
        var remaining = order.OutstandingKopecks(lines);

        if (remaining >= 0)
            return;

        // #11704 — a practitioner payee holds this credit, not the studio: no row for the space, and they are the one told.
        var teacher = PractitionerMoney.PayeeOf(order);

        // #10937 H6 — the row of «Потребує дії» comes first and needs no host actor: it is the space's, and it is what stays after the notification is read.
        if (teacher is null)
            await _actionItems.EnsureOpenAsync(tenantId, order.Id.Value, cancellationToken).ConfigureAwait(false);

        var actorId = teacher ?? await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (actorId is null)
        {
            _logger.LogWarning(
                "Order {OrderId} on tenant {TenantId} is over-settled by {CreditKopecks} kopecks (payment {PaymentId}, {EventType}) but the " +
                "studio has no notifiable host actor. Not retried.",
                order.Id.Value, tenantId.Value, -remaining, payment.Id.Value, EventType);
            return;
        }

        var recipient = RecipientRef.ForActor(actorId.Value.Value).ToString();
        var parameters = await BuildParametersAsync(tenantId, order, settlements, -remaining, cancellationToken)
            .ConfigureAwait(false);

        // D52-X25 — an over-settlement to give back is told to its payee by push too, when they have a device.
        await _push.RequestAsync(
            tenantId, TemplateKey, teacher is null ? EventRelation.Hosts : EventRelation.Leads, actorId.Value, order.Id.Value.ToString(), HostPushRequester.WithoutPersonNames(parameters), message.WasRequeued, cancellationToken)
            .ConfigureAwait(false);

        var reached = 0;
        foreach (var channel in Channels)
        {
            try
            {
                await _requestNotification.HandleAsync(
                    new RequestNotificationCommand(
                        tenantId, channel, TemplateKey, recipient,
                        order.Id.Value.ToString(),
                        parameters,
                        IsRequeue: message.WasRequeued),
                    cancellationToken).ConfigureAwait(false);
                reached++;
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
                reached++;
                // At-least-once delivery: a replay of this same order's alert collides with the row the
                // first attempt wrote (unique on tenant/recipient/correlation/channel/template).
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the payment.host_over_settled notification on channel {Channel} for " +
                    "order {OrderId} (tenant {TenantId}, payment {PaymentId}, {EventType}, {CreditKopecks} kopecks over): {Code}. Not retried — a rejection does not become acceptance.",
                    channel, order.Id.Value, tenantId.Value, payment.Id.Value, EventType, -remaining, ex.Message);
            }
        }

        // #10905 — the same silence prod 19.11 showed for a refund owed, on the over-settled alert: a studio holding money it must give back and
        // told through no channel. The action item of the order (#10937 H6) is the other trace; this line pages through FlowOSProdAppErrors for the case where no channel reached anyone.
        if (reached == 0)
        {
            _logger.LogError(
                "Order {OrderId} on tenant {TenantId} is over-settled by {CreditKopecks} kopecks (payment {PaymentId}, {EventType}) and its payee ({Payee}) was told through NO channel.",
                order.Id.Value, tenantId.Value, -remaining, payment.Id.Value, EventType, teacher is null ? "the studio" : "a practitioner");
        }
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildParametersAsync(
        TenantId tenantId, Order order, IReadOnlyList<Payment> settlements, long creditKopecks,
        CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string>
        {
            ["Price"] = PublicPriceDisplay.Format(creditKopecks),
        };

        if (order.ClientId.AsCrmClientId is { } crmClientId)
            parameters[NotificationParameterKeys.SubjectClientId] = crmClientId.ToString();

        var displayName = settlements
            .Select(s => s.ClientDisplayName)
            .FirstOrDefault(n => !string.IsNullOrWhiteSpace(n));

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            parameters["Name"] = displayName;
            return parameters;
        }

        var client = await _clients
            .FindAsync(new ClientId(order.ClientId.Value), tenantId, cancellationToken)
            .ConfigureAwait(false);
        if (client is not null && !client.IsErased)
            parameters["Name"] = $"{client.FirstName} {client.LastName}".Trim();

        return parameters;
    }

    // The four settlement events share this prefix; each adds members of its own that
    // System.Text.Json ignores here. Value objects serialise as { "Value": "<guid>" }.
    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
