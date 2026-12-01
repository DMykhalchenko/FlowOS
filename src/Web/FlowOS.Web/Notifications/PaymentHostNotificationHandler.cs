// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Payments;
using Microsoft.Extensions.Logging;
using BookingId = FlowOS.Modules.Booking.Domain.ValueObjects.BookingId;

namespace FlowOS.Web.Notifications;

/// <summary>
/// #3872 — the third and last leg of epic #3647: a client pays and the studio learns nothing. The new-booking
/// leg shipped in #3645, the cancellation leg in #3871; all 23 payment-event subscribers were order,
/// membership and seat state machines, and not one of them addressed a person.
/// </summary>
/// <remarks>
/// <para><b>Decision 1 — this FANS OUT over all four settlement events rather than converging on one, and the
/// fan-out is the whole point.</b> There is no single payment-success event: <c>PaymentCompleted</c> (card),
/// <c>MonobankPaymentCompleted</c>, <c>PosChargeCompleted</c> (in-person terminal) and <c>PaymentAccepted</c>
/// (cash, recorded by hand) are raised by four different <see cref="Payment"/> methods and no one of them is
/// downstream of the others. Subscribing to a subset would tell the host about card payments and silently not
/// about cash — a studio that is told about SOME of its money keeps no working picture of any of it, which is
/// worse than being told about none, because it looks complete. This mirrors
/// <see cref="FlowOS.Web.Payments.PaymentRefundOwedOnSettlementOfVoidedOrderHandler"/> exactly, which fanned
/// out over the same four events on the same argument (#3821).</para>
///
/// <para><b>Double-notification is structurally impossible, not merely unlikely.</b> All four raising methods
/// guard on <c>Payment.IsSettleable</c> and move <c>Status</c> to a terminal settled state, so a second
/// settlement on the same payment either returns idempotently or throws — one payment raises exactly one of
/// the four. The correlation key is the PaymentId regardless, so a redelivered outbox message collides with
/// the row the first attempt wrote (unique on tenant/recipient/correlation/channel/template) and is refused
/// by the database rather than raced here.</para>
///
/// <para><b>Decision 2 — updated by #3890.</b> #3872's DoD asked for a message naming who paid for what;
/// <see cref="RequestNotificationCommand"/> now carries a request-time <c>Parameters</c> bag, and this
/// handler names the payer (<c>Name</c>, preferring <see cref="Payment.ClientDisplayName"/> and falling
/// back to the CRM client record) and the amount (<c>Price</c>, formatted at raise time via
/// <see cref="PublicPriceDisplay"/>). A resolver that is missing either key degrades to the old static
/// text rather than leaking a raw placeholder — see <see cref="EmailTemplateResolver"/> and
/// <c>TelegramMessageTemplateResolver</c>.</para>
///
/// <para><b>Two settlements are deliberately NOT announced</b>, because each would tell the host something
/// false:</para>
/// <list type="bullet">
///   <item>A <c>Comp</c> or <c>WriteOff</c> — <c>PaymentAccepted</c> covers these alongside cash, and nothing
///     changed hands. "You were paid" for a comp the host recorded themselves is both untrue and an echo of
///     their own action. Same <c>Kind</c> rule, and the same reasoning, as the refund-owed twin.</item>
///   <item>A settlement against a VOIDED order — money that lands there is owed straight back (#3699/#3821
///     record exactly that obligation off these same four events). Announcing it as income states the
///     opposite of what happened.</item>
/// </list>
/// </remarks>
public abstract class PaymentHostNotificationHandler : IOutboxEventHandler
{
    public const string TemplateKey = "payment.host_received";

    private static readonly NotificationChannel[] Channels = [NotificationChannel.Email, NotificationChannel.Telegram];

    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ITenantHostResolver _hostResolver;
    private readonly HostChannelReachability _reachability;
    private readonly RequestNotificationHandler _requestNotification;
    private readonly IClientRepository _clients;
    private readonly IBookingRepository _bookings;
    private readonly IScheduleSlotRepository _slots;
    private readonly HostPushRequester _push;
    private readonly ILogger _logger;

    protected PaymentHostNotificationHandler(
        IPaymentRepository payments,
        IOrderRepository orders,
        ITenantHostResolver hostResolver,
        HostChannelReachability reachability,
        RequestNotificationHandler requestNotification,
        IClientRepository clients,
        IBookingRepository bookings,
        IScheduleSlotRepository slots,
        HostPushRequester push,
        ILogger logger)
    {
        _payments = payments;
        _orders = orders;
        _hostResolver = hostResolver;
        _reachability = reachability;
        _requestNotification = requestNotification;
        _clients = clients;
        _bookings = bookings;
        _slots = slots;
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
            return;

        // Only money that actually moved is worth announcing — see the Kind note in the class remarks.
        if (payment.Kind is not (SettlementKind.Charge or SettlementKind.Cash))
            return;

        // Re-read the CURRENT status rather than trusting the event: under at-least-once delivery a replay
        // can arrive after the row has moved on to RefundOwed or Refunded, and "you were paid" is then a
        // stale fact about money the studio no longer holds.
        if (payment.Status is not (PaymentStatus.Completed or PaymentStatus.Accepted))
            return;

        var order = await _orders.FindAsync(payment.OrderId, tenantId, cancellationToken).ConfigureAwait(false);
        if (order is not null && order.IsVoided)
            return;

        // Unlike the booking legs, no slot join is needed: a payment is tied to an ORDER, and the order names whose the money is. #11704 — a practitioner payee (a renter's class in the studio's hall) is told
        // themselves and the studio is not; otherwise the studio is the payee and the tenant's Host-role account is who represents it (#3142).
        var teacher = PractitionerMoney.PayeeOf(order);
        var actorId = teacher ?? await _hostResolver.ResolveHostActorAsync(tenantId, cancellationToken).ConfigureAwait(false);

        if (actorId is null)
        {
            _logger.LogWarning(
                "No notifiable host actor for payment {PaymentId} on tenant {TenantId} — studio has no " +
                "Host-role account. Not retried.",
                payment.Id.Value, tenantId.Value);
            return;
        }

        var recipient = RecipientRef.ForActor(actorId.Value.Value).ToString();

        // #3893 — ask which channels can actually reach this person BEFORE writing a row. A channel they
        // never connected produced a request that could only fail, three retries deep, on every single
        // notification. Email is never filtered out, so a host who has connected nothing still hears.
        var channels = await _reachability
            .FilterAsync(Channels, tenantId, actorId.Value, cancellationToken)
            .ConfigureAwait(false);

        // #3890 — the payer's name and the amount, formatted at raise time rather than deferred to
        // render time (the price must not read differently on retry than it did on the first attempt).
        // Prefers Payment.ClientDisplayName (set for cash/comp/POS payments); a card settlement carries
        // none, so it falls back to the CRM client record — PaymentClientId mirrors CRM's ClientId by
        // value (see StudentPaymentMethodsClient's identical construction).
        var parameters = await BuildParametersAsync(tenantId, payment, order, teacher is not null, cancellationToken).ConfigureAwait(false);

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
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Notification.DuplicateRequest)
            {
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogWarning(
                    "Domain refused the payment.host_received notification on channel {Channel} for outbox message {OutboxId}: {Code}. " +
                    "Not retried — a rejection does not become acceptance.",
                    channel, message.Id, ex.Message);
            }
        }

        // D52-X25 — the push goes to the payee's devices: the host of the space, or the practitioner who leads the class. D22-P4: a push names no other person, so the payer's name stays out of its
        // parameters (the template then reads its static text).
        var pushParameters = HostPushRequester.WithoutPersonNames(parameters);
        await _push.RequestAsync(
            tenantId, TemplateKey, teacher is null ? EventRelation.Hosts : EventRelation.Leads, actorId.Value, payment.Id.Value.ToString(), pushParameters, message.WasRequeued, cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<IReadOnlyDictionary<string, string>> BuildParametersAsync(
        TenantId tenantId, Payment payment, Order? order, bool toPractitioner, CancellationToken cancellationToken)
    {
        var parameters = new Dictionary<string, string>
        {
            ["Price"] = PublicPriceDisplay.Format(payment.AmountKopecks),
            // D52-E8: the way the money came, as a key the inbox localizes — a provider charge is a card, a recorded cash settlement is cash; anything else is not claimed.
            ["Method"] = payment.Provider is not null ? "card" : payment.Kind is SettlementKind.Cash ? "cash" : string.Empty,
        };

        if (payment.ClientId.AsCrmClientId is { } crmClientId)
            parameters[NotificationParameterKeys.SubjectClientId] = crmClientId.ToString();

        await AddClassAsync(parameters, tenantId, order, toPractitioner, cancellationToken).ConfigureAwait(false);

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

    // D52-E8 / #10171: a payment for a class booking names the class — the detail's «Заняття» row and its main key «До заняття». The order points at the booking by its subject ref and the booking at the slot; an order for anything
    // else (a membership, a shop order) has no class and adds nothing. The destination is the recipient's own view of the class (the targets the booking-host notifications store): the host's is a sheet over the studio's
    // «Розклад», because /me/event's host view needs the active Host facet; a practitioner payee (#11704) opens the class itself.
    private async Task AddClassAsync(
        Dictionary<string, string> parameters, TenantId tenantId, Order? order, bool toPractitioner, CancellationToken cancellationToken)
    {
        if (order is null || !BookingPaymentOrderId.TryParseBookingId(order.CurrentSubjectRef, out var bookingId))
            return;

        var booking = await _bookings.FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
        if (booking is null)
            return;

        var slot = await _slots.FindAsync(new ScheduleSlotId(booking.SlotId.Value), tenantId, cancellationToken).ConfigureAwait(false);
        if (slot is null)
            return;

        if (!string.IsNullOrWhiteSpace(slot.Title))
            parameters["ClassName"] = slot.Title;

        parameters[NotificationParameterKeys.TargetRoute] =
            NotificationTarget.ForBookingHost(toPractitioner ? BookingHostRecipientKind.LinkedInstructor : BookingHostRecipientKind.TenantHost, slot.Id.Value);
    }

    // The four settlement events share this prefix; each adds members of its own (a Method, an InvoiceId)
    // that System.Text.Json ignores here. Value objects serialise as { "Value": "<guid>" }.
    private sealed record SettlementPayload(GuidValue TenantId, GuidValue PaymentId, string OrderId, DateTimeOffset OccurredAt);

    private sealed record GuidValue(Guid Value);
}
